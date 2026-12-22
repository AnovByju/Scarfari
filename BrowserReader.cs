using System.Runtime.InteropServices;
using System.Text.Json;

internal sealed partial class Browser
{
    private Panel? _readerPanel;
    private Tab? _readerOwner;
    private string _readerAddress = "";
    private nint _readerRequest;
    private int _readerSerial;
    private string _readerText = "";
    private bool ReaderViewIsOpen => _readerPanel is not null;
    internal string ReaderViewTextForCheck => _readerText;

    private void ToggleReaderView()
    {
        if (CloseReaderView()) return;
        if (_active is not { } tab || tab.Page == IntPtr.Zero || tab.ShowsSharedStart ||
            ActiveVideo is not null || _showOverview || !TryReaderAddress(DisplayedAddress(tab), out var address))
        {
            ShowReaderNotice();
            return;
        }
        int serial = _readerSerial;
        var page = tab.Page;
        try
        {
            _readerRequest = ReaderExtraction.Start(page, raw =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke((Action)(() =>
                {
                    if (serial != _readerSerial || IsDisposed) return;
                    _readerRequest = 0;
                    if (_showOverview || !ReferenceEquals(_active, tab) || tab.Page != page ||
                        !TryReaderAddress(DisplayedAddress(tab), out var current) || current.AbsoluteUri != address.AbsoluteUri)
                        return;
                    if (ReaderExtraction.Parse(raw, address) is { } article) OpenReaderView(tab, address, article);
                    else ShowReaderNotice();
                }));
            });
            ExpireReaderRequest(_readerRequest, serial);
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or InvalidOperationException)
        {
            ShowReaderNotice();
        }
    }

    private async void ExpireReaderRequest(nint request, int serial)
    {
        await Task.Delay(5000);
        if (IsDisposed || serial != _readerSerial || _readerRequest != request) return;
        ReaderExtraction.Cancel(request);
        _readerRequest = 0;
    }

    private static bool TryReaderAddress(string value, out Uri address)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var parsed) && parsed.Scheme is "http" or "https" &&
            parsed.Host.Length != 0 && parsed.UserInfo.Length == 0)
        {
            address = parsed;
            return true;
        }
        address = null!;
        return false;
    }

    private void ShowReaderNotice() =>
        ScarfariDialog.Notice(this, "Reader View is available for readable articles with unrestricted text.",
            "Reader View unavailable");

    private void OpenReaderView(Tab tab, Uri address, ReaderExtraction.Article article)
    {
        bool light = CurrentLook.Theme == "Light";
        var bg = SystemInformation.HighContrast ? SystemColors.Window :
            light ? Color.FromArgb(249,247,241) : Color.FromArgb(30,32,35);
        var ink = SystemInformation.HighContrast ? SystemColors.WindowText :
            light ? Color.FromArgb(32,33,35) : Color.FromArgb(235,233,225);
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = bg, ForeColor = ink,
            AccessibleName = "Reader View" };
        var outer = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = bg, ColumnCount = 3, RowCount = 2 };
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16));
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16));
        outer.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var done = new Button { Text = "Done", Dock = DockStyle.Top, Height = 34, AccessibleName = "Exit Reader View",
            Margin = new Padding(0,6,10,0), FlatStyle = FlatStyle.Flat, BackColor = bg, ForeColor = ink };
        done.FlatAppearance.BorderSize = 0;
        done.Click += (_, _) => CloseReaderView();
        var source = new Label { Text = address.IdnHost, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill,
            BackColor = bg, ForeColor = ink, AutoEllipsis = true, Padding = new Padding(3,0,0,0) };
        var text = new RichTextBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = bg,
            ForeColor = ink, ReadOnly = true, DetectUrls = false, WordWrap = true, AccessibleName = "Article text",
            Margin = new Padding(0,0,0,22) };
        using var heading = new Font("Segoe UI", 25, FontStyle.Bold);
        using var paragraph = new Font("Georgia", 15);
        text.SelectionFont = heading;
        text.AppendText(article.Title + "\n\n");
        text.SelectionFont = paragraph;
        text.AppendText(article.Text);
        text.Select(0,0);
        outer.Controls.Add(source,1,0);
        outer.Controls.Add(done,2,0);
        outer.Controls.Add(text,1,1);
        panel.Controls.Add(outer);
        _readerOwner = tab;
        _readerAddress = address.AbsoluteUri;
        _readerText = article.Text;
        _readerPanel = panel;
        _area.Controls.Add(panel);
        panel.BringToFront();
        tab.SetPresented(false);
        text.Focus();
    }

    private void ValidateReaderView()
    {
        if (_readerPanel is not null && (_showOverview || !ReferenceEquals(_readerOwner, _active) ||
            !TryReaderAddress(DisplayedAddress(_active), out var current) || current.AbsoluteUri != _readerAddress))
            CloseReaderView();
    }

    private bool CloseReaderView()
    {
        ++_readerSerial;
        if (_readerRequest != 0)
        {
            ReaderExtraction.Cancel(_readerRequest);
            _readerRequest = 0;
        }
        if (_readerPanel is not { } panel) return false;
        var tab = _readerOwner;
        _readerPanel = null;
        _readerOwner = null;
        _readerAddress = "";
        _readerText = "";
        if (!Disposing && !IsDisposed)
        {
            UpdatePagePresentation();
            if (ReferenceEquals(_active, tab) && tab is { Window: not 0 }) Kit.SetFocus(tab.Window);
        }
        panel.Dispose();
        return true;
    }
}

