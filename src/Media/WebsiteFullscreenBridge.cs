using System.Runtime.InteropServices;

internal static class WebsiteFullscreenBridge
{
    private const string Dll = "WebKit2.dll";
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal delegate bool NativeReceiver(int enabled, nint context);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)] private static extern nint GetModuleHandleW(string module);
    [DllImport(Dll)] private static extern nint WKPageConfigurationGetPreferences(nint config);
    [DllImport(Dll)] private static extern void WKPreferencesSetFullScreenEnabled(nint prefs, [MarshalAs(UnmanagedType.I1)] bool enabled);
    [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] internal static extern void WKWinViewSetScarfariFullscreenClient(nint hwnd, NativeReceiver? receiver, nint context);
    [DllImport(Dll)] internal static extern void WKPageRequestExitFullScreen(nint page);
    internal static bool Available => Environment.GetEnvironmentVariable("SCARFARI_EXPERIMENT_WIN_HTML_FULLSCREEN")=="1" &&
        GetModuleHandleW(Dll) is nint module && module!=0 &&
        NativeLibrary.TryGetExport(module,nameof(WKWinViewSetScarfariFullscreenClient),out _);
    // Automated smoke/QA runs must never alter the user's pointer visibility.
    // Ordinary browsing retains fullscreen media cursor behavior.
    internal static bool CursorHidingEnabled => !Program.IsAutomatedFixture &&
        Environment.GetEnvironmentVariable("SCARFARI_QA_OFFSCREEN_VIDEO")!="1" && Available;
    internal static void Configure(nint config)
    {
        if (Available && WKPageConfigurationGetPreferences(config) is nint p && p!=0)
            WKPreferencesSetFullScreenEnabled(p,true);
    }
}

internal sealed partial class Tab
{
    private Func<bool,bool>? _receiveWebsiteFullscreen;
    private WebsiteFullscreenBridge.NativeReceiver? _nativeWebsiteFullscreen;
    internal void SetWebsiteFullscreenReceiver(Func<bool,bool> receiver)
    {
        _receiveWebsiteFullscreen=receiver;
        AttachWebsiteFullscreenReceiver();
    }
    private void AttachWebsiteFullscreenReceiver()
    {
        if (Window==0 || _receiveWebsiteFullscreen is null || _nativeWebsiteFullscreen is not null || !WebsiteFullscreenBridge.Available) return;
        _nativeWebsiteFullscreen=(enabled,_)=> {
            try { return _receiveWebsiteFullscreen?.Invoke(enabled!=0)==true; }
            catch (Exception error) { CrashDiagnostics.Record(CrashDiagnostics.Area.Browser,error);return false; }
        };
        WebsiteFullscreenBridge.WKWinViewSetScarfariFullscreenClient(Window,_nativeWebsiteFullscreen,0);
    }
    private void DetachWebsiteFullscreenReceiver()
    {
        if (_nativeWebsiteFullscreen is null) return;
        if (Window!=0) {
            _nativeWebsiteFullscreen(0,0);
            WebsiteFullscreenBridge.WKWinViewSetScarfariFullscreenClient(Window,null,0);
        }
        _nativeWebsiteFullscreen=null;
    }
    internal void RequestWebsiteFullscreenExit()
    {
        if (_nativeWebsiteFullscreen is not null && Page!=0)
            WebsiteFullscreenBridge.WKPageRequestExitFullScreen(Page);
    }
}

internal sealed partial class Browser
{
    private Tab? _websiteFullscreen;
    private bool _websiteChangedChrome;
    // WinCairo can retain the native arrow when the DOM switches to cursor:none.
    // Balance only our own UI-thread hide, including focus changes and teardown.
    private bool _playerCursorHidden;
    private Point _playerPoint;
    private long _nextCursorCheck;
    private nint _cursorRequest;
    private void ResetPlayerCursor()
    {
        if (_cursorRequest!=0) PageChrome.Cancel(_cursorRequest);
        _cursorRequest=0;
        if (_playerCursorHidden) System.Windows.Forms.Cursor.Show();
        _playerCursorHidden=false;
        _playerPoint=MousePosition;
        _nextCursorCheck=Environment.TickCount64+2000;
    }
    private bool OwnsPlayerPointer(Tab tab) =>
        !IsDisposed && !_closing && _fullscreen && _websiteFullscreen==tab && _active==tab &&
        ActiveForm==this && WindowChrome.IsForeground(Handle) && MousePosition==_playerPoint &&
        ClientRectangle.Contains(PointToClient(_playerPoint));
    private void PollPlayerCursor()
    {
        if (!WebsiteFullscreenBridge.CursorHidingEnabled || _smoke is not null ||
            _websiteFullscreen is not { Page: not 0 } tab || !OwnsPlayerPointer(tab)) {
            ResetPlayerCursor();
            return;
        }
        long now=Environment.TickCount64;
        if (_cursorRequest!=0 || now<_nextCursorCheck) return;
        _nextCursorCheck=now+200; // Back off if WebKit has no focused fullscreen element.
        var page=tab.Page;
        bool completed=false;
        var request=PageChrome.ReadFullscreenCursor(page,_playerCursorHidden,value=>{
            completed=true;
            _cursorRequest=0;
            bool hide=WebsiteFullscreenBridge.CursorHidingEnabled && _smoke is null &&
                value=="1" && tab.Page==page && OwnsPlayerPointer(tab);
            if (hide==_playerCursorHidden) return;
            if (hide) System.Windows.Forms.Cursor.Hide();
            else System.Windows.Forms.Cursor.Show();
            _playerCursorHidden=hide;
        });
        if (!completed) _cursorRequest=request;
    }
    private bool ExitActiveWebsiteFullscreen()
    {
        if (_websiteFullscreen is not { } owner) return false;
        owner.RequestWebsiteFullscreenExit();
        return true;
    }
    private bool WebsiteFullscreenChanged(Tab tab,bool enabled)
    {
        if (enabled)
        {
            if (IsDisposed || _closing || tab!=_active || !Visible || !IsHandleCreated ||
                WindowState==FormWindowState.Minimized || (_websiteFullscreen is not null && _websiteFullscreen!=tab)) return false;
            if (_websiteFullscreen==tab) return true;
            ResetPlayerCursor();
            _websiteChangedChrome=!_fullscreen;
            _websiteFullscreen=tab; // Suppress the edge strip before changing layout.
            if (_websiteChangedChrome) SetFullscreen(true);
            if (!_fullscreen) { _websiteFullscreen=null;_websiteChangedChrome=false;return false; }
            ApplyFullscreenChrome(showToolbar:false);
            return true;
        }
        if (_websiteFullscreen!=tab) return false;
        ResetPlayerCursor();
        _websiteFullscreen=null;
        bool restore=_websiteChangedChrome;
        _websiteChangedChrome=false;
        if (!IsDisposed && !_closing && _fullscreen) {
            if(restore) SetFullscreen(false);
            else ApplyFullscreenChrome(showToolbar:false);
        }
        return true;
    }
}
