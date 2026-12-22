using System.Text.Json;

internal sealed partial class Browser
{
    private Panel? _findBar;
    private TextBox? _findInput;
    private Label? _findResult;
    private System.Windows.Forms.Timer? _findDebounce;
    private BrowserFindEngine? _findEngine;
    private VideoSurface? _findVideo;
    private Tab? _findTab;
    private string _findLastQuery = "";
    private string _findAddress = "";
    private long _findRequest;

    private bool PageFindOpen => _findBar is { Visible: true };

    private void OpenPageFind()
    {
        if (_showOverview || _active is not { } tab || (ActiveVideo is null && tab.ShowsSharedStart)) return;
        if (!PageFindOpen || _findTab != tab) {
            ClosePageFind();
            EnsurePageFindBar();
            _findTab = tab;
            _findVideo = ActiveVideo;
            _findAddress = DisplayedAddress(tab);
            if (_findVideo is null && tab.Page != IntPtr.Zero)
                _findEngine = new BrowserFindEngine(tab.Page, FindResultReceived);
            _findBar!.Visible = true;
            PositionPageFind();
            _findBar.BringToFront();
        }
        _findInput!.Focus();
        _findInput.SelectAll();
        if (_findInput.Text.Length != 0 && _findLastQuery.Length == 0) StepPageFind(backward: false);
    }

    private void EnsurePageFindBar()
    {
        if (_findBar is not null) return;
        var bar = _findBar = new Panel {
            BackColor = Surface, ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle,
            Visible = false, AccessibleName = "Find in page"
        };
        _findInput = new TextBox {
            BorderStyle = BorderStyle.FixedSingle, BackColor = Chrome, ForeColor = Ink,
            AccessibleName = "Find in page", PlaceholderText = "Find in page", MaxLength = 512
        };
        _findResult = new Label { TextAlign = ContentAlignment.MiddleRight, ForeColor = Ink, AutoEllipsis = true };
        var previous = FindButton("↑", "Previous match (Shift+Enter)");
        var next = FindButton("↓", "Next match (Enter)");
        var close = FindButton("×", "Close Find (Escape)");
        bar.Controls.AddRange([_findInput, _findResult, previous, next, close]);
        Controls.Add(bar);
        bar.SizeChanged += (_, _) => {
            int Px(int v) => (int)Math.Round(v * DeviceDpi / 96d);
            var size = Px(28);
            var middle = Math.Max(0, (bar.ClientSize.Height - size) / 2);
            close.Bounds = new Rectangle(bar.ClientSize.Width - size - Px(5), middle, size, size);
            next.Bounds = new Rectangle(close.Left - size, middle, size, size);
            previous.Bounds = new Rectangle(next.Left - size, middle, size, size);
            var labelWidth = Math.Min(Px(82), Math.Max(0, previous.Left - Px(74)));
            _findResult.Bounds = new Rectangle(previous.Left - labelWidth, middle, labelWidth, size);
            _findInput.Bounds = new Rectangle(Px(7), middle + Px(2), Math.Max(1, _findResult.Left - Px(13)), size);
        };
        _findDebounce = new System.Windows.Forms.Timer { Interval = 130 };
        _findDebounce.Tick += (_, _) => { _findDebounce.Stop(); StepPageFind(backward: false); };
        _findInput.TextChanged += (_, _) => {
            if (!PageFindOpen) return;
            _findLastQuery = "";
            _findRequest++;
            _findResult.Text = "";
            _findDebounce.Stop();
            if (_findInput.Text.Length != 0) _findDebounce.Start();
            else if (_findEngine is not null) _findEngine.Hide();
        };
        _findInput.KeyDown += (_, e) => {
            if (e.KeyCode is not (Keys.Enter or Keys.Escape)) return;
            e.Handled = true; e.SuppressKeyPress = true;
            if (e.KeyCode == Keys.Escape) ClosePageFind(focusPage: true);
            else StepPageFind(e.Shift);
        };
        previous.Click += (_, _) => { StepPageFind(backward: true); _findInput.Focus(); };
        next.Click += (_, _) => { StepPageFind(backward: false); _findInput.Focus(); };
        close.Click += (_, _) => ClosePageFind(focusPage: true);
        _area.LocationChanged += (_, _) => PositionPageFind();
        _area.SizeChanged += (_, _) => PositionPageFind();
    }

    private Button FindButton(string glyph, string description)
    {
        var button = new Button { Text = glyph, AccessibleName = description, FlatStyle = FlatStyle.Flat, BackColor = Surface, ForeColor = Ink };
        button.FlatAppearance.BorderSize = 0;
        return button;
    }

    private void PositionPageFind()
    {
        if (_findBar is not { Visible: true } bar) return;
        int Px(int v) => (int)Math.Round(v * DeviceDpi / 96d);
        var width = Math.Min(Px(354), Math.Max(Px(185), _area.Width - Px(16)));
        bar.Bounds = new Rectangle(Math.Max(_area.Left, _area.Right - width - Px(11)), _area.Top + Px(8), width, Px(43));
    }

    private async void StepPageFind(bool backward)
    {
        _findDebounce?.Stop();
        if (!PageFindOpen || _findTab != _active || _findInput is null || _findResult is null) return;
        var query = _findInput.Text;
        if (query.Length == 0) return;
        if (!string.Equals(_findAddress, DisplayedAddress(_active), StringComparison.Ordinal)) {
            ClosePageFind(); OpenPageFind(); return;
        }
        _findLastQuery = query;
        var generation = ++_findRequest;
        if (_findEngine is { } engine) {
            if (!engine.Find(query, backward)) _findResult.Text = "Unavailable";
            return;
        }
        if (_findVideo is not { } video) { _findResult.Text = "Unavailable"; return; }
        try {
            var text = JsonSerializer.Serialize(query);
            var reverse = backward ? "true" : "false";
            // WebView2's pinned SDK lacks the native Find interface. Use the engine's
            // existing text search without collecting or rewriting document contents.
            var task = video.EvaluateForCheck($"typeof window.find === 'function' ? window.find({text}, false, {reverse}, true, false, false, false) : null");
            var result = task is null ? null : await task;
            if (generation != _findRequest || !PageFindOpen || _findVideo != video ||
                !string.Equals(_findAddress, video.Address, StringComparison.Ordinal)) return;
            _findResult.Text = result switch { "true" => "Found", "false" => "No matches", _ => "Unavailable" };
        } catch (Exception e) when (e is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException) {
            if (generation == _findRequest && PageFindOpen) _findResult.Text = "Unavailable";
        }
    }

    private void FindResultReceived(string query, uint count)
    {
        if (!PageFindOpen || _findTab != _active || _findResult is null || _findInput?.Text != query ||
            !string.Equals(_findAddress, DisplayedAddress(_active), StringComparison.Ordinal)) return;
        _findResult.Text = count switch { 0 => "No matches", 1 => "1 match", >= 1000 => "1,000+ matches", _ => $"{count} matches" };
    }

    private void ClosePageFind(bool focusPage = false)
    {
        _findRequest++;
        _findDebounce?.Stop();
        _findEngine?.Dispose();
        _findEngine = null;
        _findVideo = null;
        _findTab = null;
        _findAddress = "";
        _findLastQuery = "";
        if (_findResult is not null) _findResult.Text = "";
        if (_findBar is not null) _findBar.Visible = false;
        if (focusPage && !IsDisposed && !Disposing) FocusPage();
    }

    private void DisposePageFind()
    {
        ClosePageFind();
        _findDebounce?.Dispose();
        _findDebounce = null;
    }
}