internal static class ReaderExtraction
{
    internal sealed record Article(string Title, string Url, string Text);
    private static readonly Dictionary<nint, Action<string>> Requests = [];
    private static nint _serial;
    private static readonly Kit.ScriptResult End = (value, error, info) =>
    {
        if (!Requests.Remove(info, out var run)) return;
        try { run(error == 0 && value != 0 && WKGetTypeID(value) == WKStringGetTypeID() ? Kit.ReadString(value, 524288) : ""); }
        catch (Exception) { /* Never propagate across the native callback boundary. */ }
    };
    internal static nint Start(nint page, Action<string> receive)
    {
        var id = ++_serial;
        var script = Kit.WKStringCreateWithUTF8CString(Script);
        Requests.Add(id, receive);
        try { Kit.CallScriptWithoutUserGesture(page, script, id, End); }
        catch { Requests.Remove(id); throw; }
        finally { Kit.Release(script); }
        return id;
    }
    internal static void Cancel(nint id) => Requests.Remove(id);
    internal static Article? Parse(string raw, Uri expected)
    {
        try
        {
            var result = JsonSerializer.Deserialize<Article>(raw);
            if (result is not { Text.Length: >=160 and <=61000, Title.Length: <=256, Url.Length: >0 } ||
                !Uri.TryCreate(result.Url, UriKind.Absolute, out var actual) || actual.AbsoluteUri != expected.AbsoluteUri)
                return null;
            return result with { Title = string.IsNullOrWhiteSpace(result.Title) ? expected.IdnHost : result.Title };
        }
        catch (JsonException) { return null; }
    }

    [DllImport("WebKit2.dll")] private static extern nuint WKGetTypeID(nint value);
    [DllImport("WebKit2.dll")] private static extern nuint WKStringGetTypeID();
    internal const string Script = """
        if (!document.body) return "";
        const article = document.querySelector('article,[role="article"]') ||
            document.querySelector('main,[role="main"]');
        const gate = 'dialog[open],[aria-modal=true],[data-paywall],[data-locked=true],[class*="paywall" i],[id*="paywall" i]';
        const skip = 'nav,footer,aside,form,button,svg,script,style,template,noscript,[hidden],[inert],[aria-hidden=true]';
        const visible = (el, rect) => {
            if (!el || !rect || rect.width < 1 || rect.height < 1 || el.closest(skip)) return false;
            for (let n = el; n; n = n.parentElement) {
                const css = getComputedStyle(n);
                if (css.display === 'none' || css.visibility !== 'visible' || Number(css.opacity) < .1 ||
                    css.contentVisibility === 'hidden' || css.filter.includes('blur(') ||
                    css.clip !== 'auto' || (css.clipPath && css.clipPath !== 'none')) return false;
                if (n !== document.body && n !== document.documentElement && /hidden|clip|scroll|auto/.test(css.overflowX + css.overflowY)) {
                    const r = n.getBoundingClientRect();
                    if (rect.left < r.left - 1 || rect.right > r.right + 1 || rect.top < r.top - 1 || rect.bottom > r.bottom + 1)
                        return false;
                }
            }
            return true;
        };
        if (!article || !visible(article, article.getBoundingClientRect()) ||
            Array.from(document.querySelectorAll(gate)).some(el => visible(el, el.getBoundingClientRect()))) return "";
        for (const data of document.querySelectorAll('script[type="application/ld+json"]')) {
            if (/"isAccessibleForFree"\s*:\s*(?:false|"false")/i.test(data.textContent)) return "";
        }
        const range = document.createRange(), blocks = [];
        let count = 0;
        for (const block of article.querySelectorAll('h1,h2,h3,h4,p,blockquote,pre,li')) {
            if (block.querySelector('p,li,blockquote,pre') || block.closest(skip)) continue;
            const walker = document.createTreeWalker(block, NodeFilter.SHOW_TEXT), pieces = [];
            for (let node; (node = walker.nextNode()) && count < 58000;) {
                range.selectNodeContents(node);
                const rect = range.getBoundingClientRect();
                if (!visible(node.parentElement, rect)) continue;
                const piece = node.textContent.slice(0,58000-count);
                count += piece.length;
                pieces.push(piece);
            }
            const line = pieces.join('').replace(/\s+/g,' ').trim();
            if (line) blocks.push(line);
            if (count >= 58000 || blocks.length >= 500) break;
        }
        const text = blocks.join('\n\n');
        if (text.length < 160 || !article.querySelector('p')) return "";
        return JSON.stringify({Title:document.title.slice(0,256), Url:location.href, Text:text});
        """;
}


