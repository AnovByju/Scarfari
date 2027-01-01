using System.Runtime.InteropServices;

// Opt-in integration check. Opens the four public sites in a fresh window.
internal sealed partial class Browser
{
    private readonly bool _inputCheck;
    private readonly long _inputStarted = Environment.TickCount64;
    private readonly List<string> _steps = [];
    private int _favorite;
    private readonly int[] _targets = [0,3,2];
    private bool _videoVisible;
    private bool _youtubeRequested;
    private string? _youtubeColors;

    private bool ClickHome(Button button)
    {
        var p = new Point(button.Width/2,button.Height/2);
        var target = new Point(button.Left+p.X,button.Top+p.Y);
        if (!_home.Visible || !button.Visible ||
            WindowChrome.TestImmediateChild(_area.Handle,target) != _home.Handle ||
            WindowChrome.TestImmediateChild(_home.Handle,target) != button.Handle) return false;
        // Validate both native hit targets, then invoke without moving the user's pointer.
        button.PerformClick();
        return true;
    }

    private void CheckHomeInput()
    {
        long now = Environment.TickCount64-_inputStarted;
        void Log(string line) => _steps.Add($"{now} ms  {line}");
        void End(string line, int code = 1) {
            Log(line);
            FinishSmoke(string.Join(Environment.NewLine,_steps),code);
        }
        if (now > 45000) { End($"FAIL stage {_stage}, active={_active?.Label.Text}"); return; }
        if (_active is not { } tab) return;
        switch (_stage) {
            case 0:
                NavigateTab(tab,"https://www.youtube.com/");
                if(tab.Page==0){End("FAIL native WebKit route");return;}
                Log("Opening YouTube in WebKit");
                _stage++;
                break;
            case 1:
                if(tab.Page==0 || tab.RendererStopped){End("FAIL native video view");return;}
                if(!_videoVisible && tab.Host.Visible && !_home.Visible) {
                    _videoVisible=true;
                    Log("YouTube WebKit view revealed");
                }
                if(Kit.WKPageGetEstimatedProgress(tab.Page)<.95 || !Uri.TryCreate(Kit.ReadUrl(tab.Page),UriKind.Absolute,out var videoAddress) ||
                    videoAddress.Host!="www.youtube.com" || Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page)).Length==0)break;
                if(!_videoVisible){End("FAIL YouTube did not load");return;}
                if(!_youtubeRequested){
                    _youtubeRequested=true;
                    PageMediaPresentation.Run(tab.Page,"return getComputedStyle(document.documentElement).filter;",raw=>_youtubeColors=raw);
                    return;
                }
                if(_youtubeColors is null)break;
                if(_youtubeColors!="none"){End("FAIL YouTube page filter "+_youtubeColors);return;}
                Log("YouTube navigation complete in WebKit, no root filter");
                _toolbar.ClickPlusForSmoke();
                if (_items.Count != 2 || !_home.Visible) { End("FAIL +"); return; }
                _stage++;
                break;
            case 2:
                if (!CaptureStartWallpaper()) { End("FAIL wallpaper"); return; }
                if (!ClickHome(_home.Edit) || !_home.Editing) { End("FAIL Edit did not open"); return; }
                Log("Edit opened");
                _stage++;
                break;
            case 3:
                using (var frame = new Bitmap(_home.Width,_home.Height)) {
                    _home.DrawToBitmap(frame,_home.ClientRectangle);
                    frame.Save(Path.ChangeExtension(_smoke!,".editor.png"));
                }
                if (!ClickHome(_home.Edit) || _home.Editing) { End("FAIL Edit did not close"); return; }
                SelectTab(_items[0]);
                _stage++;
                break;
            case 4:
                if (_home.Visible || !tab.Host.Visible || tab.Page==0) { End("FAIL switching to video"); return; }
                SelectTab(_items[1]);
                if (!_home.Visible || _items[0].Host.Visible) { End("FAIL returning to Start Page"); return; }
                Log("Start Page visible on return from video");
                _stage++;
                break;
            case 5:
                _toolbar.FocusAddress(true);
                int index = _targets[_favorite];
                if (!ClickHome(_home.Favorite(index)) || tab.ShowsSharedStart || tab.Page == 0 || _home.Visible) {
                    End($"FAIL favorite {index}"); return;
                }
                Log($"Selected {StartPage.Favorites[index].Label}");
                _stage++;
                break;
            case 6:
                string expected = new Uri(StartPage.Favorites[_targets[_favorite]].Url).Host;
                if (Kit.WKPageGetEstimatedProgress(tab.Page)<.95 ||
                    !Uri.TryCreate(Kit.ReadUrl(tab.Page),UriKind.Absolute,out var actual) ||
                    actual.Host != expected || Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page)).Length == 0) break;
                Log($"Loaded {expected} title={tab.Label.Text}");
                if (++_favorite == _targets.Length) {
                    ClientSize = new Size(610,430);
                    while (_items.Count < 20) AddTab(false);
                    _stage++;
                    return;
                }
                MoveHistory(false);
                _stage=5;
                break;
            case 7:
                foreach (var item in _items.AsEnumerable().Reverse()) {
                    SelectTab(item);
                    if (!_tabs.LayoutFits() || !_tabs.ClientRectangle.Contains(item.Strip.Bounds)) {
                        End($"FAIL selected tab outside bar {item.Strip.Bounds}"); return;
                    }
                }
                SelectTab(_items[^1]);
                if (!_home.CheckEditor()) { End("FAIL narrow editor"); return; }
                SetSidebar(true,animate:false);
                if (!_home.Visible || _home.Width != _area.Width || !_home.CheckEditor()) {
                    End("FAIL narrow Sidekick layout"); return;
                }
                if (!ClickHome(_home.Edit) || !_home.Editing || !ClickHome(_home.Edit) || _home.Editing) {
                    End("FAIL Edit pointer with narrow Sidekick"); return;
                }
                using (var narrow = new Bitmap(_home.Width,_home.Height)) {
                    _home.DrawToBitmap(narrow,_home.ClientRectangle);
                    narrow.Save(Path.ChangeExtension(_smoke!,".narrow.png"));
                }
                SetSidebar(false,animate:false);
                End("PASS Edit, tab switching, favorite destinations and 20 tabs at narrow width",0);
                break;
        }
    }
}