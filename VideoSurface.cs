using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal sealed class VideoSurface : IDisposable
{
    internal readonly Panel Host = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(23,25,28) };
    private readonly WebView2 _view = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(23,25,28) };
    private readonly Label _message = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.White, Text = "Opening YouTube…" };
    private CoreWebView2? _core;
    private bool _disposed;
    private ulong _navigation;
    private long _chromeSampleAt;
    private bool _samplingChrome;
    internal Color? HeaderColor { get; private set; }
    internal async void RefreshHeaderColor()
    {
        if (_disposed || _core is not { } core || _message.Visible || _samplingChrome ||
            Environment.TickCount64 < _chromeSampleAt) return;
        _samplingChrome=true;
        _chromeSampleAt=Environment.TickCount64+1400;
        var from=Address;
        ulong navigation=_navigation;
        try {
            string result=await core.ExecuteScriptAsync(HeaderProbe);
            if (_disposed || _core!=core || navigation!=_navigation || from!=Address) return;
            if (System.Text.Json.JsonSerializer.Deserialize<string>(result) is { } raw)
                HeaderColor=PageChrome.Parse(raw,from);
        } catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or System.Text.Json.JsonException) {
            // The renderer may be navigating, closing, or unavailable.
        } finally { _samplingChrome=false; }
    }
    private const string HeaderProbe = """
    (() => {
        if (!document.body || innerWidth<20) return null;
        const rgb = x => {
            const m = /^rgba?\(\s*(\d+),\s*(\d+),\s*(\d+)(?:,\s*(\d*\.?\d+))?\s*\)$/.exec(x);
            return m && (m[4]===undefined || +m[4]>=.97)
                ? m.slice(1,4).map(n=>(+n).toString(16).padStart(2,'0')).join('') : null;
        };
        for (const x of [innerWidth*.16, innerWidth*.7, innerWidth*.4]) {
            for (const el of document.elementsFromPoint(x,Math.min(4,innerHeight-1))) {
                if (el.getBoundingClientRect().width<innerWidth*.7) continue;
                const c=rgb(getComputedStyle(el).backgroundColor);
                if(c) return location.href+'\n'+c;
            }
        }
        return null;
    })()
    """;
    
    internal Func<Keys,bool>? QueueBrowserShortcut {get;set;}
    internal bool ShowingMessage => _message.Visible;
    internal bool Loading { get; private set; } = true;
    internal bool CanGoBack => _core?.CanGoBack == true;
    internal bool CanGoForward => _core?.CanGoForward == true;
    internal string Address { get; private set; }
    internal string Title => _core?.DocumentTitle is { Length: > 0 } title ? title : "YouTube";
    internal VideoSurface(string address)
    {
        Address = address;
        _view.KeyDown+=(_,e)=>{if(QueueBrowserShortcut?.Invoke(e.KeyData)==true){e.Handled=true;e.SuppressKeyPress=true;}};
        Host.Controls.Add(_view);
        Host.Controls.Add(_message);
        _message.BringToFront();
    }
    internal static bool Routes(string address) => Uri.TryCreate(address, UriKind.Absolute, out var uri) &&
        uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
        uri.IdnHost is "youtube.com" or "www.youtube.com" or "m.youtube.com" or "youtu.be";
    private static bool Allows(string address) => Routes(address) ||
        (Uri.TryCreate(address,UriKind.Absolute,out var uri) && uri.Scheme == "https" &&
        uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
        uri.IdnHost is "accounts.google.com" or "consent.google.com" or "consent.youtube.com");
    internal static Task<CoreWebView2Environment> CreateEnvironment() =>
        CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Scarfari", Environment.GetEnvironmentVariable("SCARFARI_TEST_PROFILE") == "1" ? "YouTubeTest-" + Guid.NewGuid().ToString("N") : "YouTube"));
    internal async Task StartAsync(Task<CoreWebView2Environment> environment, Action<string> openInWebKit, Action<bool> fullscreen)
    {
        try {
            var env = await environment;
            if (_disposed) return;
            var options = env.CreateCoreWebView2ControllerOptions();
            options.IsInPrivateModeEnabled = true;
            await _view.EnsureCoreWebView2Async(env, options);
            if (_disposed) return;
            var core = _core = _view.CoreWebView2;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Dark;
            core.PermissionRequested += (_,e) => { e.State = CoreWebView2PermissionState.Deny; e.SavesInProfile = false; };
            core.DownloadStarting += (_,e) => e.Cancel = true;
            core.NavigationStarting += (_, e) => {
                if (Allows(e.Uri)) {
                    if (_navigation != e.NavigationId) { HeaderColor=null; _chromeSampleAt=0; }
                    _navigation = e.NavigationId;
                    Address = e.Uri;
                    Loading = true;
                    return;
                }
                e.Cancel = true;
                if (e.IsUserInitiated && External(e.Uri)) openInWebKit(e.Uri);
            };
            core.NewWindowRequested += (_, e) => {
                e.Handled = true;
                if (!e.IsUserInitiated) return;
                if (Allows(e.Uri)) Navigate(e.Uri);
                else if (External(e.Uri)) openInWebKit(e.Uri);
            };
            core.SourceChanged += (_,_) => { if (Allows(core.Source)) Address = core.Source; };
            // Let the page paint while thumbnails, scripts and other resources finish.
            // A late event from a superseded navigation must not hide a newer error.
            core.DOMContentLoaded += (_,e) => {
                if (!_disposed && e.NavigationId == _navigation) _message.Visible = false;
            };
            core.NavigationCompleted += (_,e) => {
                if (_disposed || e.NavigationId != _navigation) return;
                Loading = false;
                if (e.IsSuccess || e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) _message.Visible = false;
                else ShowMessage("YouTube couldn’t load. Try Reload.");
            };
            core.ContainsFullScreenElementChanged += (_,_) => fullscreen(core.ContainsFullScreenElement);
            core.ProcessFailed += (_,e) => {
                if (_disposed || Program.ShuttingDown) return;
                CrashDiagnostics.Record(CrashDiagnostics.Area.VideoRenderer, rendererKind:(int)e.ProcessFailedKind);
                ShowMessage("YouTube's video view stopped. Reopen the tab to try again.");
            };
            core.Navigate(Address);
        } catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or WebView2RuntimeNotFoundException) {
            if (!_disposed) ShowMessage("The Edge video view couldn’t start. Check that Microsoft Edge WebView2 Runtime is installed.");
        }
    }
    private static bool External(string address) => Uri.TryCreate(address, UriKind.Absolute, out var uri) &&
        uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0;
    private void ShowMessage(string text)
    {
        Loading = false;
        _message.Text = text;
        _message.Visible = true;
        _message.BringToFront();
    }
    internal void Navigate(string address) { Address = address; Loading = true; _core?.Navigate(address); }
    internal void GoBack() => _core?.GoBack();
    internal void GoForward() => _core?.GoForward();
    internal void ReloadOrStop() { if (Loading) _core?.Stop(); else _core?.Reload(); }
    internal void FocusPage() { if (_core is not null) _view.Focus(); }
    internal Task<string>? EvaluateForCheck(string script) => _core?.ExecuteScriptAsync(script);
    public void Dispose() { _disposed = true; Host.Dispose(); }
}
