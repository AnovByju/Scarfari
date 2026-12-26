using System.Runtime.InteropServices;

internal static class Program
{
    internal static bool ShuttingDown { get; private set; }
    internal static bool IsAutomatedFixture { get; private set; }

    [STAThread]
    static int Main(string[] args)
    {
        string? result = args.Length == 2 && args[0] is "--smoke" or "--search-check" or "--perf-check" or "--blank-check" or "--video-check" or "--youtube-check" or "--website-dark-check" or "--public-video-check" or "--direct-url-check" or "--edge-video-check" or "--sidebar-motion-check" or "--start-input-check" or "--settings-check" or "--search-popup-check" or "--crash-log-check" or "--wallpaper-resize-check" or "--dark-glass-check" or "--overview-style-check" or "--navigation-check" or "--tahoe-chrome-check" or "--renderer-recovery-check" or "--preview-session-check" or "--input-panel-check" or "--save-sheet-check" or "--download-feedback-check" ? Path.GetFullPath(args[1]) : null;
        IsAutomatedFixture = result is not null;
        bool installed=false;
        var phase = CrashDiagnostics.Area.Startup;
        try {
            if (args.FirstOrDefault() == "--crash-log-check" && result is not null) {
                CrashDiagnosticsFixture.Run(result);
                return 0;
            }
            installed=!IsAutomatedFixture && DefaultBrowserIntegration.ConfigureInstalledRuntime();
            using var activation=installed && args.FirstOrDefault()!="--profile"?new InstalledBrowserActivation():null;
            if(activation is {Owner:false})return activation.Forward(InstalledBrowserActivation.Address(args))?0:1;
            using var profileLease=ScarfariProfiles.Enter(args);
            if (result is null) CrashDiagnostics.Initialize(BrowserPreferences.Load().LocalCrashReports);
            AppDomain.CurrentDomain.UnhandledException += (_, e) => {
                if(e.IsTerminating && e.ExceptionObject is Exception error)
                    CrashDiagnostics.Record(CrashDiagnostics.Area.Runtime, error);
            };
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.FirstOrDefault() == "--save-sheet-check" && result is not null) return SaveDownloadSheet.RunFixture(result) ? 0 : 1;
            if (args.FirstOrDefault() == "--download-feedback-check" && result is not null) return SafariDownloads.CheckFeedbackForFixture(result) ? 0 : 1;
            Kit.Initialize();
            var dashboard = Browser.DashboardAddress(args);
            var direct = args.Length == 1 && Uri.TryCreate(args[0],UriKind.Absolute,out var uri) &&
                uri.Scheme is "http" or "https" && uri.Host.Length > 0 && uri.UserInfo.Length == 0 ? uri.AbsoluteUri : null;
            using var window = new Browser(result, args.Length == 2 && args[0] == "--search-check", args.Length == 2 && args[0] == "--perf-check", args.Length == 2 && args[0] == "--blank-check", args.Length == 2 && args[0] == "--video-check", args.Length == 2 && args[0] == "--youtube-check", args.Length == 2 && args[0] == "--website-dark-check", args.Length == 1 && args[0] is "--sidekick" or "--sidechick", args.Length == 2 && args[0] == "--public-video-check", dashboard?.AbsoluteUri ?? direct, args.Length == 2 && args[0] == "--direct-url-check", args.Length == 2 && args[0] == "--edge-video-check", args.Length == 2 && args[0] == "--sidebar-motion-check", args.Length == 2 && args[0] == "--start-input-check", args.Length == 2 && args[0] == "--settings-check", args.Length == 2 && args[0] == "--search-popup-check", args.Length == 2 && args[0] == "--wallpaper-resize-check", args.Length == 2 && args[0] == "--dark-glass-check", args.Length == 2 && args[0] == "--overview-style-check", args.Length == 2 && args[0] == "--navigation-check",args.Length == 2 && args[0] == "--tahoe-chrome-check",args.Length == 2 && args[0] == "--renderer-recovery-check", args.Length == 2 && args[0] == "--preview-session-check",args.Length == 2 && args[0] == "--input-panel-check");
            if (dashboard is not null) window.EnableBuildDashboard(dashboard);
            phase = CrashDiagnostics.Area.Browser;
            ScarfariWindows.Run(window,restore:args.Length==0 || ScarfariProfiles.IsCustom,fixture:result is not null,activation:activation);
            return window.SmokeExitCode;
        } catch (Exception ex) {
            ShuttingDown = true;
            if (result is null) {
                CrashDiagnostics.Record(phase, ex);
                ScarfariDialog.Notice(null,"Scarfari encountered an unexpected error and needs to close.\n\nIf local crash reports are enabled, you can review the report after reopening Scarfari in Settings > Advanced.", "Scarfari stopped");
            }
            else File.WriteAllText(result, ex.ToString());
            return 1;
        }
    }
}

internal sealed partial class Browser : Form, IMessageFilter
{
    private static readonly Color Ink = SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(227,233,242);
    private static readonly Color Chrome = SystemInformation.HighContrast ? SystemColors.Window : Color.FromArgb(26,28,32);
    private static readonly Color Surface = SystemInformation.HighContrast ? SystemColors.Window : Color.FromArgb(43,47,54);
    private static readonly Color Selected = SystemInformation.HighContrast ? SystemColors.Highlight : Color.FromArgb(49,72,99);
    private static Color PageMatte => SystemInformation.HighContrast ? SystemColors.Window : Color.FromArgb(23,25,28);
    private readonly StartViewport _area = new() { BackColor = PageMatte };
    private bool _committingStartResize;
    private Size _startCommittedSize;
    private readonly bool _wallpaperResizeCheck,_darkGlassCheck,_overviewStyleCheck;
    private int _startResizeFrames;
    private bool HasNativeStart => _home is { Visible:true } && !_showOverview && !_closing;
    private readonly ResizeFrame _resizeFrame = new();
    private readonly StartSurface _home = new();
    private readonly SafariSearchPopup _suggestions = new();
    private SafariDownloads? _downloads;
    private bool _refreshingAddress, _closing;
    private readonly bool _searchPopupCheck;
    private readonly BrowserPreferences _preferences;
    private readonly bool _settingsCheck;
    private PreferencesWindow? _settingsWindow;
    private AppearanceControls? _appearanceControls;
    private AppearanceLook? _previewLook;
    private AppearanceLook CurrentLook => _previewLook ?? _preferences.Look;
    private bool ShowTabStrip => _items.Count>1 || _preferences.AlwaysShowTabs && _items.Count>0;
    private HomeAppearance _homeAppearance => _home.Appearance;
    private Tab? _resizeTab;
    private bool _inNativeSizeMove,_captionMoved,_captionCancelled;
    private Rectangle _captionStartBounds;
    private Rectangle? _edgeSnappedBounds;
    private bool _fullscreen;
    private Size _fullscreenMonitorSize;
    private bool _wasMaximized;
    private bool _fullscreenToggleQueued;
    private bool _fullscreenChromeVisible, _sidebarBeforeFullscreen, _overviewBeforeFullscreen, _batchingViewport, _layingOutClient;
    private readonly Panel _fullscreenEdge = new() { Visible = false, Cursor = Cursors.Hand, BackColor = Chrome, AccessibleName = "Reveal fullscreen toolbar" };
    private readonly SafariTabStrip _tabs = new();
    private readonly AddressField _address = new() { BorderStyle = BorderStyle.None, BackColor = Surface, ForeColor = Ink, PlaceholderText = "Search or enter website name", Dock = DockStyle.Fill };
    private readonly Control _back, _forward;
    private readonly SafariToolbar _toolbar;
    private readonly Sidechick _sidebar = new();
    private readonly AnimationPulse _sidebarMotion=new();
    private readonly DirectCompositionSidebar _dcompSidebar=new();
    private bool _sidebarRequested;
    private Tab? _sidebarViewportTab;
    private double _sidebarReveal, _sidebarFrom, _sidebarVelocity, _sidebarInitialVelocity;
    private long _sidebarBegan;
    private double _sidebarDeliveredMs;
    private readonly bool _sidebarMotionCheck;
    private int _sidebarTestPhase, _sidebarOpenSteps, _sidebarCloseSteps;
    private readonly SafariTabOverview _overview = new() { Dock=DockStyle.Fill, Visible=false };
    private bool _showOverview, _overviewClosing;
    private long _overviewTransitionRevision;
    private readonly Dictionary<Tab,(string Url,int Generation,nint Window,Bitmap Image,Color? TopEdge)> _tabPreviews=new();
    private Bitmap? _overviewHomePreview;
    private ChromePalette _overviewPalette;
    private readonly List<Tab> _items = new();
    private readonly System.Windows.Forms.Timer _update = new() { Interval = 220 };
    private readonly System.Windows.Forms.Timer _viewportSettle = new() { Interval = 145 };
    private readonly System.Windows.Forms.Timer _fullscreenHover = new() { Interval = 70 };
    private readonly string? _smoke;
    private readonly PerformanceCheck? _perfCheck;
    private readonly SearchCompatibilityCheck? _searchCheck;
    private readonly DateTime _deadline = DateTime.UtcNow.AddSeconds(35);
    private IntPtr _context, _store;
    private Tab? _active;
    private readonly Dictionary<Tab,VideoSurface> _videoViews = new();
    private Task<Microsoft.Web.WebView2.Core.CoreWebView2Environment>? _videoEnvironment;
    private VideoSurface? ActiveVideo => _active is { } tab && _videoViews.TryGetValue(tab,out var video) ? video : null;
    private string DisplayedAddress(Tab? tab) => tab is null ? "" :
        _videoViews.TryGetValue(tab,out var video) ? video.Address :
        tab.RestoreAddress is { } pending ? pending :
        tab.ShowsSharedStart || tab.Page == IntPtr.Zero ? "" : tab.ReadAddressForShell();
    private void ReleaseVideo(Tab tab)
    {
        if (!_videoViews.Remove(tab,out var video)) return;
        video.Dispose();
        tab.Strip.Video = false;
    }
    private readonly BlankTabCheck? _blankCheck;
    private readonly AdaptiveVideoCheck? _videoCheck;
    private readonly YouTubePlaybackCheck? _youtubeCheck;
    private readonly EdgeVideoCheck? _edgeVideoCheck;
    private readonly PublicVideoCheck? _publicVideoCheck;
    private readonly bool _directOpenCheck;
    private bool _directHistoryProbed;
    private readonly WebsiteAppearanceCheck? _appearanceCheck;
    private bool UseSharedStart => _previewSessionCheck || _overviewStyleCheck || _darkGlassCheck || _wallpaperResizeCheck || _sidebarMotionCheck || _edgeVideoCheck is not null || _inputCheck || _smoke is null || _blankCheck is not null || _navigationCheck is not null || _tahoeChromeCheck;
    private Tab? DisplayedTab => ActiveVideo is not null || _active?.ShowsSharedStart == true ? null : _active;
    private int _stage, _backgroundPoll;
    private readonly NavigationVisualCheck? _navigationCheck;
    private readonly bool _tahoeChromeCheck;
    private long _previewCaptureAfter;
    private int _siteTintAttempts;
    private GlassBackdrop? _pageGlassBackdrop;
    private IntPtr _chromePage, _wallpaperPage;
    private int _wallpaperTop = -1;
    private string _chromeAddress = "";
    private Color? _siteTint,_authoredSiteTopEdge;
    private nint _tintRequest;
    private long _tintNext;
    private Size _windowedSmokeViewport, _fullscreenSmokeViewport;
    private Rectangle _normalSmokeFrame;
    private int _fullscreenSmokeCycles;
    private bool _refractionSmoke;
    private bool _refractionColorSmoke;
    private bool _startWallpaperSmoke;
    private DateTime? _refractionSmokeStarted;
    internal int SmokeExitCode { get; private set; }
    private static string Home => StartPage.Html;

    public Browser(string? smoke, bool searchCheck = false, bool perfCheck = false, bool blankCheck = false, bool videoCheck = false, bool youtubeCheck = false, bool appearanceCheck = false, bool showSidechick = false, bool publicVideoCheck = false, string? initialAddress = null, bool directOpenCheck = false, bool edgeVideoCheck = false, bool sidebarMotionCheck = false, bool inputCheck = false,bool settingsCheck=false,bool searchPopupCheck=false,bool wallpaperResizeCheck=false,bool darkGlassCheck=false,bool overviewStyleCheck=false,bool navigationCheck=false,bool tahoeChromeCheck=false,bool rendererRecoveryCheck=false,bool previewSessionCheck=false,bool inputDebugCheck=false)
    {
        _smoke = smoke;
        _wallpaperResizeCheck = wallpaperResizeCheck;
        _darkGlassCheck = darkGlassCheck;
        _overviewStyleCheck=overviewStyleCheck;
        _area.PaintStart = canvas => {
            if (!HasNativeStart) return false;
            _home.PaintBackdrop(canvas,_area.ClientRectangle);
            return true;
        };
        _settingsCheck=settingsCheck;
        _searchPopupCheck=searchPopupCheck;
        _preferences=smoke is null ? BrowserPreferences.Load() : new();
        SyncAppearanceEffects();
        _inputCheck = inputCheck;
        _sidebarMotionCheck=sidebarMotionCheck;
        _previewSessionCheck=previewSessionCheck;
        _inputDebugCheck=inputDebugCheck;
        if (edgeVideoCheck) _edgeVideoCheck = new();
        if(publicVideoCheck) _publicVideoCheck=new PublicVideoCheck();
        if (appearanceCheck) _appearanceCheck = new WebsiteAppearanceCheck();
        _directOpenCheck=directOpenCheck;
        if (blankCheck || directOpenCheck || rendererRecoveryCheck) _blankCheck = new BlankTabCheck();
        if (videoCheck) _videoCheck = new AdaptiveVideoCheck(smoke!);
        if (youtubeCheck) _youtubeCheck = new YouTubePlaybackCheck(Environment.GetEnvironmentVariable("SCARFARI_CHECK_ACCELERATED") == "1", Environment.GetEnvironmentVariable("SCARFARI_CHECK_MINIBROWSER_MEDIA") == "1");
        if (searchCheck) _searchCheck = new SearchCompatibilityCheck();
        if (navigationCheck) _navigationCheck = new NavigationVisualCheck();
        _tahoeChromeCheck = tahoeChromeCheck;
        _rendererRecoveryCheck = rendererRecoveryCheck;
        if (perfCheck) _perfCheck = new PerformanceCheck();
        Text = "Scarfari | Safari Reference · Google Search compatibility";
        if (!ScarfariProfiles.IsCustom)
        {
            var applicationIcon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (applicationIcon is not null)
            {
                Icon = applicationIcon;
                Disposed += (_, _) => applicationIcon.Dispose();
            }
        }
        AddProfileWindowIdentity();
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;
        ForeColor = Ink;
        BackColor = PageMatte;
        MinimumSize = new(570, 390);
        ClientSize = new(1110, 730);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.None;
        _toolbar = new SafariToolbar(this, _address, ToggleSidebar,
            () => {MoveHistory(false);FocusPage();}, () => {MoveHistory(true);FocusPage();},
            () => {ReloadOrStop();FocusPage();}, AddUserTab, ToggleOverview, CopyPageLink, ToggleFullscreen, MinimizeWindow, anchor => { _suggestions.Dismiss(); _downloads?.Toggle(anchor); });
        _toolbar.PageMenuRequested+=ShowPageMenu;
        _toolbar.PictureInPictureRequested+=ToggleMediaPictureInPicture;
        _toolbar.AddressDropped+=address=>{if(_active is {} tab){_suggestions.Dismiss();NavigateTab(tab,address);FocusPage();}};
        _toolbar.SidebarMenuRequested+=anchor=>_sidebar.OpenToolbarActions(anchor);
        _toolbar.Dock = DockStyle.None;
        _back = _toolbar.Back;
        _forward = _toolbar.Forward;
        _sidebar.AttachLibrary(_smoke is null?SavedPages.Shared.Value:new SavedPages());
        WireProfileFavorites();
        _home.FavoriteRenamed+=RenameStartFavorite;
        _home.FavoriteMoved+=ReorderStartFavorite;
        _sidebar.ActivateTab += SelectTab;
        _sidebar.CloseTab += CloseTab;
        _sidebar.OpenUrl += url => { if (_active is { } active) {NavigateTab(active,url);FocusPage();} };
        _sidebar.NewTab += AddUserTab;
        _sidebar.OpenSettings+=OpenSettings;
        _sidebar.HidePanel += ToggleSidebar;
        _area.Controls.Add(_overview);
        _area.Controls.Add(_resizeFrame);
        _area.Controls.Add(_home);
        _home.AppearanceChanged += () => { _overviewHomePreview?.Dispose(); _overviewHomePreview=null; if (_home.Visible) UpdateChrome(true,false,""); };
        _home.OpenViewed+=OpenRecentViewed;
        _home.Open += address => {
            if (_showOverview || !_home.Visible || ActiveVideo is not null || _active is not { ShowsSharedStart:true } tab) return;
            NavigateTab(tab, _blankCheck is not null && address == StartPage.Favorites[0].Url ? _blankCheck.Address : address);
            FocusPage();
        };
        _home.ReopenRecent += index => {
            if(_home.Visible && !HasPrivateTab(_active)) ReopenClosedTab(index);
        };
        _home.ClearRecent += () => {
            if(!_home.Visible || HasPrivateTab(_active))return;
            _recentlyClosed.Clear();
            RefreshStartPageRecent();
        };
        AssignAppContextMenus();
        AttachAddressMenu();
        _overview.SetOverviewActions(()=>{SetOverview(false);FocusPage();},CloseOverviewBatch);
        Controls.Add(_area);
        Controls.Add(_sidebar);
        Controls.Add(_tabs);
        _tabs.CanDetachTab=CanDetachTab;
        _tabs.DragPreview=TabDragPreview;
        _tabs.TabDetached+=DetachTabAt;
        _tabs.OrderChanged += () => {
            _items.Sort((a,b) => _tabs.Controls.GetChildIndex(a.Strip).CompareTo(_tabs.Controls.GetChildIndex(b.Strip)));
            if (_sidebar.Visible) RefreshSidebar();
        };
        Controls.Add(_toolbar);
        Controls.Add(_fullscreenEdge);
        Controls.Add(_suggestions);
        _suggestions.Picked+=PickSuggestion;
        _address.TextChanged+=(_,_)=>RefreshSuggestions();
        _fullscreenEdge.MouseEnter += (_, _) => { if (_smoke is null) RevealFromFullscreenEdge(); };
        _fullscreenEdge.MouseDown += (_, _) => RevealFromFullscreenEdge();
        _address.GotFocus += (_, _) => {
            RefreshAddress(editing:true);
            if(!_home.Visible && _smoke is null && !_showOverview && _addressMenu?.Visible!=true)
                ShowQuickAccess();
        };
        _address.LostFocus += (_, _) => { CancelSmartWork(resetWarm:true); if(!_suggestions.Closing)_suggestions.Dismiss(); if (!IsDisposed && !Disposing && _addressMenu?.Visible!=true) RefreshAddress(); };
        _address.KeyDown += (_, e) => {
            if(e.KeyCode==Keys.Down && !_suggestions.Visible && _address.TextLength==0)ShowQuickAccess();
            if(e.KeyCode is Keys.Up or Keys.Down && _suggestions.Visible) { e.SuppressKeyPress=true; _suggestions.MoveSelection(e.KeyCode==Keys.Down?1:-1); }
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if(_suggestions.Selection is { } row) PickSuggestion(row); else Navigate(); }
            if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; _suggestions.Dismiss(); RefreshAddress(); FocusPage(); }
        };
        Shown += (_, _) => {
            var config = Kit.WKContextConfigurationCreate();
            try {
                _adGuardRequested=(_smoke is null || _youtubeCheck is not null && Environment.GetEnvironmentVariable("SCARFARI_QA_YOUTUBE_AD_FILTER")=="1" || _blankCheck is not null && Environment.GetEnvironmentVariable("SCARFARI_QA_PAGE_LOAD")=="1" && Environment.GetEnvironmentVariable("SCARFARI_QA_PAGE_ADGUARD")=="1") && _preferences.AdGuardEnabled;
                _adGuardConfigured=_adGuardRequested && AdGuardBundle.Configure(config);
                _context=Kit.WKContextCreateWithConfiguration(config);
                if(_adGuardConfigured)_adGuardConfigured=AdGuardBundle.Attach(_context);
            }
            finally { Kit.Release(config); }
            Kit.ConfigureCache(_context);
            _store = PreviewSiteSession.Open(_smoke is not null,_previewSessionCheck,out _previewSiteSession);
            if (_context == IntPtr.Zero || _store == IntPtr.Zero) throw new InvalidOperationException("WebKit initialization failed.");
            ApplyPrivacyTracking();
            _downloads=new SafariDownloads(this,_context,CreateGlassBackdrop,()=>_toolbar.Palette);
            InitializeToolbarCustomization();
            Application.AddMessageFilter(this);
            if (_smoke is null) _home.RestoreSavedAppearance();
            if(!OpenEmptyForTabTransfer && !RestoreSavedWindow()) AddTab(false,directOpenCheck ? _blankCheck!.Address : initialAddress ?? _preferences.LaunchAddress);
            if (showSidechick || _preferences.SidebarOnLaunch) SetSidebar(true,animate:false);
            ApplyWindowAppearance();
            if((_smoke is null && Environment.GetEnvironmentVariable("SCARFARI_ISOLATED_PREVIEW")=="1" &&
                Environment.GetEnvironmentVariable("SCARFARI_PREVIEW_SHOW_INPUT_DEBUG")=="1") ||
                (_youtubeCheck is not null && Environment.GetEnvironmentVariable("SCARFARI_QA_SHOW_DEBUG_ON_YOUTUBE")=="1")) ToggleInputDiagnostics();
            InitializePrecisionGestures();
            _update.Start();
            if(_smoke is null && !SuppressAppearanceReview && _preferences.OfferAppearanceReview)
                BeginInvoke(()=>ShowAppearanceControls(autoReview:true));
        };
        _update.Tick += (_, _) => Tick();
        _viewportSettle.Tick += (_, _) => {
            _viewportSettle.Stop();
            SynchronizeActiveViewport(repaint: true);
            ClearResizeFrame();
        };
        _fullscreenHover.Tick += (_, _) => PollFullscreenChrome();
        Deactivate += (_, _) => ResetPlayerCursor();
        FormClosed += (_, _) => ResetPlayerCursor();
        _sidebarMotion.Tick += (_, _) => AdvanceSidebar();
        ClientSizeChanged += (_, _) => {
            if (!_batchingViewport && !(_inNativeSizeMove && HasNativeStart)) QueueWindowCorners();
            if (_active is not null && !_batchingViewport && WindowState != FormWindowState.Minimized)
                QueueViewportRepaint();
        };
        ResizeEnd += (_, _) => QueueViewportRepaint();
        VisibleChanged += (_, _) => SyncEdgeInput();
        DpiChanged += (_, _) => BeginInvoke(() => UpdateWindowCorners());
    }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _cornerMask=default;
        WindowChrome.RefreshClientFrame(Handle);
        ApplyWindowAppearance();
        WindowChrome.DisableResizeTransitions(Handle);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (HasNativeStart)
            StartWallpaper.PaintStart(e.Graphics,ClientRectangle,e.ClipRectangle,_homeAppearance,_home.PlainLight);
        else
            base.OnPaintBackground(e);
    }

    protected override void WndProc(ref Message m)
    {
        bool frameMessage = m.Msg is WindowChrome.CalculateClientMessage or WindowChrome.NonClientPaintMessage or WindowChrome.NonClientActivateMessage;
        bool customFrame = frameMessage && (_fullscreen || (!WindowChrome.IsZoomed(m.HWnd) && !WindowChrome.IsIconic(m.HWnd)));
        if (!SystemInformation.HighContrast && customFrame) {
            // The windowed surface occupies the entire outer rect. Do not let
            // DefWindowProc paint a second, system-colored rim on activation.
            if (m.Msg == WindowChrome.NonClientPaintMessage) { m.Result=0; return; }
            if (m.Msg == WindowChrome.NonClientActivateMessage) {
                var original=m.LParam;
                m.LParam=new IntPtr(-1); // Update activation without repainting the frame.
                base.WndProc(ref m);
                m.LParam=original;
                return;
            }
        }
        if (m.Msg==WindowChrome.CalculateClientMessage && (_fullscreen || (!SystemInformation.HighContrast && customFrame))) {
            // Draw the entire window in windowed mode too. Leaving the seven-pixel
            // nonclient frame behind the curved mask exposed a wide, unrelated rim.
            m.Result=IntPtr.Zero;
            return;
        }
        if (_fullscreen) {
            if (m.Msg == WindowChrome.GetMinMaxInfoMessage) {
                base.WndProc(ref m);
                WindowChrome.SetMonitorMaximizeBounds(m.LParam,_fullscreenMonitorSize);
                m.Result=IntPtr.Zero;
                return;
            }
        }
        if (HandleToolbarContextMenu(ref m) || HandleEdgeDragMessage(ref m) || HandleMaximizedToolbarDrag(ref m)) return;
        if(m.Msg==WindowChrome.CaptionDoubleClickMessage && m.WParam==new IntPtr(2)) {
            if (_fullscreen) SetFullscreen(false);
            else if (WindowState==FormWindowState.Maximized) WindowState=FormWindowState.Normal;
            else MaximizeCaption();
            m.Result=0;
            return;
        }
        base.WndProc(ref m);
        // Explorer can maximize in its native move loop; remove the old rounded region before painting.
        if (m.Msg==WindowChrome.SizeMessage && m.WParam==WindowChrome.SizeMaximized)
            ClearCaptionCornerMask();
        if (m.Msg == WindowChrome.EnterSizeMoveMessage) {
            _inNativeSizeMove = true;
            _startCommittedSize = ClientSize;
            _captionMoved=_captionCancelled=false;
            _captionStartBounds=WindowChrome.OuterBounds(Handle);
        }
        if (m.Msg == WindowChrome.MovingMessage && _inNativeSizeMove && !_fullscreen &&
            (Control.MouseButtons & MouseButtons.Left)!=0) _captionMoved=true;
        if(m.Msg==WindowChrome.CancelModeMessage && _inNativeSizeMove)_captionCancelled=true;
        if (m.Msg == WindowChrome.ExitSizeMoveMessage) {
            _inNativeSizeMove = false;
            var released=Cursor.Position;
            var screen=Screen.FromPoint(released);
            CompleteNativeSizeMove(released,screen.Bounds,screen.WorkingArea);
            SynchronizeActiveViewport(repaint: false);
            QueueViewportRepaint();
        }
        if (m.Msg==WindowChrome.HitTestMessage && _toolbar is not null) {
            var screen=WindowChrome.ScreenPoint(m.LParam);
            if(!_fullscreen && WindowState==FormWindowState.Normal && !SystemInformation.HighContrast) {
                int edge=WindowChrome.ResizeHit(PointToClient(screen),ClientSize,ResizeBand,ResizeCorner);
                if(edge!=0){m.Result=new IntPtr(edge);return;}
            }
            if ((!_fullscreen || _fullscreenChromeVisible) &&
                (m.Result==new IntPtr(1) || WindowState==FormWindowState.Maximized) && IsToolbarCaption(screen))
                m.Result=new IntPtr(2);
        }
    }

    private void CompleteNativeSizeMove(Point released,Rectangle screen,Rectangle work)
    {
        bool drag=_captionMoved&&!_captionCancelled&&WindowChrome.OuterBounds(Handle)!=_captionStartBounds;
        _captionMoved=_captionCancelled=false;
        // Resolve fallback placement before painting; the OS may already have snapped.
        if (drag) SnapCaptionDrop(released,screen,work);
        if (HasNativeStart && !_fullscreen && WindowState==FormWindowState.Normal) PresentStartResize();
    }

    private void ClearCaptionCornerMask()
    {
        if (_cornerMask.Radius==0 || !IsHandleCreated || IsDisposed) return;
        var prior=_cornerMask;
        _cornerMask=default; // SetWindowRgn can synchronously send position messages.
        if (!WindowChrome.ApplyCornerMask(Handle,Size.Empty,0,false)) _cornerMask=prior;
    }

    private void MaximizeCaption()
    {
        ClearCaptionCornerMask();
        WindowState=FormWindowState.Maximized;
        if (WindowState!=FormWindowState.Maximized) UpdateWindowCorners();
    }

    private void SnapCaptionDrop(Point point,Rectangle screen,Rectangle work)
    {
        if(IsDisposed || _fullscreen || !IsHandleCreated || WindowState!=FormWindowState.Normal ||
            WindowChrome.IsZoomed(Handle) || WindowChrome.IsIconic(Handle)) return;
        if(WindowChrome.SnapTarget(point,screen,work,LogicalToDeviceUnits(10)) is not { } target) return;
        if(target.Maximize){
            _edgeSnappedBounds=null;
            MaximizeCaption();
        } else if(target.Bounds.Width>=MinimumSize.Width && target.Bounds.Height>=MinimumSize.Height) {
            // Explorer normally snaps a caption drag itself. Set the same work-area
            // bounds when it declines the borderless window's drag.
            _edgeSnappedBounds=target.Bounds;
            if(Bounds!=target.Bounds)Bounds=target.Bounds;
            UpdateWindowCorners();
        }
    }
    private bool CheckCaptionSnap()
    {
        if(SystemInformation.HighContrast) return true;
        var screen=Screen.FromHandle(Handle);
        var work=screen.WorkingArea;
        var before=Bounds;
        var originalSnapped=_edgeSnappedBounds;
        int y=work.Top+work.Height/2;
        try{
            if(WindowChrome.SnapTarget(new Point(work.Left+work.Width/2,y),screen.Bounds,work,10) is not null)return false;
            // Exercise both the native caption route and the actual window placement.
            int row=LogicalToDeviceUnits(12);
            var caption=Enumerable.Range(0,_toolbar.Width).Select(x=>new Point(x,row))
                .FirstOrDefault(q=>q.X>=LogicalToDeviceUnits(32) && _toolbar.IsWindowCaption(q));
            if(caption==Point.Empty || WindowChrome.TestHit(Handle,_toolbar.PointToScreen(caption))!=2)return false;
            if(work.Width/2>=MinimumSize.Width){
                SnapCaptionDrop(new Point(screen.Bounds.Left+1,y),screen.Bounds,work);
                if(Bounds!=new Rectangle(work.Left,work.Top,work.Width/2,work.Height))return false;
                SnapCaptionDrop(new Point(screen.Bounds.Right-2,y),screen.Bounds,work);
                if(Bounds!=new Rectangle(work.Left+work.Width/2,work.Top,work.Width-work.Width/2,work.Height))return false;
            }
            // Start with a freely resized window so restoring never inherits
            // the half-screen placement from the earlier side-snap checks.
            _edgeSnappedBounds=null;
            Bounds=before;
            var drop=new Point(work.Left+work.Width/2,screen.Bounds.Top+1);
            UpdateWindowCorners();
            bool verifyMask=(_preferences?.RoundedCorners ?? true);
            if (verifyMask && !WindowChrome.CheckCornerMask(Handle,RectangleToScreen(ClientRectangle),true)) return false;
            _captionStartBounds=new Rectangle(before.X-24,before.Y+18,before.Width,before.Height);
            _captionMoved=_captionCancelled=true;
            CompleteNativeSizeMove(drop,screen.Bounds,work);
            if (WindowState!=FormWindowState.Normal || _captionMoved || _captionCancelled) return false;
            _captionMoved=true;
            CompleteNativeSizeMove(drop,screen.Bounds,work);
            return WindowState==FormWindowState.Maximized && RectangleToScreen(ClientRectangle)==work &&
                (!verifyMask || WindowChrome.CheckCornerMask(Handle,RectangleToScreen(ClientRectangle),false)) &&
                CheckToolbarDragRestore(before,work);
        } finally {
            _edgeSnappedBounds=originalSnapped;
            WindowState=FormWindowState.Normal;
            Bounds=before;
            WindowChrome.RefreshClientFrame(Handle);
            UpdateWindowCorners();
        }
    }

    private void MinimizeWindow()
    {
        if (IsDisposed || !IsHandleCreated || WindowChrome.IsIconic(Handle)) return;
        BeginInvoke((Action)(() => {
            if (IsDisposed || !IsHandleCreated || WindowChrome.IsIconic(Handle)) return;
            // Unwind monitor-fullscreen before letting Windows store taskbar
            // placement. Restoring from the taskbar returns to the last windowed state.
            if (_fullscreen) SetFullscreen(false);
            WindowChrome.Minimize(Handle);
        }));
    }

    private void ToggleFullscreen()
    {
        if(DedicatedPlayerOpen){RequestEndMediaPresentation();return;}
        if (ExitActiveWebsiteFullscreen()) return;
        if (!IsHandleCreated || IsDisposed || _fullscreenToggleQueued) return;
        _fullscreenToggleQueued = true;
        BeginInvoke((Action)(() => {
            try {
                if (!IsDisposed && IsHandleCreated) SetFullscreen(!_fullscreen);
            } finally { _fullscreenToggleQueued = false; }
        }));
    }

    private void SetFullscreen(bool enabled,bool restoreMaximized=true)
    {
        if (_fullscreen == enabled || WindowState == FormWindowState.Minimized) return;
        ClearResizeFrame();
        _batchingViewport = true;
        SuspendLayout();
        try {
            if (enabled) {
                _fullscreenMonitorSize = Screen.FromHandle(Handle).Bounds.Size;
                _wasMaximized = WindowState == FormWindowState.Maximized;
                if (_wasMaximized) WindowState = FormWindowState.Normal;
                _sidebarBeforeFullscreen = _sidebarRequested;
                _sidebarMotion.Stop();
                _toolbar.SetMovingTrafficHost(null);
                EndSidebarPaint();
                _overviewBeforeFullscreen = _showOverview;
                if (_showOverview) SetOverview(false);
                _fullscreen = true;
                UpdateWindowCorners();
                ApplyFullscreenChrome(showToolbar: false);
                WindowState = FormWindowState.Maximized;
                if (_smoke is null) _fullscreenHover.Start();
            } else {
                _fullscreenHover.Stop();
                ResetPlayerCursor();
                _fullscreen = false;
                _fullscreenEdge.Visible = false;
                WindowState = FormWindowState.Normal;
                _toolbar.Visible = true;
                _tabs.Visible = (!_fullscreen || _fullscreenChromeVisible) && !_showOverview && !_overviewClosing && ShowTabStrip;
                SetSidebar(_sidebarBeforeFullscreen, animate:false);
                if (_overviewBeforeFullscreen) SetOverview(true);
                if (restoreMaximized && _wasMaximized) MaximizeCaption();
            }
            WindowChrome.RefreshClientFrame(Handle);
            ApplyWindowAppearance();
            _toolbar.SetFullscreenState(_fullscreen);
        } finally {
            try { ResumeLayout(true); }
            finally { _batchingViewport = false; }
            SynchronizeActiveViewport(repaint: false);
            QueueViewportRepaint();
        }
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_layingOutClient || _toolbar is null || _toolbar.Parent != this || _fullscreenEdge.Parent != this) return;
        _layingOutClient = true;
        try {
            // Explicit rows keep the tabs under the toolbar regardless of HWND z-order.
            int width = ClientSize.Width, height = ClientSize.Height;
            _toolbar.SetBounds(0, 0, width, _toolbar.Height);
            int panelWidth = Math.Min(_sidebar.SidebarWidth, Math.Max(0,width/2));
            int left = _fullscreen || !_sidebar.Visible ? 0 : (int)Math.Round(panelWidth * _sidebarReveal);
            _toolbar.SetSidebarInset(left,panelWidth,_fullscreen || !_sidebar.Visible?0:_sidebarReveal);
            bool movingStartChrome=HasNativeStart && _sidebarMotion.Enabled && !_inNativeSizeMove;
            if (movingStartChrome) PositionStartChromeDuringSidebar(left,_toolbar.Bottom);
            _tabs.SetBounds(left, _toolbar.Bottom, Math.Max(0,width-left), _tabs.Height);
            _fullscreenEdge.SetBounds(0, 0, width, LogicalToDeviceUnits(6));
            int top = _fullscreen ? 0 : (_tabs.Visible ? _tabs.Bottom : _toolbar.Bottom);
            _sidebar.SetBounds(left-panelWidth,0,panelWidth,height);
            // Reference motion translates the entire glass panel at constant size.
            _sidebar.SetMotionSqueeze(0);
            _sidebar.PlaceHeader(_toolbar.Height);
            int inputRail=LayoutInputRail(width,top,left,height);
            var viewport = new Rectangle(left, top, Math.Max(0, width - left - inputRail), Math.Max(0, height - top));
            if (_area.Size != viewport.Size && _inNativeSizeMove && !_fullscreen &&
                !_showOverview && DisplayedTab is { } tab && tab.Host.Visible) {
                // Capture the old backing store before WM_SIZE makes WebKit discard it.
                if (_resizeTab != tab || !_resizeFrame.HasImage || !_resizeFrame.Visible) {
                    ClearResizeFrame();
                    _resizeTab = tab;
                    var frame=tab.CaptureResizeFrame();
                    RememberPreviewFromResize(tab,frame);
                    _resizeFrame.SetImage(frame);
                }
                if (_resizeFrame.HasImage) {
                    _resizeFrame.Bounds = new Rectangle(Point.Empty, viewport.Size);
                    _resizeFrame.BringToFront();
                    _resizeFrame.Visible = true;
                }
            }
            _home.SetSidebarFavoritesMotion(width-inputRail,width-panelWidth-inputRail,_sidebarReveal,movingStartChrome);
            _home.SetWallpaperFrame(new Rectangle(-left,-top,width,height));
            _area.Bounds = viewport;
            if(_suggestions.Visible) _suggestions.Reposition(SearchAnchor,ClientRectangle);
            _sidebar.SetWallpaperFrame(new Rectangle(-_sidebar.Left,0,width,height));
            _toolbar.RefreshMovingTraffic();
            if (_home.Visible && !_showOverview) {
                if (!movingStartChrome || _startingSidebarLayout) UpdateChrome(true,false,"");
            }
            SyncEdgeInput();
        } finally { _layingOutClient = false; }
        if (_inNativeSizeMove && !_fullscreen && HasNativeStart &&
            WindowState==FormWindowState.Normal && ClientSize!=_startCommittedSize)
            PresentStartResize();
    }

    private void ApplyFullscreenChrome(bool showToolbar)
    {
        _fullscreenChromeVisible = showToolbar;
        _toolbar.Visible = showToolbar;
        _tabs.Visible = showToolbar && !_showOverview && !_overviewClosing && ShowTabStrip;
        _sidebar.Visible = false;
        _toolbar.DockInSidebar(null);
        _fullscreenEdge.Visible = !showToolbar && _websiteFullscreen is null&&!DedicatedPlayerOpen;
        if (showToolbar) {
            _tabs.BringToFront();
            _toolbar.BringToFront();
        } else {
            if (_fullscreenEdge.Visible) _fullscreenEdge.BringToFront();
            if (ContainsFocus) {
                if (DisplayedTab is { RendererStopped:true } && _rendererReloadButton is { CanFocus:true } reload)
                    reload.Focus();
                else FocusPage();
            }
        }
    }

    private void RevealFromFullscreenEdge()
    {
        if (_fullscreen && !_fullscreenChromeVisible && _websiteFullscreen is null&&!DedicatedPlayerOpen) ApplyFullscreenChrome(showToolbar: true);
    }

    private void PollFullscreenChrome()
    {
        if (!_fullscreen || IsDisposed || !IsHandleCreated || !WindowChrome.IsForeground(Handle)) return;
        if (_websiteFullscreen is not null) { PollPlayerCursor(); return; }
        UpdateFullscreenPointer(MousePosition);
    }

    private void UpdateFullscreenPointer(Point screenPointer)
    {
        if(_websiteFullscreen is not null||DedicatedPlayerOpen)return;
        // Use the monitor edge rather than the client edge; Windows can report a different
        // non-client origin during a native fullscreen transition.
        Rectangle monitor = Screen.FromHandle(Handle).Bounds;
        if (!monitor.Contains(screenPointer)) return;
        int y = screenPointer.Y - monitor.Top;
        if (!_fullscreenChromeVisible && y < LogicalToDeviceUnits(12))
            RevealFromFullscreenEdge();
        else if (_fullscreenChromeVisible && _restoreDrag is null && !_address.Focused &&
                 y > _toolbar.Height + (_tabs.Visible ? _tabs.Height : 0) + LogicalToDeviceUnits(24))
            ApplyFullscreenChrome(showToolbar: false);
    }

    protected override void SetClientSizeCore(int x,int y)
    {
        if(IsHandleCreated && !SystemInformation.HighContrast && !_fullscreen &&
            !WindowChrome.IsZoomed(Handle) && !WindowChrome.IsIconic(Handle)) {
            // WinForms otherwise adds the standard 7px thick-frame margins
            // when a caller sets ClientSize, even though NCCALCSIZE removes them.
            SetBounds(Left,Top,x,y,BoundsSpecified.Size);
            return;
        }
        base.SetClientSizeCore(x,y);
    }

    protected override CreateParams CreateParams
    {
        get {
            var p = base.CreateParams;
            // Keep Windows resize, system menu, and taskbar behavior without a second caption.
            p.Style |= 0x00040000 | 0x00080000 | 0x00020000 | 0x00010000;
            return p;
        }
    }

    private void ReloadOrStop()
    {
        CloseReaderView();
        ClosePageFind();
        if (ActiveVideo is { } video) { video.ReloadOrStop(); return; }
        if (_active is null || _active.ShowsSharedStart) return;
        if (TryRecoverTabNavigation(_active)) return;
        if (_toolbar.IsLoading) _active.StopPageLoad();
        else if (UseSharedStart && AddressDisplay(Kit.ReadUrl(_active.Page), false).Length == 0) {
            _active.ShowStart();
            UpdatePagePresentation();
        }
        else { ForgetWebsiteChromeSnapshot(_active); _active.ReloadPage(); }
        UpdateActiveChrome();
    }

    private void CopyPageLink()
    {
        var url = DisplayedAddress(_active);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || address.Scheme is not ("http" or "https")) {
            System.Media.SystemSounds.Beep.Play();
            return;
        }
        try { Clipboard.SetText(url); }
        catch (ExternalException) { System.Media.SystemSounds.Beep.Play(); }
    }

    private static Button Command(string text, string label, Action click)
    {
        var button = new Button { Text = text, AccessibleName = label, FlatStyle = FlatStyle.Flat, Dock = DockStyle.Fill, BackColor = Surface, ForeColor = Ink, Margin = new(2), Cursor = Cursors.Hand };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = Selected;
        ClipRound(button, 10);
        button.Click += (_, _) => click();
        return button;
    }
    internal static void ClipRound(Control control, int radius)
    {
        void Update()
        {
            int w = control.Width, h = control.Height;
            if (w < 2 || h < 2) return;
            int d = Math.Min(radius, Math.Min(w, h));
            using var path = new System.Drawing.Drawing2D.GraphicsPath();
            path.AddArc(0, 0, d, d, 180, 90);
            path.AddArc(w-d, 0, d, d, 270, 90);
            path.AddArc(w-d, h-d, d, d, 0, 90);
            path.AddArc(0, h-d, d, d, 90, 90);
            path.CloseFigure();
            var old = control.Region;
            control.Region = new Region(path);
            old?.Dispose();
        }
        control.SizeChanged += (_, _) => Update();
        Update();
    }
    private void ToggleSidebar()
    {
        if (_fullscreen) SetFullscreen(false);
        SetSidebar(!_sidebarRequested, animate:_smoke is null && _preferences.AnimateSidebar &&
            GlassMotion.Enabled);
    }

    private void SetSidebar(bool open,bool animate)
    {
        ClearHistorySwipe();++_gestureHistoryRevision;
        double target=open ? 1 : 0;
        double distance=target-_sidebarReveal;
        bool moving=animate && Math.Abs(distance)>.005;
        _sidebarRequested=open;
        _sidebarFrom=_sidebarReveal;
        // Preserve actual signed momentum when the target changes mid-flight.
        _sidebarInitialVelocity=_sidebarMotion.Enabled ? _sidebarVelocity : 0;
        if(moving) {
            _toolbar.SetMovingTrafficHost(this);
            BeginSidebarPaint();
            // Keep native content at its full-width backing size while the
            // host clips it. WebKit need only reflow once when the motion
            // settles, rather than on every sidebar pixel.
            _sidebarViewportTab=!_fullscreen && !_inNativeSizeMove && !_showOverview &&
                !ReaderViewIsOpen && DisplayedTab is { RendererStopped:false } page ? page : null;
            _sidebarViewportTab?.PrepareSidebarViewport(new Size(ClientSize.Width,_area.ClientSize.Height));
        }
        SuspendLayout();
        try {
            if (open) {
                bool firstDock=!_sidebar.Visible;
                _sidebar.Visible=true;
                _toolbar.DockInSidebar(_sidebar);
                if(firstDock) RefreshSidebar();
                _sidebar.BringToFront();
            }
        } finally { ResumeLayout(false); }
        if (!moving) { FinishSidebar(); return; }
        _sidebarFirstTick=_sidebarBegan=GlassMotion.Now;
        _sidebarDeliveredMs=0;
        // Opt-in DirectComposition slide runs on the DWM compositor thread
        // (144/120/60 Hz) with zero per-frame WinForms child-HWND WM_PAINTs.
        bool useDComp=DirectCompositionSidebar.Enabled && !_fullscreen &&
            (!_sidebarMotionCheck || Environment.GetEnvironmentVariable("SCARFARI_QA_DCOMP_CHECK")=="1") &&
            _dcompSidebar.EnsureInitialized(Handle);
        if(useDComp){
            double d=(_sidebarRequested?1:0)-_sidebarFrom;
            double dur=GlassMotion.SidebarDuration(_sidebarRequested,d);
            int pw=Math.Min(_sidebar.SidebarWidth,Math.Max(0,ClientSize.Width/2));
            bool uploaded=_dcompSidebar.IsActive;
            if(!uploaded){
                // Ensure sidebar has final dimensions, header placement, and window-aligned
                // wallpaper BEFORE capturing the single GPU texture snapshot.
                _sidebar.SetBounds(0,0,pw,ClientSize.Height);
                _sidebar.PlaceHeader(_toolbar.Height);
                _sidebar.SetWallpaperFrame(new Rectangle(0,0,ClientSize.Width,ClientSize.Height));
                using var snap=_sidebar.CaptureMotionSnapshot();
                uploaded=snap is not null && _dcompSidebar.UploadSnapshot(snap);
            }
            if(uploaded && _dcompSidebar.AnimateSlideX(_sidebarFrom,_sidebarRequested?1:0,_sidebarInitialVelocity,dur,pw)){
                _sidebar.SetSuppressChildInvalidate(true);
                _sidebar.Visible=false;
                if(!_sidebarRequested) _toolbar.DockInSidebar(null);
            } else {
                _dcompSidebar.Hide();
                useDComp=false;
            }
        }
        _sidebarMotion.Start();
        if(!useDComp){
            _startingSidebarLayout=true;
            try { PerformLayout(); }
            finally { _startingSidebarLayout=false; }
            PresentSidebarPaint();
        }
    }

    private void AdvanceSidebar()
    {
        double distance=(_sidebarRequested ? 1 : 0)-_sidebarFrom;
        bool easeClosing=!_sidebarRequested && !(_sidebarMotionCheck && _oldSidebarCloseForTiming);
        double duration=!_sidebarRequested && !easeClosing?Math.Max(100,205*Math.Abs(distance)):GlassMotion.SidebarDuration(_sidebarRequested,distance);
        long now=GlassMotion.Now;
        double gap=System.Diagnostics.Stopwatch.GetElapsedTime(_sidebarBegan,now).TotalMilliseconds;
        if(SidebarTimingOnly)(_sidebarRequested ? _sidebarOpenGaps : _sidebarCloseGaps).Add((long)Math.Round(gap));
        // True elapsed wall-time integration so 60/120/144 Hz always hit exact
        // configured duration even when frames are missed or YouTube is busy.
        double elapsed=System.Diagnostics.Stopwatch.GetElapsedTime(_sidebarFirstTick,now).TotalMilliseconds;
        _sidebarDeliveredMs=Math.Min(elapsed,duration);
        _sidebarBegan=now;
        double t=Math.Clamp(_sidebarDeliveredMs/duration,0,1);
        if (t>=1) { FinishSidebar(); return; }
        (_sidebarReveal,_sidebarVelocity)=GlassMotion.SidebarSpring(_sidebarFrom,
            _sidebarRequested?1:0,_sidebarInitialVelocity,_sidebarDeliveredMs,duration);
        // When DirectComposition owns the sidebar slide, DWM moves the visual
        // off the UI thread at native refresh rate — no child-HWND relayout.
        if(_dcompSidebar.IsActive){
            if(_sidebarMotionCheck && _sidebarReveal>0 && _sidebarReveal<1){
                if(_sidebarRequested) _sidebarOpenSteps++; else _sidebarCloseSteps++;
                if(_sidebarTestPhase==2 && !_sidebarRequested && _sidebarReveal<.75){
                    _sidebarTestPhase=3;
                    double before=_sidebarReveal;
                    SetSidebar(true,animate:true);
                    if(_sidebarReveal!=before) FinishSmoke("FAIL: transition jumped on reversal",1);
                }
            }
            return;
        }
        PerformLayout();
        PresentSidebarPaint();
        if(_sidebarMotionCheck && _sidebarViewportTab is { } held &&
           _sidebarReveal is >.04 and <.96 && Environment.GetEnvironmentVariable("SCARFARI_QA_SIDEBAR_WEBSITE")=="1") {
            _sidebarWebsiteFrames++;
            if(!Kit.GetClientRect(held.Window,out var native) || native.Right!=ClientSize.Width ||
               held.Host.Width!=ClientSize.Width-_area.Left || _area.Left!=_sidebar.Right)
                _sidebarWebsiteFailures++;
        }
        if(_sidebarMotionCheck && _sidebarReveal>0 && _sidebarReveal<1 && _area.Left==_sidebar.Right) {
            if(!_toolbar.CheckMovingSidebarChrome(this)) _sidebarChromeJumps++;
            if(HasNativeStart && !SystemInformation.HighContrast && !_home.Editing) {
                if(_home.SidebarOwnsFavoritePaintForFixture)_sidebarFavoriteFrames++;
                else _sidebarFavoriteFailures++;
            }
            if(_sidebar.SqueezedForFixture) {
                if(_sidebarRequested)_sidebarSqueezeOpen++;
                else _sidebarSqueezeClose++;
            }
            if(_sidebarRequested) _sidebarOpenSteps++; else _sidebarCloseSteps++;
            if(_sidebarTestPhase==2 && !_sidebarRequested && _sidebarReveal<.75) {
                _sidebarTestPhase=3;
                double before=_sidebarReveal;
                SetSidebar(true,animate:true);
                if(_sidebarReveal!=before) FinishSmoke("FAIL: transition jumped on reversal",1);
            }
        }
    }

    private void FinishSidebar()
    {
        bool animated=_sidebarMotion.Enabled;
        bool wasDComp=_dcompSidebar.IsActive;
        _sidebarMotion.Stop();
        _sidebar.SetSuppressChildInvalidate(false);
        _sidebarViewportTab=null;
        _sidebarVelocity=0;
        _sidebarReveal=_sidebarRequested ? 1 : 0;
        if (_sidebarRequested) {
            _sidebar.Visible=true;
            _toolbar.DockInSidebar(_sidebar);
            _sidebar.BringToFront();
        } else {
            _sidebar.Visible=false;
            _toolbar.DockInSidebar(null);
        }
        PerformLayout();
        PresentSidebarPaint();
        if(wasDComp) _dcompSidebar.Hide();
        _toolbar.SetMovingTrafficHost(null);
        if(animated && HasNativeStart && _home.IsHandleCreated) WindowChrome.PaintStartFrame(_home.Handle);
        EndSidebarPaint();
        SynchronizeActiveViewport(repaint:false);
        QueueViewportRepaint();
    }
    private void RefreshSidebar()
    {
        _sidebar.SetTabs(_items.Select(tab => {
            var raw=DisplayedAddress(tab);
            return new Sidechick.Entry(tab,raw.Length == 0 && tab.ShowsSharedStart ? StartTitle(tab) : tab.Label.Text,
                HasPrivateTab(tab) || AddressDisplay(raw,false).Length == 0 ? "" : raw,tab==_active);
        }));
    }
    private void ToggleOverview() { if (_fullscreen) SetFullscreen(false); SetOverview(!_showOverview); }
    private bool _closingOverviewBatch,_startingSidebarLayout;
    private void SetOverview(bool show,bool focusSearch=true,Tab? overviewDestination=null,float? interactivePinchPhase=null)
    {
        ClearHistorySwipe();++_gestureHistoryRevision;
        if (interactivePinchPhase is null && _gesturePinchRaw is not null)
        {
            if (show && _showOverview) return; // Ignore tab refreshes during contact tracking.
            ForgetPrecisionOverviewGesture();
        }
        if (!show && !_showOverview) return;
        if(show){CloseReaderView();ClosePageFind();}
        _suggestions.Dismiss();
        bool opening=show && !_showOverview;
        bool reversing=opening && _overviewClosing && _overview.Visible;
        if (opening && !reversing) _overviewPalette=_toolbar.Palette;
        if(opening || !show)++_overviewTransitionRevision;
        long transition=_overviewTransitionRevision;
        if (!show) {
            _showOverview=false;
            _overviewClosing=(_smoke is null || OverviewMotionFixtureEnabled) && !_batchingViewport && !_fullscreen &&
                _overview.Visible && (_overview.MotionOverrideForFixture ?? GlassMotion.Enabled);
            // The overview stays at one viewport size throughout dismissal.
            // Reveal the tab strip only at the final live-page handoff.
            if(!_overviewClosing)_tabs.Visible=(!_fullscreen || _fullscreenChromeVisible) && ShowTabStrip;
            PerformLayout();
            UpdatePagePresentation();
            void Done() {
                if(_showOverview || transition!=_overviewTransitionRevision) return;
                bool restoreStart=_overviewClosing && _home.Visible && _home.IsHandleCreated;
                _overviewClosing=false;
                _tabs.Visible=(!_fullscreen || _fullscreenChromeVisible) && ShowTabStrip;
                PerformLayout();
                UpdatePagePresentation();
                _overview.Visible=false;
                if (restoreStart) WindowChrome.PaintStartFrame(_home.Handle);
                _overview.ClearEntries();
                QueueViewportRepaint();
            }
            if (_overviewClosing) _overview.DismissAnimated(Done,overviewDestination ?? _active); else Done();
            return;
        }

        // Never print a native website HWND in the click handler: a busy or
        // black WebKit surface can block the toolbar before All Tabs is shown.
        // Reuse checked page snapshots; use title/domain tiles for uncached pages.
        Bitmap? homePreview=null;
        if (opening && !reversing &&
            _home.Visible && _home.Width>20 && _home.Height>20 && (long)_home.Width*_home.Height<=4_500_000) {
            homePreview=new Bitmap(_home.Width,_home.Height);
            _home.DrawToBitmap(homePreview,_home.ClientRectangle);
        }
        using var sharpWebsite=!reversing && _active is {} current ? CopySharpOverviewWebsite(current) : null;
        _overviewClosing=false;
        _showOverview=true;
        ClearResizeFrame();
        if (_smoke is null) _toolbar.RefreshRefraction(IntPtr.Zero, null, suspended: true);
        Bitmap? sharedStart=null;
        if (!reversing) _overview.SetEntries(_items.Select(tab => {
            var preview = tab.ShowsSharedStart && !_videoViews.ContainsKey(tab)
                ? tab==_active && homePreview is not null ? (Bitmap)homePreview.Clone()
                    : homePreview is not null ? (sharedStart ??= Thumbnail(homePreview))
                    : _overviewHomePreview is {} startImage ? (sharedStart ??= (Bitmap)startImage.Clone()) : null
                : tab==_active && sharpWebsite is not null ? (Bitmap)sharpWebsite.Clone()
                    : CopyCachedOverviewWebsite(tab);
            return new SafariOverviewEntry(tab,tab.Label.Text,DisplayedAddress(tab),preview,tab==_active,
                () => {SelectTab(tab);FocusPage();},()=>CloseFromOverview(tab));
        }).ToArray(),AddUserTab,_homeAppearance,animate:false,palette:_overviewPalette,resetSearch:opening);
        homePreview?.Dispose();
        // Put the transition surface in front before showing any grid children.
        if (opening)
        {
            if (interactivePinchPhase is float phase) _overview.TrackPinch(phase,_active);
            else _overview.PresentMotion(animate:_smoke is null || OverviewMotionFixtureEnabled,reversing);
        }
        _overview.BringToFront();
        // Stop the old native webpage before the overview child hierarchy
        // becomes visible. No scene from an underlying HWND may bleed through.
        if(opening && !reversing){
            if(_active is { } priorTab && !priorTab.ShowsSharedStart)priorTab.SetPresented(false);
            if(_home.Visible)_home.Visible=false;
            if(ActiveVideo is {} priorVideo)priorVideo.Host.Visible=false;
        }
        _overview.Visible=true;
        _tabs.Visible=false;
        PerformLayout();
        if(opening)_overview.PaintHandoffFrame();
        UpdatePagePresentation();
        _overview.BringToFront();
        if(opening && focusSearch && _smoke is null) _overview.FocusSearch();
    }
    private void CloseOverviewBatch(IReadOnlyList<object> keys)
    {
        if (!_showOverview || _closingOverviewBatch || _closing) return;
        _closingOverviewBatch=true;
        try { foreach (var tab in keys.OfType<Tab>()) CloseFromOverview(tab); }
        finally { _closingOverviewBatch=false; }
        if(!_closing && !IsDisposed) {
            SetOverview(true);
            _overview.FocusSearch();
        }
    }
    private void CloseFromOverview(Tab tab)
    {
        int index=_items.IndexOf(tab);
        if(_showOverview && _active==tab && _items.Count>1 && index>=0) {
            ForgetSharpOverview(tab);
            _active=_items[index==0 ? 1 : index-1];
            if (_active.RestoreAddress is { } restore) _active.BeginVisitFromStart(restore);
            _tabs.SelectItem(_active.Strip);
            RefreshAddress();
        }
        CloseTab(tab);
    }
    private static Bitmap Thumbnail(Bitmap source) {
        double scale=Math.Min(1d,540d/Math.Max(source.Width,source.Height));
        var size=new Size(Math.Max(1,(int)Math.Round(source.Width*scale)),Math.Max(1,(int)Math.Round(source.Height*scale)));
        // All viewport captures are opaque. Avoid retaining a fourth channel per tab.
        var image=new Bitmap(size.Width,size.Height,System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        try {
            using var graphics=Graphics.FromImage(image);
            graphics.DrawImage(source,new Rectangle(Point.Empty,size),0,0,source.Width,source.Height,GraphicsUnit.Pixel);
            return image;
        } catch { image.Dispose(); throw; }
    }
    private void OpenSettings()
    {
        if(_settingsWindow is { IsDisposed:false } current) { current.Activate(); return; }
        var window=new PreferencesWindow(_preferences,ApplyPreferences,
            () => _settingsCheck ? "https://example.test/" : DisplayedAddress(_active),OpenAppearanceControls);
        window.WebsiteRulesAddress=()=>_settingsCheck?"https://example.test/":HasPrivateTab(_active)?"":DisplayedAddress(_active);
        window.ClearPrivacyWebsiteData=ClearPrivacyWebsiteDataAsync;
        window.PrivacyTrackingApplied=PrivacyTrackingApplied;
        window.OpenBrowserProfile=OpenBrowserProfile;
        window.ReadAdGuardStatus=AdGuardStatus;
        window.OpenAboutLink=address=>{
            if(address!=PreferencesWindow.CreatorGitHub || IsDisposed || Disposing)return;
            var source=_active;
            AddTab(false,address,privateTab:HasPrivateTab(source),privateSessionSource:source);
            window.Close();
        };
        PositionFixtureDialog(window);
        _settingsWindow=window;
        window.FormClosed+=(_,_)=>{ if(_settingsWindow==window)_settingsWindow=null; };
        window.Show(this);
    }
    private void OpenAppearanceControls()=>ShowAppearanceControls();
    private void ShowAppearanceControls(bool autoReview=false)
    {
        if(IsDisposed || Disposing) return;
        if(_appearanceControls is { IsDisposed:false } existing){existing.Activate();return;}
        var controls=new AppearanceControls(_preferences.Look,look=>{
            _previewLook=look;
            ApplyAppearancePreview();
        },look=>{
            var original=_preferences.Look;
            _preferences.StoreLook(look);
            try{SavePreferences();}
            catch{_preferences.StoreLook(original);throw;}
            _previewLook=null;
            ApplyAppearancePreview();
        });
        PositionFixtureDialog(controls);
        _appearanceControls=controls;
        controls.FormClosed+=(_,_)=>{
            if(_appearanceControls==controls)_appearanceControls=null;
            if(autoReview){
                _preferences.SeenAppearanceRevision=BrowserPreferences.AppearanceRevision;
                try{SavePreferences();}catch(Exception e) when(e is IOException or UnauthorizedAccessException){}
            }
            if(!Disposing && !IsDisposed)_settingsWindow?.RefreshAppearanceControls();
        };
        controls.Show(_settingsWindow is { Visible:true } window ? window : this);
    }
    private void SyncAppearanceEffects()
    {
        LiquidMaterial.OutlineStrength=CurrentLook.Outline;
        LiquidMaterial.ChromaticStrength=CurrentLook.Chromatic;
        PageRefraction.EdgeStrength=CurrentLook.Refraction;
    }
    private string? _lastAppliedWindowTheme;
    private bool AnimateWindowTheme => _smoke is null && !_inNativeSizeMove && !_showOverview && !_overviewClosing &&
        !_sidebarMotion.Enabled && _lastAppliedWindowTheme is {} previous && previous!=CurrentLook.Theme;
    private void ApplyAppearancePreview()=>ThemeCrossfade.Change(AnimateWindowTheme,ApplyAppearancePreviewCore,_toolbar,_tabs,_sidebar);

    private void ApplyAppearancePreviewCore()
    {
        if (_closing || IsDisposed || Disposing || Program.ShuttingDown) return;
        SyncAppearanceEffects();
        ApplyWindowAppearance();
        UpdateActiveChrome();
        _toolbar.Invalidate(true);
        _sidebar.RepaintMaterial();
        _tabs.Invalidate(true);
        _overview.Invalidate(true);
        if(_suggestions.Visible) _suggestions.Invalidate();
    }
    private void ApplyWindowAppearance()
    {
        if(!IsHandleCreated) return;
        _toolbar.SetWindowControls(_preferences.WindowControls);
        _lastAppliedWindowTheme=CurrentLook.Theme;
        bool light = ThemeCrossfade.SettingsLight(CurrentLook.Theme);
        WindowChrome.SetDarkBorder(Handle,!light);
        foreach (var tab in _items) {
            if (!tab.SetPreferredAppearance(!light)) continue;
            ForgetWebsiteChromeSnapshot(tab);
            if (tab != _active) continue;
            // An existing image or CSS color may describe the page before the theme change.
            _chromeAddress="";
            _previewCaptureAfter=Environment.TickCount64+400;
        }
        UpdateWindowCorners();
        ApplyRendererRecoveryAppearance();
    }
    private (Size Outer,int Radius) _cornerMask;
    private bool _cornerUpdateQueued;
    // Commit the completed Start Page layout in one paint pass. Updating the
    // region separately invalidates the old child backings during native resize.
    private void PresentStartResize()
    {
        if (!IsHandleCreated || IsDisposed || _committingStartResize) return;
        _committingStartResize = true;
        _startCommittedSize = ClientSize;
        try {
            UpdateWindowCorners(redraw:false);
            WindowChrome.PaintStartFrame(Handle);
            if (_wallpaperResizeCheck) _startResizeFrames++;
        } finally { _committingStartResize = false; }
    }

    private void QueueWindowCorners()
    {
        if(!IsHandleCreated || IsDisposed || _cornerUpdateQueued) return;
        _cornerUpdateQueued=true;
        BeginInvoke(() => {
            _cornerUpdateQueued=false;
            if(!_batchingViewport) UpdateWindowCorners();
        });
    }
    protected override void OnHandleDestroyed(EventArgs e)
    {
        _edgeInput?.Dispose();
        _edgeInput=null;
        base.OnHandleDestroyed(e);
    }

    private void UpdateWindowCorners(bool redraw=true)
    {
        if(!IsHandleCreated || IsDisposed || WindowState==FormWindowState.Minimized) return;
        bool rounded=(_preferences?.RoundedCorners ?? true) && !_fullscreen &&
            WindowState==FormWindowState.Normal && !SystemInformation.HighContrast;
        var outer=WindowChrome.OuterBounds(Handle);
        if(outer.Width<2 || outer.Height<2)return;
        if(_edgeSnappedBounds==outer)rounded=false;
        int radius=rounded ? LogicalToDeviceUnits(20) : 0;
        var next=radius==0 ? (Size.Empty,0) : (outer.Size,radius);
        if(_cornerMask==next) {
            if(radius==0) WindowChrome.SetCorners(Handle,false);
            return;
        }
        var prior=_cornerMask;
        _cornerMask=next; // SetWindowRgn can synchronously send a window-position message.
        WindowChrome.SetCorners(Handle,false);
        if(!WindowChrome.ApplyCornerMask(Handle,outer.Size,radius,redraw && Visible)) _cornerMask=prior;
    }
    private bool CheckFlushFrame()
    {
        if(SystemInformation.HighContrast)return true;
        var rect=RectangleToScreen(ClientRectangle);
        if(rect!=WindowChrome.OuterBounds(Handle)) return false;
        int margin=LogicalToDeviceUnits(3), d=LogicalToDeviceUnits(10);
        int x=rect.Left+margin,y=rect.Top+margin,r=rect.Right-margin-1,b=rect.Bottom-margin-1;
        int mx=rect.Left+rect.Width/2,my=rect.Top+rect.Height/2;
        return WindowChrome.TestHit(Handle,new Point(x,my))==10 &&
            WindowChrome.TestHit(Handle,new Point(r,my))==11 &&
            WindowChrome.TestHit(Handle,new Point(mx,y))==12 &&
            WindowChrome.TestHit(Handle,new Point(mx,b))==15 &&
            WindowChrome.TestHit(Handle,new Point(rect.Left+d,y))==13 &&
            WindowChrome.TestHit(Handle,new Point(rect.Right-d-1,y))==14 &&
            WindowChrome.TestHit(Handle,new Point(rect.Left+d,b))==16 &&
            WindowChrome.TestHit(Handle,new Point(rect.Right-d-1,b))==17;
    }

    private void ApplyPreferences()=>ThemeCrossfade.Change(AnimateWindowTheme,ApplyPreferencesCore,_toolbar,_tabs,_sidebar);
    private void ApplyPreferencesCore()
    {
        if (_closing || IsDisposed || Disposing || Program.ShuttingDown) return;
        SyncAppearanceEffects();
        ApplyWindowAppearance();
        _tabs.Visible=(!_fullscreen || _fullscreenChromeVisible)&&!_showOverview&&ShowTabStrip;
        ApplySecuritySettings();
        ApplyPrivacyTracking();
        ApplyProfileFavoriteSource();
        if(!_address.Focused) RefreshAddress();
        UpdateActiveChrome();
        PerformLayout();
        SavePreferences();
    }
    private void SavePreferences()
    {
        if(_smoke is null) _preferences.Save();
        else if(_settingsCheck) _preferences.Save(_smoke+".prefs.json");
    }
    private void AddUserTab() => AddTab(true,_preferences.TabAddress);

    private void AddTab(bool focus,string? initialAddress=null,bool privateTab=false,bool deferRestore=false,bool background=false,Tab? privateSessionSource=null)
    {
        if (_items.Count >= 20) return;
        var content = new Panel { Dock = DockStyle.Fill, BackColor = PageMatte, Visible = false };
        _area.Controls.Add(content);
        Tab? pendingTab = null;
        (nint Context,nint Store) session;
        if (privateTab && privateSessionSource is not null && _privateTabs.TryGetValue(privateSessionSource,out var inherited)) {
            session=inherited; LoginWindowClient.Retain(session.Context); LoginWindowClient.Retain(session.Store);
        } else session=privateTab?CreatePrivateTabSession():(_context,_store);
        var tab = pendingTab = new Tab(content, session.Context, session.Store, () => _batchingViewport || WindowState == FormWindowState.Minimized ||
            (_sidebarMotion.Enabled && ReferenceEquals(pendingTab,_sidebarViewportTab)), _searchCheck, freshStart: UseSharedStart, acceleratedForCheck: _youtubeCheck?.Accelerated == true || (_navigationCheck is not null && Environment.GetEnvironmentVariable("SCARFARI_QA_NATIVE_COMPOSITING") == "1"), miniBrowserMediaForCheck: _youtubeCheck?.MiniBrowserMedia == true, routeVideo: url => {
            if (pendingTab is not { } target || !UsesEdgeVideoFixture(url,privateTab)) return false;
            BeginInvoke((Action)(() => { if (_items.Contains(target) && !IsDisposed) RouteVideo(target,url); }));
            return true;
        }, nativeSearchAgent: _navigationCheck is not null && Environment.GetEnvironmentVariable("SCARFARI_QA_NATIVE_SEARCH_AGENT") == "1",
            preferredDark: !ThemeCrossfade.SettingsLight(CurrentLook.Theme), youtubeAdFilter: _adGuardRequested);
        tab.SetSecuritySettings(_preferences.JavaScriptEnabled,(uri,afterRequest,finish)=>QueueHttpWarning(tab,uri,afterRequest,finish));
        tab.SetWebsiteFullscreenReceiver(enabled => WebsiteFullscreenChanged(tab, enabled));
        _items.Add(tab);
        if(privateTab)_privateTabs.Add(tab,session);
        if (deferRestore) _tabs.Visible = (!_fullscreen || _fullscreenChromeVisible) && !_showOverview && !_overviewClosing && ShowTabStrip;
        var strip = _tabs.CreateTab(StartTitle(tab), () => SelectTab(tab), () => CloseTab(tab));
        tab.Label = strip.Label;
        tab.Strip = strip;
        AssignTabContextMenu(tab);
        _tabs.Controls.Add(strip);
        if (deferRestore) {
            tab.RestoreAddress=initialAddress;
            if (initialAddress is not null) tab.Label.Text=AddressDisplay(initialAddress,false);
            return;
        }
        if (initialAddress is not null && !UsesEdgeVideoFixture(initialAddress,privateTab)) tab.BeginVisitFromStart(initialAddress);
        if(background && _active is not null) {
            _tabs.Visible=(!_fullscreen || _fullscreenChromeVisible) && !_showOverview && !_overviewClosing && ShowTabStrip;
            if(initialAddress is not null && UsesEdgeVideoFixture(initialAddress,privateTab)) tab.RestoreAddress=initialAddress;
            _tabs.EnsureSelectionVisible();
            if(_sidebar.Visible)RefreshSidebar();
            return;
        }
        SelectTab(tab);
        if (initialAddress is not null && UsesEdgeVideoFixture(initialAddress,privateTab)) NavigateTab(tab,initialAddress);
        if (!tab.IsFreshStart && initialAddress is null) LoadHome(tab);
        if (focus) _toolbar.FocusAddress(selectAll: true);
    }
    private void CacheActivePreviewWhenIdle()
    {
        if(_smoke is not null || _showOverview || _overviewClosing || WindowState==FormWindowState.Minimized) return;
        if(_home.Visible) {
            if(_overviewHomePreview is not null || _home.Width<30 || _home.Height<30 || (long)_home.Width*_home.Height>4_500_000) return;
            using var frame=new Bitmap(_home.Width,_home.Height);
            _home.DrawToBitmap(frame,_home.ClientRectangle);
            _overviewHomePreview=Thumbnail(frame);
        }
        else PollWebsitePreviewAfterIdle();
    }

    private void RememberPreviewFromResize(Tab tab,Bitmap? frame)
    {
        if (_smoke is not null || frame is null || GetPreviewIdentity(tab) is not { } identity || HasCurrentPreview(identity)) return;
        if(Kit.ReadUrl(identity.Page)==identity.Url && HasPaintedViewport(frame)) SaveWebsitePreview(identity,frame);
    }
    private void SelectTab(Tab tab)
    {
        // Ordinary tab switches and overview handoffs share the same chrome fade.
        bool animate=_active!=null && _active!=tab && !_fullscreen && !_closing &&
            !_sidebarMotion.Enabled && !_inNativeSizeMove && _smoke is null &&
            WindowState!=FormWindowState.Minimized && !SystemInformation.HighContrast;
        var previous=_toolbar.Palette;
        bool startGlass=_toolbar.SafariStartGlass,wasHome=_home.Visible;
        bool IsMaterialChange()=>previous!=_toolbar.Palette ||
            startGlass!=_toolbar.SafariStartGlass || wasHome!=_home.Visible;
        ThemeCrossfade.ChangeTabToolbar(animate,()=>SelectTabCore(tab),IsMaterialChange,_toolbar,_tabs);
    }

    private void SelectTabCore(Tab tab)
    {
        // Showing the second tab resizes the outgoing WebKit backing store.
        // Take its last painted frame while the old viewport is still intact.
        KeepOutgoingHoverPreview(tab);
        if(_active!=tab){ForgetSharpOverview();ClearHistorySwipe();ClearHistoryImages();++_gestureHistoryRevision;}
        _tabs.Visible = (!_fullscreen || _fullscreenChromeVisible) && !_showOverview && !_overviewClosing && ShowTabStrip;
        if (tab.RestoreAddress is { } url) tab.BeginVisitFromStart(url);
        if (_websiteFullscreen is { } owner && owner!=tab) owner.RequestWebsiteFullscreenExit();
        if (_showOverview) SetOverview(false,overviewDestination:tab);
        if (_active != tab) {
            CloseReaderView();
            ClosePageFind();
            ClearResizeFrame();
            if (_websiteChromeFrost is not null) ClearWebsiteChromeFrost();
            _home.CloseEditor();
        }
        if (_active != tab && _smoke is null) _toolbar.RefreshRefraction(IntPtr.Zero, null, suspended: true);
        if(_active!=tab)CancelSmartWork(resetWarm:true);
        _active = tab;
        ApplyProfileFavoriteSource();
        _previewCaptureAfter = Environment.TickCount64 + 1200;
        _address.PlaceholderText=HasPrivateTab(tab)?"Private search or address":"Search or enter website name";
        _tabs.SelectItem(tab.Strip);
        UpdatePagePresentation();
        QueueViewportRepaint();
        if (_sidebar.Visible) RefreshSidebar();
        RefreshAddress();
        if(_smoke is null && !_showOverview && !_overviewClosing && (ContainsFocus||WindowChrome.IsForeground(Handle)))FocusPage();
    }
    private void UpdatePagePresentation()
    {
        var visible = _showOverview ? null : DisplayedTab;
        bool home = !_showOverview && ActiveVideo is null && _active?.ShowsSharedStart == true;
        // Present the incoming surface before hiding the old one so the dark
        // host panel is never the only visible control during a tab change.
        if (home) {
            if (!_overviewClosing) _home.BringToFront();
            _home.Visible = true;
            RefreshStartPageRecent();
            _home.Update();
        } else {
            _home.CloseEditor();
        }
        if (visible is not null) {
            visible.SetPresented(!ReaderViewIsOpen && !visible.RendererStopped);
            if(!ReaderViewIsOpen && !_overviewClosing)visible.Host.BringToFront();
        }
        if (!_showOverview && ActiveVideo is { } activeVideo) {
            activeVideo.Host.Visible = true;
            if(!_overviewClosing)activeVideo.Host.BringToFront();
        }
        if (!home) _home.Visible = false;
        foreach (var item in _items) if (item != visible) item.SetPresented(false);
        foreach (var (tab,video) in _videoViews) video.Host.Visible = !_showOverview && tab == _active;
        if (home) _active!.Label.Text = StartTitle(_active!);
        if(_overviewClosing) _overview.BringToFront();
        if(ReaderViewIsOpen)_readerPanel!.BringToFront();
        UpdateMediaPlaceholder();
        SynchronizeRendererRecovery(visible);
        UpdateActiveChrome();
        RefreshPrecisionGestureBridge();
    }

    private void NavigateTab(Tab tab, string url)
    {
        EndMediaForTab(tab);
        if(_active==tab){CloseReaderView();ClosePageFind();}
        ForgetWebsiteChromeSnapshot(tab);
        if (RouteVideo(tab,url)) return;
        bool wasVideo = _videoViews.ContainsKey(tab);
        if (wasVideo) ReleaseVideo(tab);
        if (_active == tab) _previewCaptureAfter = Environment.TickCount64 + 1200;
        if (tab.ShowsSharedStart) {
            tab.BeginVisitFromStart(url);
            tab.Label.Text = AddressDisplay(url,false);
            UpdatePagePresentation();
            QueueViewportRepaint();
        } else {
            bool recovering=tab.RendererStopped;
            int before=tab.ViewGeneration;
            if (_navigationCheck is not null && Environment.GetEnvironmentVariable("SCARFARI_QA_FRESH_CROSS_SITE")=="1")
                tab.TryFreshCrossSiteView(url);
            tab.Load(url);
            if (recovering || wasVideo || tab.ViewGeneration!=before) UpdatePagePresentation();
        }
        if (_active == tab) {
            var currentAddress=DisplayedAddress(tab);
            RefreshAddress(knownAddress:currentAddress);
            var shareable=Uri.TryCreate(currentAddress,UriKind.Absolute,out var address) && address.Scheme is "https" or "http";
            UpdateNavigationIndicator(tab,ActiveVideo,shareable);
        }
    }

    // Normal browsing always uses WebKit. Keep the legacy adapter reachable
    // only in explicit comparison fixtures, never because a site redirected.
    private bool UsesEdgeVideoFixture(string address,bool privateTab) =>
        !privateTab && _smoke is not null && _edgeVideoCheck is not null && VideoSurface.Routes(address);

    private bool RouteVideo(Tab tab,string address)
    {
        if (!UsesEdgeVideoFixture(address,HasPrivateTab(tab))) return false;
        if (_videoViews.TryGetValue(tab,out var current)) current.Navigate(address);
        else {
            var video = new VideoSurface(address) { QueueBrowserShortcut=QueueVideoShortcut };
            _videoViews.Add(tab,video);
            video.Host.Visible = false;
            _area.Controls.Add(video.Host);
            UpdatePagePresentation();
            _ = video.StartAsync(_videoEnvironment ??= VideoSurface.CreateEnvironment(),
                url => BeginInvoke((Action)(() => {
                    if (!_items.Contains(tab) || IsDisposed || _items.Count >= 20) return;
                    AddTab(false);
                    if (_active is { } next) NavigateTab(next,url);
                })), fullscreen => {
                    if (_active == tab && _fullscreen != fullscreen) SetFullscreen(fullscreen);
                });
        }
        ClearResizeFrame();
        tab.Strip.Video = true;
        tab.Label.Text = "YouTube";
        UpdatePagePresentation();
        if (_active == tab) RefreshAddress();
        return true;
    }

    private void CloseTab(Tab tab)
    {
        EndMediaForTab(tab);
        if(_active==tab){CloseReaderView();ClosePageFind();}
        int index = _items.IndexOf(tab);
        if (index < 0) return;
        bool current = tab == _active;
        RememberClosedTab(tab);
        _items.RemoveAt(index);
        _tabs.Visible = (!_fullscreen || _fullscreenChromeVisible) && !_showOverview && !_overviewClosing && ShowTabStrip;
        ReleaseVideo(tab);
        if(_tabPreviews.Remove(tab,out var preview)) preview.Image.Dispose();
        ForgetSharpOverview(tab);
        if(current){ClearHistorySwipe();ClearHistoryImages();++_gestureHistoryRevision;}
        tab.Dispose();
        ReleasePrivateTabSession(tab);
        tab.Strip.Dispose();
        if (!current) { _tabs.EnsureSelectionVisible(); if (_sidebar.Visible) RefreshSidebar(); if (_showOverview && !_closingOverviewBatch) SetOverview(true); return; }
        _active = null;
        if (_items.Count == 0) AddTab(true);
        else SelectTab(_items[Math.Min(index, _items.Count - 1)]);
    }
    private void MoveHistory(bool forward)
    {
        ClearHistorySwipe();++_gestureHistoryRevision;
        CloseReaderView();
        ClosePageFind();
        if (_active is not { } tab) return;
        if (ActiveVideo is { } video) {
            if (forward) { if (video.CanGoForward) video.GoForward(); }
            else if (video.CanGoBack) video.GoBack();
            else {
                ReleaseVideo(tab);
                UpdatePagePresentation();
                RefreshAddress();
                FocusPage();
            }
            return;
        }
        if (tab.Page == IntPtr.Zero) return;
        bool wasStart = tab.ShowsSharedStart;
        if (forward ? tab.CanGoForward : tab.CanGoBack) ForgetWebsiteChromeSnapshot(tab);
        tab.MoveHistory(forward);
        if (wasStart != tab.ShowsSharedStart) {
            ClearResizeFrame();
            UpdatePagePresentation();
            QueueViewportRepaint();
            RefreshAddress();
            FocusPage();
        }
    }
    private void FocusPage()
    {
        if (_home.Visible) _home.SelectNextControl(null,true,true,true,true);
        else if (ActiveVideo is { } video) video.FocusPage();
        else if (DisplayedTab is { Window: var window } && window != IntPtr.Zero) Kit.SetFocus(window);
    }
    private void RefreshAddress(bool editing = false,string? knownAddress = null)
    {
        string url = knownAddress ?? DisplayedAddress(_active);
        var display = AddressDisplay(url, editing || _preferences.FullAddress);
        if (_address.Text != display) {
            _refreshingAddress=true;
            try { _address.Text=display; }
            finally { _refreshingAddress=false; }
        }
    }
    private Rectangle SearchAnchor {
        get {
            var rect=_toolbar.AddressBounds;
            rect.Offset(_toolbar.Location);
            return rect;
        }
    }
    private GlassBackdrop? CreateGlassBackdrop()
    {
        if(!PopupMaterial.AllowsTransparency) return null;
        if(!_home.Visible) return null; // Website scene authorization is asynchronous and never reads pixels here.
        if(_home.Width<20 || _home.Height<20 ||
            (long)_home.Width*_home.Height>4_500_000 || _home.Editing) return null;
        return _home.PopupTexture(new Rectangle(_area.Left+_home.Left,_area.Top+_home.Top,_home.Width,_home.Height));
    }
    private void RefreshSuggestions()
    {
        if(_refreshingAddress || !_address.Focused || !_toolbar.Visible || _showOverview || _addressMenu?.Visible==true) return;
        bool priv=HasPrivateTab(_active);
        var open=_items.Where(t=>t!=_active && HasPrivateTab(t)==priv).Select(t=>(t,t.Label.Text,DisplayedAddress(t)));
        string input=_address.Text,engine=_preferences.SearchEngineFor(priv);
        var rows=SafariSearchPopup.Match(input,engine,
            _home.ProfileFavoriteItems.Select(f=>(f.Label,f.Url)),open,
            priv?null:_sidebar.Bookmarks.Concat(_shortcutHistory.AsEnumerable().Reverse()),
            priv?null:_sidebar.ReadingList,_preferences.IncludeLocalWebsiteSuggestions);
        SafariSearchPopup.Item? site=null;
        if(_preferences.QuickWebsiteSearch && SmartSearchFeatures.TrySite(input,_preferences.SearchWebsiteMask,out site))
            rows=[site!,..rows];
        QueueSmartWork(input,engine,rows,priv,site!=null);
        ShowSuggestions(rows);
    }
    private void ShowQuickAccess()
    {
        if(!_preferences.ShowSearchQuickAccess)return;
        var rows=SafariSearchPopup.QuickAccess(HasPrivateTab(_active)?[]:
            _sidebar.Bookmarks.Concat(_shortcutHistory.AsEnumerable().Reverse()),_home.ProfileFavoriteItems.Select(f=>(f.Label,f.Url)));
        ShowSuggestions(rows,preview:true);
    }
    private void ShowSuggestions(SafariSearchPopup.Item[] rows,bool preview=false)
    {
        bool opening=rows.Length>0 && !_suggestions.Visible;
        if(opening) _suggestions.SetBackdrop(CreateGlassBackdrop());
        _suggestions.ShowItems(rows,SearchAnchor,ClientRectangle,
            _home.Visible ? _homeAppearance : null,_toolbar.Palette,_preferences.AnimateSidebar,preview);
        if(opening && !_home.Visible) _suggestions.RequestWebsiteBackdrop(this);
    }
    private void PickSuggestion(SafariSearchPopup.Item item)
    {
        _suggestions.Dismiss();
        if(item.OpenTab is {} existing && _items.Contains(existing) && HasPrivateTab(existing)==HasPrivateTab(_active)
            && DisplayedAddress(existing)==item.Target) SelectTab(existing);
        else if(_active is { } tab) NavigateTab(tab,item.Target);
        FocusPage();
    }
    private static string AddressDisplay(string raw, bool editing)
    {
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var url) || url.Scheme is not ("http" or "https")) return "";
        // Preserve the full address on edit without obscuring the real domain in the idle field.
        return editing ? url.AbsoluteUri : url.Authority;
    }
    private static void LoadHome(Tab tab) => tab.LoadStartPage(Home);
    internal static string ResolveInput(string input,string searchEngine="Google")
    {
        input = input.Trim();
        if (input.Length == 0) return "";
        bool http = input.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || input.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
        if (http && Uri.TryCreate(input, UriKind.Absolute, out var absolute) && absolute.Host.Length != 0) return absolute.AbsoluteUri;
        if (!http && !input.Any(char.IsWhiteSpace) && !input.Contains("://") &&
            Uri.TryCreate("https://" + input, UriKind.Absolute, out var guessed) && guessed.UserInfo.Length == 0 &&
            (guessed.Host.Contains('.') || guessed.IsLoopback || guessed.HostNameType == UriHostNameType.IPv6))
            return guessed.AbsoluteUri;
        return BrowserPreferences.Query(searchEngine,input);
    }
    private void Navigate()
    {
        _suggestions.Dismiss();
        if (_active is null) return;
        string input=_address.Text;
        string url=_preferences.QuickWebsiteSearch && SmartSearchFeatures.TrySite(input,_preferences.SearchWebsiteMask,out var site)
            ? site!.Target : ResolveInput(input,_preferences.SearchEngineFor(HasPrivateTab(_active)));
        if (url.Length != 0) NavigateTab(_active, url);
        else if (ActiveVideo is not null) RefreshAddress();
        else if (!_active.ShowsSharedStart) {
            _active.ShowStart();
            UpdatePagePresentation();
        }
        FocusPage();
    }
    public bool PreFilterMessage(ref Message m)
    {
        if (_websiteFullscreen is not null && (m.Msg is 0x100 or 0x104 or 0x201 or 0x204 or 0x207 or 0x20A ||
            m.Msg==0x200 && MousePosition!=_playerPoint))
            ResetPlayerCursor();
        if(m.Msg is 0x100 or 0x201)ObserveDiagnosticInput(ref m);
        if (!IsHandleCreated || (m.HWnd!=Handle && !IsChild(Handle,m.HWnd)))return false;
        if (m.Msg is 0x100 or 0x104 && HandleBrowserKey((Keys)m.WParam.ToInt32()|ModifierKeys))return true;
        // WinForms' dialog/control preprocessing is not the WebKit message
        // loop. Let native page keystrokes bypass it after browser shortcuts.
        return DispatchNativePageKeyboard(ref m);
    }
    private bool HandleBrowserKey(Keys key)
    {
        if(_mediaSession is {VideoOnly:false}&&key is Keys.Escape or Keys.F11){RequestEndMediaPresentation();return true;}
        if(_showOverview && _overview.HandleOverviewKey(key)) return true;
        if(_preferences.NumberShortcuts && (key & Keys.Modifiers)==Keys.Control) {
            int digit=(int)(key & Keys.KeyCode)-(int)Keys.D1;
            if(digit>=0 && digit<=8 && _items.Count>0) {
                int index=digit;
                if(index<_items.Count){SelectTab(_items[index]);return true;}
            }
        }
        if(key==Keys.Escape && (FinishEdgeDrag(revert:true) || CancelToolbarRestoreDrag())) return true;
        if(key==Keys.Escape && _suggestions.Visible) { _suggestions.Dismiss(_preferences.AnimateSidebar); FocusPage(); RefreshAddress(); return true; }
        if(key==(Keys.Control|Keys.Enter) && _address.Focused && _suggestions.Selection is {} suggestion) {
            _suggestions.Dismiss();
            AddTab(false,suggestion.Target,privateTab:HasPrivateTab(_active));
            return true;
        }
        if(!_showOverview && HandlePageKey(key))return true;
        if(key==Keys.Escape && PageFindOpen){ClosePageFind(focusPage:true);return true;}
        if(key==Keys.Escape && CloseReaderView())return true;
        if(key==(Keys.Control|Keys.F)){if(ReaderViewIsOpen)CloseReaderView();OpenPageFind();return true;}
        if(HandleMeridianShortcut(key)) return true;
        switch (key) {
            case Keys.Control | Keys.Shift | Keys.Oemcomma: OpenAppearanceControls(); return true;
            case Keys.Control | Keys.Oemcomma: OpenSettings(); return true;
            case Keys.Control | Keys.Shift | Keys.B: ToggleSidebar(); return true;
            case Keys.Control | Keys.Shift | Keys.O: ToggleOverview(); return true;
            case Keys.Control | Keys.Shift | Keys.F12: ToggleInputDiagnostics(); return true;
            case Keys.F11: ToggleFullscreen(); return true;
            case Keys.Control | Keys.M: MinimizeWindow(); return true;
            case Keys.Escape when _fullscreen: ToggleFullscreen(); return true;
            case Keys.Escape when _showOverview: SetOverview(false); FocusPage(); return true;
            case Keys.F6 when _fullscreen:
            case Keys.Control | Keys.L: if (_fullscreen) RevealFromFullscreenEdge(); if (_showOverview) SetOverview(false); _toolbar.FocusAddress(selectAll: true); return true;
            case Keys.Control | Keys.T: if (_fullscreen) SetFullscreen(false); AddUserTab(); return true;
            case Keys.Control | Keys.W: if (_active is not null) CloseTab(_active); return true;
            case Keys.Control | Keys.R: ReloadOrStop(); return true;
            case Keys.Alt | Keys.Left: MoveHistory(false); return true;
            case Keys.Alt | Keys.Right: MoveHistory(true); return true;
            default: return false;
        }
    }
    [DllImport("user32.dll")] private static extern bool IsChild(IntPtr parent, IntPtr child);
    private void ClearResizeFrame()
    {
        _resizeFrame.Visible = false;
        _resizeFrame.SetImage(null);
        _resizeTab = null;
    }
    private void QueueViewportRepaint()
    {
        _viewportSettle.Stop();
        _viewportSettle.Start();
    }

    private void SynchronizeActiveViewport(bool repaint)
    {
        if (IsDisposed || Disposing || WindowState == FormWindowState.Minimized || _showOverview || DisplayedTab is not { } tab || !tab.Host.Visible) return;
        if(_sidebarMotion.Enabled && tab==_sidebarViewportTab && !_inNativeSizeMove)return;
        tab.SyncViewport(repaint);
    }

    private const string ViewportFixture = """
        <!doctype html><meta name=viewport content="width=device-width, initial-scale=1">
        <title>Viewport fixture</title><style>
        html { color-scheme: light dark; margin:0; background:linear-gradient(125deg,#243659,#374b61); color:white; }
        body { margin:0; min-height:100vh; display:grid; place-items:center; }
        </style><p>Scarfari local fullscreen fixture</p><script>
        function update() {
          document.title = ['viewport', innerWidth, innerHeight, devicePixelRatio,
              matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light'].join('|');
        }
        addEventListener('resize',update); matchMedia('(prefers-color-scheme: dark)').addEventListener('change',update); update();
        </script>
        """;

    private bool WindowedChromeSpansClient()
    {
        int top = _tabs.Visible ? _tabs.Bottom : _toolbar.Bottom;
        return _toolbar.Top == 0 && _toolbar.Width == ClientSize.Width &&
               _tabs.Top == _toolbar.Bottom && _tabs.Width == ClientSize.Width &&
               _area.Top == top && _area.Right == ClientSize.Width && _area.Bottom == ClientSize.Height;
    }

    private static bool NativePageSpansHost(Tab tab) =>
        Kit.GetClientRect(tab.Window, out var bounds) &&
        bounds.Right == tab.Host.ClientSize.Width && bounds.Bottom == tab.Host.ClientSize.Height;

    private static bool FixtureHasPainted(Tab tab, bool checkRight = false)
    {
        // Smoke fixture only: check WebKit's painted pixels without capturing the desktop.
        using var bitmap = new Bitmap(checkRight ? tab.Host.Width : 32, 32);
        using (var canvas = Graphics.FromImage(bitmap)) {
            var dc = canvas.GetHdc();
            try { WindowChrome.PaintPageClient(tab.Window, dc); }
            finally { canvas.ReleaseHdc(dc); }
        }
        var pixel = bitmap.GetPixel(checkRight ? bitmap.Width - 12 : 20, 20);
        return pixel.B > pixel.R + 12 && pixel.B > 55;
    }

    private static bool ViewportMatches(Tab tab, out string info)
    {
        info = Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page));
        var values = info.Split('|');
        if (values.Length != 5 || values[0] != "viewport" ||
            !int.TryParse(values[1], out int width) || !int.TryParse(values[2], out int height) ||
            !double.TryParse(values[3], System.Globalization.CultureInfo.InvariantCulture, out double scale) ||
            !Kit.GetClientRect(tab.Window,out var rect)) return false;
        Size host=tab.Host.ClientSize;
        info += $"; host={host.Width}x{host.Height}; child={rect.Right}x{rect.Bottom}";
        return Math.Abs(width*scale-host.Width)<=3 && Math.Abs(height*scale-host.Height)<=3 &&
            rect.Right==host.Width && rect.Bottom==host.Height &&
            (SystemInformation.HighContrast || values[4]=="dark");
    }

    private void Tick()
    {
        if(OpenEmptyForTabTransfer && _smoke!=null)return; // auxiliary integration fixture windows
        if (_closing || IsDisposed || Disposing || Program.ShuttingDown) return;
        if(RunLoginWindowFixture())return; if(_blankCheck is not null && Environment.GetEnvironmentVariable("SCARFARI_QA_PAGE_LOAD")=="1" && _active is {} pageLoadTab){CheckPublicPageLoads(pageLoadTab);return;}
        if(_smoke is null || Environment.GetEnvironmentVariable("SCARFARI_QA_MEDIA_PRESENTATION")=="1")UpdateMediaPresentation();
        RefreshAdGuardBanner();
        if(!NativePageScrollIsHot())MaybeReclaimPages();
        if(_inputDebugCheck) { CheckInputDiagnostics(); return; }
        UpdateInputDebugStatus();
        if(_previewSessionCheck) { CheckPreviewSiteSession(); return; }
        if(_overviewStyleCheck) { if(Environment.GetEnvironmentVariable("SCARFARI_QA_KEYBOARD")=="1" && _active is {} keyboardTab)CheckNativePageKeyboard(keyboardTab);else CheckOverviewStyle();return; }
        if(_tahoeChromeCheck) { CheckTahoeChrome(); return; }
        if(ShouldShowRendererRecovery(DisplayedTab) != (_rendererRecoveryPanel?.Visible == true))
            UpdatePagePresentation();
        if(_rendererRecoveryCheck) { CheckRendererRecovery(); return; }
        if(_darkGlassCheck) { CheckDarkGlass(); return; }
        if(_wallpaperResizeCheck) { CheckStartWallpaperResize(); return; }
        if(_searchPopupCheck) {
            var sites=StartPage.Favorites.Select(f=>(f.Label,f.Url));
            var items=SafariSearchPopup.Match("you","DuckDuckGo",sites);
            _suggestions.ShowItems(SafariSearchPopup.QuickAccess([]),SearchAnchor,ClientRectangle,_homeAppearance,_toolbar.Palette,false,preview:true);
            bool quick=_suggestions.Selection==null;
            _suggestions.MoveSelection(1);
            quick&=_suggestions.Selection?.Title=="Apple";
            _suggestions.Dismiss();
            _suggestions.ShowItems(items,SearchAnchor,ClientRectangle,_homeAppearance,_toolbar.Palette,false);
            using(var shot=new Bitmap(_suggestions.Width,_suggestions.Height)){
                _suggestions.DrawToBitmap(shot,_suggestions.ClientRectangle);
                shot.Save(Path.ChangeExtension(_smoke!,".popup.png"));
            }
            int previousCount=_suggestions.Count;
            var previousSelection=_suggestions.Selection;
            _suggestions.AppendSearchSuggestions([new("you are here","","https://duckduckgo.com/?q=you%20are%20here",true,"DuckDuckGo Suggestions")]);
            bool appended=_suggestions.Count==previousCount+1 && _suggestions.Selection==previousSelection &&
                SafariSearchPopup.Match("you","DuckDuckGo",sites,suggestedWebsites:false).Any(r=>r.Target=="https://www.youtube.com/") && !SafariSearchPopup.Match("github","DuckDuckGo",sites,suggestedWebsites:false).Any(r=>r.Target=="https://github.com/");
            var typed=_suggestions.Selection;
            _suggestions.MoveSelection(1);
            var next=_suggestions.Selection;
            bool geometry=_suggestions.Visible && _suggestions.Top>SearchAnchor.Bottom &&
                ClientRectangle.Contains(_suggestions.Bounds);
            _suggestions.Dismiss();
            bool ok=SafariToolbar.CheckNavigationEdge() && LiquidMaterial.CheckMaterial() && GlassMotion.Check() && _suggestions.CheckTransition(SearchAnchor,ClientRectangle) && quick && geometry && appended && typed?.Target=="https://www.youtube.com/" &&
                next?.Target=="https://duckduckgo.com/?q=you" &&
                SafariSearchPopup.Match("example","Google",sites,[(_active!,"Test","https://example.org/")],
                    [("Example","https://saved.test/")],[("Example","https://reading.test/")])
                    .Select(i=>i.Section).SequenceEqual(["Google Suggestions","Switch to Tab","Bookmarks and History","Reading List"]) &&
                SafariSearchPopup.Match("https://name@example.org","Google",sites).Length==0 && !_suggestions.Visible &&
                SafariSearchPopup.Match("", "Google",sites).Length==0;
            FinishSmoke(ok?"PASS: clean navigation pill perimeter; dropdown placement, typed search, website row, keyboard selection, resize, reversal and dismissal.":"FAIL: search popup placement or routing",ok?0:1);
            return;
        }
        if (_settingsCheck) {
            int security=VerifySecurityFixture();
            if(security==0)return;
            if(security<0){FinishSmoke("FAIL: Security native loopback navigation or JavaScript policy",1);return;}
            _privacyNativeFixture ??= PrivacySettings.CheckDisposableStoreAsync();
            if(!_privacyNativeFixture.IsCompleted)return;
            if(!_privacyNativeFixture.GetAwaiter().GetResult()){FinishSmoke("FAIL: Privacy native data store controls",1);return;}
            int bundle=VerifyAdGuardBundleFixture();
            if(bundle==0)return;
            if(bundle<0 || AdGuardBundle.RuleCount<200){FinishSmoke("FAIL: AdGuard browser rule check: "+_adguardFixtureFailure,1);return;}
            int profileCookies=CheckProfileCookies();
            if(profileCookies==0)return;
            if(profileCookies<0){FinishSmoke("FAIL: isolated WebKit profiles or independent native page zoom",1);return;}
            int preload=VerifyPreloadFixture();
            if(preload==0)return;
            if(preload<0){FinishSmoke("FAIL: hidden WebKit preload does not load safely",1);return;}
            if(_stage++==0) {
                SetSidebar(true,animate:false);
                if(!_sidebar.SettingsAtBottom) { FinishSmoke("FAIL: Settings button not at Sidekick bottom",1); return; }
                if(!_toolbar.CheckCustomizationForFixture()) { FinishSmoke("FAIL: Downloads and optional toolbar layout",1); return; }
                if(!_sidebar.CheckGroupMenu()) { FinishSmoke("FAIL: tab group menu or retaining tabs when removed",1); return; }
                _sidebar.ClickSettingsForCheck();
                return;
            }
            if(_settingsWindow is not { Visible:true } settings || !settings.CheckNavigationAndValues()) {
                FinishSmoke("FAIL: Settings entry, categories or preferences",1); return;
            }
            settings.ClickAppearanceControlsForCheck();
            if(_appearanceControls is not { Visible:true } tuner) {FinishSmoke("FAIL: Appearance controls did not open",1);return;}
            var original=_preferences.Look;
            tuner.ChoosePresetForCheck(4);
            bool presets=CurrentLook.Chromatic==68 && CurrentLook.Refraction==78 && _preferences.Look==original;
            tuner.ChooseLevelForCheck(3,1);
            presets &= CurrentLook.Chromatic==25 && CurrentLook.Refraction==78;
            tuner.SetSlidersForCheck(12,20,28,47);
            bool live=CurrentLook.Tint==12 && PageRefraction.EdgeStrength==20 && LiquidMaterial.OutlineStrength==28 && LiquidMaterial.ChromaticStrength==47 && PageRefraction.CheckChromatic() &&
                _preferences.Look==original;
            tuner.Close();
            bool reverted=CurrentLook==original && _appearanceControls is null && LiquidMaterial.ChromaticStrength==original.Chromatic;
            ShowAppearanceControls(autoReview:true);
            _appearanceControls!.SetSlidersForCheck(35,65,72,58);
            _appearanceControls.SelectPreviousForCheck();
            var toolbarFixture=new ToolbarChoices(false,false,true,false);
            _preferences.StoreToolbarChoices(toolbarFixture);
            _appearanceControls.ApplyForCheck();
            var saved=BrowserPreferences.Load(_smoke+".prefs.json");
            bool ok=ThemeCrossfade.CheckSettingsPaneMotion() && ScarfariDialog.Check(_smoke!) && WebsiteSettings.Check() && ScarfariProfiles.Check() && CheckProfileFavorites() && SmartSearchFeatures.Check() && AppearanceLook.Default.Tint==69 && new BrowserPreferences().GlassTint==69 && saved.ToolbarChoices==toolbarFixture && presets && live && reverted && !saved.OfferAppearanceReview && saved.GlassRefraction==65 && saved.GlassOutline==72 && saved.GlassChromatic==58 && saved.StartPageChrome=="Tinted" && saved.SearchEngine=="DuckDuckGo" && saved.UseRegularSearchInPrivate && saved.PrivateSearchEngine=="Bing" && saved.ShowSearchQuickAccess && saved.FullAddress &&
                saved.Homepage=="https://example.test/" &&
                saved.WindowAppearance=="Light" && saved.GlassTint==35 && saved.RoundedCorners &&
                (SystemInformation.HighContrast || _toolbar.Palette.Light) &&
                CheckFlushFrame() && WindowChrome.CheckCornerMask(Handle,RectangleToScreen(ClientRectangle),!SystemInformation.HighContrast) &&
                ResolveInput("hello world",saved.SearchEngine)=="https://duckduckgo.com/?q=hello%20world" &&
                BrowserPreferences.ValidateHomepage("file:///C:/Windows")==null;
            FinishSmoke(ok?"PASS: Sidekick group menu renames or removes groups without closing tabs; footer opens Settings; preset and level options, live sliders, Cancel restore and one-time review persistence; shared traffic-light dialog chrome; Security loopback HTTP warnings and native JavaScript state; Privacy disposable data store; Website Reader and native Page Zoom; verified AdGuard third-party blocking and first-party allowance; isolated profile cookies, preferences, bookmarks and archive; homepage validation; Smart Search toggles and routing, private query isolation, and script-free hidden WebKit preload.":
                $"FAIL: live={live}, reverted={reverted}, chromatic={saved.GlassChromatic}; frame={CheckFlushFrame()}; prefs {saved.SearchEngine}/{saved.FullAddress}/{saved.WindowAppearance}/{saved.GlassTint}/{saved.RoundedCorners}, toolbar light={_toolbar.Palette.Light}; mask={_cornerMask}; outer={WindowChrome.OuterBounds(Handle)} client={RectangleToScreen(ClientRectangle)}; {WindowChrome.CornerDiagnostic}",ok?0:1);
            return;
        }
        if (_sidebarMotionCheck) {
            if (Environment.GetEnvironmentVariable("SCARFARI_QA_SIDEBAR_WEBSITE")=="1"){
                CheckSidebarWebsiteMotion();return;
            }
            if(_sidebarTestPhase==0) {
                if(Environment.GetEnvironmentVariable("SCARFARI_QA_SIDEBAR_NARROW")=="1")
                    ClientSize=new Size(LogicalToDeviceUnits(865),ClientSize.Height);
                if (SidebarTimingOnly) _toolbar.RefreshRefraction(IntPtr.Zero,_home,suspended:false,isStartPage:true);
                if (SidebarRailCheck) { AddTab(false); AddTab(false); }
                _sidebarTestPhase=1;
                SetSidebar(true,animate:true);
            } else if(_sidebarTestPhase==1 && !_sidebarMotion.Enabled && _sidebarReveal==1) {
                if(!_toolbar.CheckDockedSidebar(_sidebar) || _sidebar.Top!=0 || !_sidebar.CheckOpaqueRowPaint() || !CheckFloatingSidebar()) {
                    FinishSmoke("FAIL: full Sidekick controls or glass repaint",1); return;
                }
                _sidebarTestPhase=2;
                SetSidebar(false,animate:true);
            } else if(_sidebarTestPhase==3 && !_sidebarMotion.Enabled && _sidebarReveal==1) {
                _sidebarTestPhase=4;
                SetSidebar(false,animate:true);
            } else if(_sidebarTestPhase==4 && !_sidebarMotion.Enabled && _sidebarReveal==0) {
                bool ok=_toolbar.CheckSidekickTooltip() && _sidebar.AccessibleName=="Sidekick" && _sidebarOpenSteps>=3 && _sidebarCloseSteps>=3 && (SidebarTimingOnly ? _sidebarPaintCount>0 && SidebarMeasuredTicks>0 : _sidebarCleanFrames>=3) && _sidebarNoCopyMoves>=4 && _sidebarSeamFailures==0 && _sidebarChromeJumps==0 && _sidebarFavoriteFrames>=4 && _sidebarFavoriteFailures==0 && !_sidebar.Visible && _area.Left==0;
                SetSidebar(true,animate:false);
                bool reduce=_sidebarReveal==1 && _sidebar.Visible && !_sidebarMotion.Enabled;
                SetSidebar(false,animate:false);
                reduce &= _sidebarReveal==0 && !_sidebar.Visible && !_sidebarMotion.Enabled;
                ok &= _sidebarSqueezeOpen==0 && _sidebarSqueezeClose==0 && !_sidebar.SqueezedForFixture;
                ok &= reduce && (!SidebarRailCheck || (_sidebarRailSamples>=2 && _sidebarRailFailures==0));
                FinishSmoke($"Reduced motion snap={reduce}; OPEN frames={_sidebarOpenSteps}; CLOSE frames={_sidebarCloseSteps}; full-height header and opaque glass pass; reversed without jumping; clean seams={_sidebarCleanFrames}, seam failures={_sidebarSeamFailures}, chrome jumps={_sidebarChromeJumps}, composite Favorites frames={_sidebarFavoriteFrames}, Favorites failures={_sidebarFavoriteFailures}, constant-width slide (pinch frames={_sidebarSqueezeOpen}/{_sidebarSqueezeClose}), detail={_sidebarSeamDetail}, protected moves={_sidebarNoCopyMoves}, tab-rail composites={_sidebarRailSamples}, black backing={_sidebarRailFailures}, restored={ok}{(SidebarTimingOnly ? SidebarTimingReport : "")}",ok?0:1);
            } else if(DateTime.UtcNow>_deadline) FinishSmoke($"FAIL: motion incomplete in phase {_sidebarTestPhase}",1);
            return;
        }
        if (_edgeVideoCheck is { } edge && _active is { } edgeTab) {
            if (ActiveVideo is null) RouteVideo(edgeTab,EdgeVideoCheck.Address);
            UpdateActiveChrome();
            if (edge.Tick(ActiveVideo) is { } result) {
                var tint=ActiveVideo?.HeaderColor;
                bool match=tint.HasValue && _toolbar.Palette.Frame.ToArgb()==tint.Value.ToArgb();
                FinishSmoke(result.Text + $"\nPage header={tint}; top bar={_toolbar.Palette.Frame}; match={match}",match ? result.Exit : 3);
            }
            return;
        }
        if (_publicVideoCheck is { } publicVideo && _active is { } publicTab) {
            if (publicVideo.Tick(publicTab) is { } publicReport) FinishSmoke(publicReport.Text,publicReport.Exit);
            return;
        }
        if (_youtubeCheck is { } youtube && _active is { } youtubeTab) {
            if (youtube.Tick(youtubeTab, _inputRail?.Visible==true ? _inputFps?.Text : null) is { } ytReport) FinishSmoke(ytReport.Text,ytReport.Exit);
            return;
        }
        if (_videoCheck is { } adaptive && _active is { } adaptiveTab) {
            if (adaptive.Tick(adaptiveTab) is { } report) FinishSmoke(report.Text,report.Exit);
            return;
        }
        if (_perfCheck is { } performance && _active is { } perfTab) {
            if (performance.AllowStartPageSleep)
                foreach (var background in _items) if (background != _active) background.SleepUnusedStartPage();
            if (performance.Tick(perfTab, () => LoadHome(perfTab), () => {
                for (int i = 0; i < 6; i++) {
                    AddTab(false);
                    _active!.LoadHtml(PerformanceCheck.TabProbe);
                }
            }, () => {
                while (_items.Count > 1) CloseTab(_items[^1]);
            }, () => { for (int i = 0; i < 6; i++) AddTab(false); },
               () => _items.Count(t => t.View == IntPtr.Zero),
               () => SelectTab(_items[0])) is { } report) FinishSmoke(report.Text, report.Code);
            return;
        }
        if (_navigationCheck is { } navigation && _active is { } testTab) {
            if(Environment.GetEnvironmentVariable("SCARFARI_QA_MEDIA_PRESENTATION")=="1"){CheckMediaPresentationFixture(navigation,testTab);return;}
            if(Environment.GetEnvironmentVariable("SCARFARI_QA_ADDRESS_DROP")=="1"){CheckAddressDropFixture(navigation,testTab);return;}
            if(navigation.ScrollFixture) {
                if(navigation.CheckWheelScroll(this,testTab,NavigateTab) is {} scroll)
                    FinishSmoke(scroll.Text,scroll.Code);
                return;
            }
            if(Environment.GetEnvironmentVariable("SCARFARI_QA_FAVICONS") is "1" or "youtube" or "wikipedia"){
                CheckFaviconFixture(navigation,testTab);return;
            }
            if (Environment.GetEnvironmentVariable("SCARFARI_QA_FIRST_GOOGLE")=="1" && testTab.Page!=IntPtr.Zero && !testTab.RendererStopped) {
                testTab.RefreshDarkAppearance();
                UpdateActiveChrome();
            }
            if(Environment.GetEnvironmentVariable("SCARFARI_QA_APPLE_CHROME")=="1" &&
                Uri.TryCreate(DisplayedAddress(testTab),UriKind.Absolute,out var pageProbe) && pageProbe.Host=="www.apple.com") {
                PollWebsitePreviewAfterIdle(fixture:true);
                UpdateActiveChrome();
            }
            if(!_pageControlsChecked && CanZoom(testTab) && Kit.ConsumeString(Kit.WKPageCopyTitle(testTab.Page))=="Navigation fixture red"){
                if(!CheckPageControls(testTab)){FinishSmoke("FAIL: page controls or zoom reset",1);return;}
                _pageControlsChecked=true;
            }
            if (navigation.Tick(testTab, url => AddTab(false,url), SelectTab, NavigateTab, DisplayedAddress, ReloadOrStop) is { } result)
                FinishSmoke(result.Text,result.Code);
            return;
        }
        if (_searchCheck is { } check && _active is { } checkTab) {
            if (check.Tick(checkTab) is { } result) FinishSmoke(result.Text, result.Code);
            return;
        }
        ValidateReaderView();
        ApplyActiveWebsiteRules();
        if (_smoke is null && (_home.Visible ? _previewCaptureAfter != 0 : true) && Environment.TickCount64 >= _previewCaptureAfter
            && !_sidebarMotion.Enabled && !_inNativeSizeMove && !_showOverview && !_overviewClosing) {
            _previewCaptureAfter = 0;
            if(!NativePageScrollIsHot())CacheActivePreviewWhenIdle();
        }
        bool pollBackground = _smoke is not null || (++_backgroundPoll % 5 == 0);
        if (_smoke is null && pollBackground && !_home.Visible && !_showOverview && !_overviewClosing)
            StartWallpaper.TrimInactiveRasters();
        if (!pollBackground && _smoke is null && WindowState == FormWindowState.Minimized) return;
        var titleChanged = false;
        foreach (var tab in _items) {
            if (tab != _active && !pollBackground) continue;
            if (_smoke is null && tab != _active) tab.SleepUnusedStartPage();
            if (_videoViews.TryGetValue(tab,out var videoTab)) {
                string titleVideo=videoTab.Title;
                if (titleVideo.Length > 180) titleVideo=titleVideo[..180];
                if (tab.Label.Text != titleVideo) { tab.Label.Text=titleVideo; titleChanged=true; }
                continue;
            }
            if (tab.Page == IntPtr.Zero) {
                if (tab.ShowsSharedStart && tab.Label.Text!=StartTitle(tab)) tab.Label.Text=StartTitle(tab);
                continue;
            }
            if (tab.RendererStopped) continue;
            if (tab==_active) tab.RefreshDarkAppearance();
            var title = tab.ShowsSharedStart ? StartTitle(tab) : Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page));
            if(HasPrivateTab(tab) && !tab.ShowsSharedStart && title.Length>0) title="Private · "+title;
            if (title.Length > 180) title = title[..180];
            if (title.Length > 0 && tab.Label.Text != title) { tab.Label.Text = title; titleChanged = true; }
        }
        if (_active is { } displayed) {
            string address=DisplayedAddress(displayed);
            if(_smoke is null) RefreshTabFavicon(displayed,address);
            if (!_address.Focused) RefreshAddress(knownAddress:address);
            UpdateActiveChrome(address);
        }
        if(_livePopupOpacityCheckStarted)return;
        if (_appearanceCheck is { } appearance && _active is { } appearanceTab) {
            if (appearance.Tick(appearanceTab,theme => { _previewLook = CurrentLook with { Theme=theme }; ApplyAppearancePreviewCore(); }) is { } report)
            {
                if(report.Exit==0 && Environment.GetEnvironmentVariable("SCARFARI_QA_LIVE_POPUP_OPACITY")=="1")
                    BeginLivePopupOpacityCheck();
                else FinishSmoke(report.Text,report.Exit);
            }
            return;
        }
        if (_inputCheck) { CheckHomeInput(); return; }
        if (_sidebar.Visible && (titleChanged || pollBackground)) RefreshSidebar();
        if (_directOpenCheck && _active is { } directTab) {
            if (!_directHistoryProbed && !_home.IsHandleCreated && directTab.Page != IntPtr.Zero &&
                Kit.ConsumeString(Kit.WKPageCopyTitle(directTab.Page)) == "Favorite fixture" && directTab.CanGoBack) {
                _directHistoryProbed=true;
                MoveHistory(false);
            } else if (_directHistoryProbed && directTab.ShowsSharedStart && directTab.CanGoForward && _home.Visible) {
                FinishSmoke("PASS: direct HTTP launch skipped the unused Start Page renderer; Back reopened Start Page with Forward intact.",0);
            } else if (DateTime.UtcNow > _deadline) {
                FinishSmoke("FAIL: direct launch or virtual Start Page history did not settle.",1);
            }
            return;
        }
        if (_blankCheck is { } blank && _active is { } active) {
            if (Environment.GetEnvironmentVariable("SCARFARI_QA_DOWNLOAD_TRANSFER")=="1") { CheckDownloadTransfer(blank,active); return; }
            if (Environment.GetEnvironmentVariable("SCARFARI_QA_RESIDENT_MEMORY")=="1") { CheckResidentMemory(blank,active); return; }
            if (Environment.GetEnvironmentVariable("SCARFARI_QA_TAB_MEMORY")=="1") {
                CheckTabMemory(blank,active);
                return;
            }
            if (_items.Count > 1 && !_tabs.LayoutFits()) { FinishSmoke("FAIL: tab strip layout",1); return; }
            if (blank.Tick(_home,active,_items,() => AddTab(false),() => {
                var selected = _items[^1];
                if (!_tabs.MoveTab(selected.Strip, 0) || _items[0] != selected) {
                    FinishSmoke("FAIL: strip order did not follow tab reorder",1);
                    return;
                }
                SelectTab(_items[1]);
            },MoveHistory, () => _siteTint, CaptureStartWallpaper,()=> (_toolbar.Palette,_tabs.WebsitePalette)) is { } blankReport)
                FinishSmoke(blankReport.Text, blankReport.Code);
            return;
        }
        if (_smoke is null) return;
        if (DateTime.UtcNow > _deadline) {
            string details = _active?.Label.Text ?? "";
            if (_active is not null && _stage is >=4 and <=6) _ = ViewportMatches(_active,out details);
            FinishSmoke($"FAIL: timed out at step {_stage}, {details}; fullscreen={_fullscreen}; outer={WindowChrome.OuterBounds(Handle)}; form={ClientSize}",1);
        }
        else if (_stage == 0 && _active is not null && Kit.ConsumeString(Kit.WKPageCopyTitle(_active.Page)) == "Start Page") {
            _refractionSmokeStarted ??= DateTime.UtcNow;
            _refractionSmoke = _toolbar.RefreshRefraction(_active.Window, _active.Host, suspended: false, isStartPage: true);
            _refractionColorSmoke = _toolbar.HasChromaticRefraction;
            _startWallpaperSmoke = _toolbar.UsesStartPageBackdrop;
            if (!_refractionColorSmoke && DateTime.UtcNow - _refractionSmokeStarted < TimeSpan.FromSeconds(2.6)) return;
            _stage = 1;
            _active.LoadHtml("<title>Waiting for JS</title><script>document.title='WebKit JavaScript OK'</script>");
        } else if (_stage == 1 && _active?.Label.Text == "WebKit JavaScript OK") {
            _stage = 2;
            AddTab(false);
        } else if (_stage == 2 && _items.Count == 2 && _active is not null && Kit.ConsumeString(Kit.WKPageCopyTitle(_active.Page)) == "Start Page") {
            _stage = 3;
            _toolbar.ClickSidebarForSmoke();
            if (!_sidebar.Visible || _sidebar.TabCount != 2 || _area.Left != _sidebar.Right || _tabs.Left != _sidebar.Right) {
                FinishSmoke("FAIL: Sidekick inventory or geometry", 1); return;
            }
            _sidebar.SetAppearance(_toolbar.Palette,HomeAppearance.Pastel,_area.Top,_toolbar.SafariStartGlass);
            if (!_toolbar.CheckDockedSidebar(_sidebar) || _sidebar.Top!=0) { FinishSmoke("FAIL: full-height Sidekick header",1); return; }
            if (!_sidebar.CheckOpaqueRowPaint()) { FinishSmoke("FAIL: Sidekick row picked up foreign paint",1); return; }
            using (var sideImage=new Bitmap(_sidebar.Width,_sidebar.Height)) {
                _sidebar.DrawToBitmap(sideImage,_sidebar.ClientRectangle);
                sideImage.Save(Path.ChangeExtension(_smoke!,".sidechick.png")!);
            }
            using(var surface=new Bitmap(_sidebar.Width,_sidebar.Height)) {
                using(var canvas=Graphics.FromImage(surface))_sidebar.PaintLayerForCheck(canvas);
                if(!SystemInformation.HighContrast && !CheckSidebarToolbarVeil(surface)) {
                    FinishSmoke("FAIL: wallpaper leaks beside the Sidekick header",1);return;
                }
            }
            _toolbar.ClickOverviewForSmoke();
            if (!_overview.Visible || _overview.VisibleCardCount != 3 || !_overview.CheckSearchForFixture() || !_overview.CheckPointerSelection() || _active.Host.Visible) { FinishSmoke("FAIL: Overview inventory", 1); return; }
            _overview.ClickBackgroundForCheck();
            if (_showOverview || _active.Host.Visible==false) { FinishSmoke("FAIL: All Tabs background dismissal",1);return; }
            _toolbar.ClickOverviewForSmoke();
            _overview.ActivateFirstForCheck();
            if (_showOverview || _active != _items[0] || !_active.Host.Visible) { FinishSmoke("FAIL: Overview selection", 1); return; }
            var originalTabs=_items.ToArray();
            AddTab(false);
            AddTab(false);
            _toolbar.ClickOverviewForSmoke();
            _overview.CloseLastPairForCheck();
            if(!_showOverview || !_items.SequenceEqual(originalTabs)) { FinishSmoke("FAIL: Close selected tabs changed unselected tabs",1);return; }
            SetOverview(false);
            SelectTab(_items[0]);
            CloseTab(_items[1]);
        } else if (_stage == 3 && _items.Count == 1 && _active?.Label.Text == "WebKit JavaScript OK") {
            _stage = 4;
            _toolbar.ClickSidebarForSmoke(); // Exercise the actual button again with a live page.
            if (_sidebar.Visible) { FinishSmoke("FAIL: Sidekick did not close on pointer click", 1); return; }
            AddTab(false);
            _active!.LoadHtml(ViewportFixture);
        } else if (_stage == 4 && _active is not null && ViewportMatches(_active, out _)) {
            _windowedSmokeViewport = _active.Host.ClientSize;
            _normalSmokeFrame = WindowChrome.OuterBounds(Handle);
            _stage = 5;
            _toolbar.ClickGreenForSmoke();
            // Two input events in one dispatch should queue only one transition.
            _toolbar.ClickGreenForSmoke();
        } else if (_stage == 5 && _fullscreen && _active is not null && ViewportMatches(_active, out _) &&
                   _active.Host.ClientSize != _windowedSmokeViewport) {
            _fullscreenSmokeViewport = _active.Host.ClientSize;
            var expected = Screen.FromHandle(Handle).Bounds;
            var outer = WindowChrome.OuterBounds(Handle);
            if (outer != expected || ClientSize != expected.Size ||
                _toolbar.Visible || _tabs.Visible || _sidebar.Visible || _fullscreenSmokeViewport != expected.Size) {
                FinishSmoke($"FAIL: fullscreen outer={outer}, client={ClientSize}, expected={expected}, web={_fullscreenSmokeViewport}, toolbar={_toolbar.Visible}, tabs={_tabs.Visible}, sidebar={_sidebar.Visible}",1); return;
            }
            _stage = 6;
            var monitorTop = new Point(expected.Left + expected.Width / 2, expected.Top);
            if (WindowChrome.TestImmediateChild(Handle, new Point(ClientSize.Width / 2, 2)) != _fullscreenEdge.Handle) {
                FinishSmoke("FAIL: WebKit covered the native fullscreen edge", 1); return;
            }
            UpdateFullscreenPointer(new Point(monitorTop.X, monitorTop.Y + LogicalToDeviceUnits(9)));
            if (!_toolbar.Visible || !_tabs.Visible || _fullscreenEdge.Visible || _active.Host.ClientSize != _fullscreenSmokeViewport || !ViewportMatches(_active, out _)) {
                FinishSmoke("FAIL: fullscreen toolbar reveal changed the viewport", 1); return;
            }
            UpdateFullscreenPointer(new Point(monitorTop.X, monitorTop.Y + 160));
            if (_toolbar.Visible || !_fullscreenEdge.Visible) { FinishSmoke("FAIL: edge did not return when pointer left", 1); return; }
            WindowChrome.SendTestMessage(_fullscreenEdge.Handle, 0x0201);
            if (!WindowChrome.CheckCornerMask(Handle,RectangleToScreen(ClientRectangle),false)) { FinishSmoke("FAIL: rounded fullscreen corners",1); return; }
            if (!_toolbar.Visible || WindowChrome.TestImmediateChild(Handle, new Point(ClientSize.Width / 2, 2)) != _toolbar.Handle) {
                FinishSmoke("FAIL: native edge press did not lift the toolbar above WebKit", 1); return;
            }
            _toolbar.ClickGreenForSmoke();
        } else if (_stage == 6 && !_fullscreen && _active is not null && ViewportMatches(_active, out _) &&
                   _active.Host.ClientSize == _windowedSmokeViewport && FixtureHasPainted(_active)) {
            if (!CheckFlushFrame() || !WindowChrome.CheckCornerMask(Handle,RectangleToScreen(ClientRectangle),!SystemInformation.HighContrast)) { FinishSmoke("FAIL: window mask did not restore all four corners",1); return; }
            if (WindowChrome.OuterBounds(Handle) != _normalSmokeFrame || _items.Count != 2 || !_toolbar.Visible || !_tabs.Visible || !WindowedChromeSpansClient()) {
                FinishSmoke("FAIL: normal bounds or two-tab session changed",1); return;
            }
            if (++_fullscreenSmokeCycles < 3) {
                _stage = 5;
                _toolbar.ClickGreenForSmoke();
            } else {
                _stage = 8;
                _toolbar.ClickYellowForSmoke();
            }
        } else if (_stage == 8 && WindowChrome.IsIconic(Handle)) {
            _stage = 9;
            WindowChrome.Restore(Handle);
        } else if (_stage == 9 && !WindowChrome.IsIconic(Handle) && _active is not null &&
                   ViewportMatches(_active,out _) && WindowChrome.OuterBounds(Handle) == _normalSmokeFrame) {
            _stage = 10;
            _toolbar.ClickGreenForSmoke();
        } else if (_stage == 10 && _fullscreen && _active is not null && ViewportMatches(_active,out _) &&
                   _active.Host.ClientSize == _fullscreenSmokeViewport) {
            _stage = 11;
            ApplyFullscreenChrome(showToolbar:true);
            _toolbar.ClickYellowForSmoke();
        } else if (_stage == 11 && !_fullscreen && WindowChrome.IsIconic(Handle)) {
            _stage = 12;
            WindowChrome.Restore(Handle);
        } else if (_stage == 12 && !WindowChrome.IsIconic(Handle) && _active is not null &&
                   ViewportMatches(_active,out _) && WindowChrome.OuterBounds(Handle) == _normalSmokeFrame) {
            if (!_toolbar.Visible || _items.Count != 2) { FinishSmoke("FAIL: minimize/restore lost chrome or tabs",1); return; }
            _toolbar.ClickOverviewForSmoke();
            if (!_overview.Visible || _active.Host.Visible) { FinishSmoke("FAIL: All Tabs did not open after fullscreen/minimize", 1); return; }
            _toolbar.ClickOverviewForSmoke();
            if (_overview.Visible || !_active.Host.Visible) { FinishSmoke("FAIL: All Tabs did not restore the native page", 1); return; }
            _toolbar.ClickSidebarForSmoke();
            if (!_sidebar.Visible || _sidebar.TabCount != 2) { FinishSmoke("FAIL: Sidekick did not open after fullscreen/minimize", 1); return; }
            _toolbar.ClickSidebarForSmoke();
            _stage = 15;
        } else if (_stage == 15 && _active is not null && ViewportMatches(_active, out _) &&
                   FixtureHasPainted(_active, checkRight: true)) {
            _stage = 13;
            // Resize a loaded document repeatedly, then verify that the final native and DOM
            // viewports converge without replacing the WebKit view or its document.
            WindowChrome.SendTestMessage(Handle, 0x0231);
            for (int i = 0; i < 4; i++) {
                ClientSize = new Size(ClientSize.Width + 9, ClientSize.Height + 5);
                if (!WindowedChromeSpansClient() || !NativePageSpansHost(_active) ||
                    !_resizeFrame.Visible || _resizeFrame.Bounds != _area.ClientRectangle || !_resizeFrame.FixtureEdgePainted()) {
                    FinishSmoke($"FAIL: widened layout={WindowedChromeSpansClient()} frame={ClientSize} toolbar={_toolbar.Bounds} tabs={_tabs.Bounds} view={_area.Bounds}, native={NativePageSpansHost(_active)}, sizing={_inNativeSizeMove}, image={_resizeFrame.HasImage}, visible={_resizeFrame.Visible}, overlay={_resizeFrame.Bounds}, host={_area.ClientRectangle}, edge={_resizeFrame.FixtureEdgePainted()}", 1); return;
                }
            }
        } else if (_stage == 13 && !_fullscreen && _active is not null &&
                   ViewportMatches(_active,out _) && _active.Host.ClientSize.Width > _windowedSmokeViewport.Width &&
                   FixtureHasPainted(_active, checkRight: true)) {
            // Verify real pixels at the newly exposed edge before simulating mouse release.
            for (int i = 0; i < 4; i++) {
                ClientSize = new Size(ClientSize.Width - 18, ClientSize.Height - 10);
                if (!WindowedChromeSpansClient() || !NativePageSpansHost(_active)) {
                    FinishSmoke("FAIL: narrowing left an uncovered strip or moved tabs", 1); return;
                }
            }
            WindowChrome.SendTestMessage(Handle, 0x0232);
            _stage = 14;
            Bounds = _normalSmokeFrame;
        } else if (_stage == 14 && !_fullscreen && _active is not null &&
                   ViewportMatches(_active,out _) && _active.Host.ClientSize == _windowedSmokeViewport && FixtureHasPainted(_active) && !_resizeFrame.Visible && !_resizeFrame.HasImage) {
            CloseTab(_active);
            _stage = 7;
        } else if (_stage == 7 && _active?.Label.Text == "WebKit JavaScript OK") {
            if(!PrecisionGestureFixture.Verify() || !CheckShortcutRouting() || !SafariToolbar.CheckRefractionWithDisposedHost(_toolbar)) {FinishSmoke("FAIL: Meridian shortcut or gesture fixture",1);return;}
            if(!CheckEdgeInput()){FinishSmoke("FAIL: actual resize border input or drag bounds",1);return;} if(!CheckCaptionSnap()){FinishSmoke("FAIL: caption hit or screen-edge snap placement",1);return;}
            bool input = ResolveInput("example.com") == "https://example.com/" && ResolveInput("a b").EndsWith("a%20b") &&
                ResolveInput("file:///C:/Windows").StartsWith("https://www.google.com/");
            var originalSize = ClientSize;
            ClientSize = new Size(610, originalSize.Height);
            bool narrow = _toolbar.LayoutPasses();
            ClientSize = new Size(1110, originalSize.Height);
            bool wide = _toolbar.LayoutPasses() && !_tabs.Visible && AddressDisplay("https://example.com/a", false) == "example.com" && AddressDisplay("https://example.com/a", true) == "https://example.com/a";
            _toolbar.SetPageState(.55, true);
            bool stopState = _toolbar.IsLoading;
            _toolbar.SetPageState(1, false);
            bool reloadState = !_toolbar.IsLoading;
            Rectangle oldFrame = WindowChrome.OuterBounds(Handle);
            SetFullscreen(true);
            bool entered = _fullscreen && !_toolbar.Visible && WindowChrome.OuterBounds(Handle) == Screen.FromHandle(Handle).Bounds;
            SetFullscreen(false);
            bool restored = !_fullscreen && WindowChrome.OuterBounds(Handle) == oldFrame;
            int borderResult = WindowChrome.LastBorderResult;
            bool noLightBorder = !OperatingSystem.IsWindowsVersionAtLeast(10,0,22000) || borderResult == 0;
            if (!entered || !restored || !noLightBorder) { FinishSmoke($"FAIL: native fullscreen={entered}, restored={restored}, noLightBorder={noLightBorder}, DWM={borderResult}",1); return; }
            using (var bitmap = new Bitmap(_toolbar.Width, _toolbar.Height)) {
                _toolbar.DrawToBitmap(bitmap, _toolbar.ClientRectangle);
                bitmap.Save(Path.ChangeExtension(_smoke, ".png"));
            }
            ClientSize = originalSize;
            if (!narrow || !wide || !stopState || !reloadState) { FinishSmoke($"FAIL: toolbar layout narrow={narrow} wide={wide}", 1); return; }
            FinishSmoke((input ? "PASS: WebKit loaded the Start Page and ran JavaScript; new tab, close tab, selection, Sidekick, All Tabs range and batch selection, address parsing and narrow/wide toolbar geometry, reload/stop states, fullscreen monitor bounds, restore and DWM border checks passed." + (_refractionSmoke ? _refractionColorSmoke ? (_startWallpaperSmoke ? " Start Page wallpaper refraction passed; live window sampling disabled." : " Start Page refraction source prepared.") : " Native page source captured without chroma." : " Native source unavailable in this run.")  : "FAIL: address parsing") + Environment.NewLine + $"Green button: {_fullscreenSmokeCycles} immersive cycles, chrome hidden/revealed/restored. Yellow button minimized and restored from both normal and immersive modes. WebKit DOM/native viewport round trip: {_windowedSmokeViewport.Width}x{_windowedSmokeViewport.Height} -> {_fullscreenSmokeViewport.Width}x{_fullscreenSmokeViewport.Height} -> {_windowedSmokeViewport.Width}x{_windowedSmokeViewport.Height}; prefers-color-scheme: dark." + Environment.NewLine + "Pointer paths: Sidekick and All Tabs opened and closed after fullscreen/minimize. All eight edge and corner presses resized the real window above WebKit; revealed toolbar, caption snapping and drag-to-restore verified. Native page filled the client at all eight width/height changes during a resize drag. Tabs stayed below the toolbar after restore. The retained frame painted the widened edge immediately at every growth step; live WebKit caught up before release and the retained frame cleared after release.\nDefault WebKit user agent: " + Kit.ConsumeString(Kit.WKPageCopyUserAgent(_active.Page)), input ? 0 : 1);
        }
    }
    private bool CaptureStartWallpaper()
    {
        if (!_home.Visible || !_tabs.Visible) return false;
        if (SystemInformation.HighContrast) return true;
        using var page = new Bitmap(_home.Width,_home.Height);
        _home.DrawToBitmap(page,_home.ClientRectangle);
        using var composed = new Bitmap(ClientSize.Width,ClientSize.Height);
        using var canvas=Graphics.FromImage(composed);
        using var toolbar=new Bitmap(_toolbar.Width,_toolbar.Height);
        using var tabs=new Bitmap(_tabs.Width,_tabs.Height);
        _toolbar.DrawToBitmap(toolbar,_toolbar.ClientRectangle);
        _tabs.DrawToBitmap(tabs,_tabs.ClientRectangle);
        canvas.DrawImageUnscaled(toolbar,_toolbar.Location);
        canvas.DrawImageUnscaled(tabs,_tabs.Location);
        canvas.DrawImageUnscaled(page,_area.Location);
        composed.Save(Path.ChangeExtension(_smoke!,".png"));
        // Check the wallpaper veil, opaque tabs and one-pixel separator away from any controls.
        static int Delta(Color a,Color b) => Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B);
        int x = Math.Min(3, _area.Width-1);
        var backing=StartWallpaper.ChromeColor(_toolbar.Palette);
        var toolbarPixel=toolbar.GetPixel(x,toolbar.Height-1);
        var tabsPixel=tabs.GetPixel(x,0);
        var seam=tabs.GetPixel(x,tabs.Height-1);
        if(_homeAppearance==HomeAppearance.Dark){
            int chrome=(_home.PlainLight?StartWallpaper.PlainLight:StartWallpaper.SolidStartChrome).ToArgb();
            return toolbarPixel.ToArgb()==chrome && tabsPixel.ToArgb()==chrome && seam.ToArgb()==chrome &&
                page.GetPixel(x,2).ToArgb()==(_home.PlainLight?StartWallpaper.PlainLight:StartWallpaper.SolidStartColor).ToArgb();
        }
        if(_toolbar.SafariStartGlass) {
            using var raw=new Bitmap(ClientSize.Width,ClientSize.Height);
            using var background=Graphics.FromImage(raw);
            var bounds=new Rectangle(Point.Empty,ClientSize);
            StartWallpaper.PaintWindow(background,bounds,bounds,_homeAppearance);
            return _toolbar.Palette.Light &&
                toolbarPixel.ToArgb()==raw.GetPixel(_toolbar.Left+x,_toolbar.Bottom-1).ToArgb() &&
                tabsPixel.ToArgb()==raw.GetPixel(_tabs.Left+x,_tabs.Top).ToArgb() &&
                Delta(page.GetPixel(page.Width/4,2),backing)>34;
        }
        return Delta(toolbarPixel,backing)>7 && tabsPixel.ToArgb()==backing.ToArgb() &&
            Delta(seam,backing)>15 && Delta(page.GetPixel(page.Width/4,2),backing)>34 &&
            page.GetPixel(page.Width/2,10).G>160;
    }

    private bool CheckSidebarToolbarVeil(Bitmap sidebar)
    {
        if(SystemInformation.HighContrast || _homeAppearance==HomeAppearance.Dark)return true;
        int x=sidebar.Width-1,y=Math.Min(10,_toolbar.Height-1);
        if(x<0||y<0)return false;
        using var expected=new Bitmap(sidebar.Width,_toolbar.Height);
        using var g=Graphics.FromImage(expected);
        var rect=new Rectangle(-_sidebar.Left,0,ClientSize.Width,ClientSize.Height);
        StartWallpaper.PaintToolbar(g,rect,new Rectangle(Point.Empty,expected.Size),_homeAppearance,_toolbar.Palette,safariGlass:_toolbar.SafariStartGlass);
        return sidebar.GetPixel(x,y).ToArgb()==expected.GetPixel(x,y).ToArgb();
    }
    private bool CheckFloatingSidebar()
    {
        if (!_home.Visible || SystemInformation.HighContrast || _homeAppearance==HomeAppearance.Dark) return true;
        using var sidebar=new Bitmap(_sidebar.Width,_sidebar.Height);
        using var canvas=Graphics.FromImage(sidebar);
        _sidebar.PaintLayerForCheck(canvas);
        using var background=new Bitmap(ClientSize.Width,ClientSize.Height);
        using var clean=Graphics.FromImage(background);
        var window=new Rectangle(Point.Empty,ClientSize);
        StartWallpaper.PaintWindow(clean,window,window,_homeAppearance);
        int distinct=0, x=_sidebar.Width-1;
        if(!CheckSidebarToolbarVeil(sidebar)) return false;
        for(int y=_area.Top+8;y<_sidebar.Height-12;y+=31) {
            if (sidebar.GetPixel(x,y)!=background.GetPixel(x,y)) return false;
            if (sidebar.GetPixel(x/2,y)!=background.GetPixel(x/2,y)) distinct++;
        }
        return distinct>0 && _sidebar.Left==0;
    }

    private void UpdateActiveChrome(string? knownAddress=null)
    {
        if (_closing || IsDisposed || Disposing || Program.ShuttingDown || _active is not { } tab) return;
        var url = knownAddress ?? DisplayedAddress(tab);
        bool shareable = Uri.TryCreate(url, UriKind.Absolute, out var pageUrl) && pageUrl.Scheme is "https" or "http";
        var video = ActiveVideo;
        bool start = !_showOverview && video is null && (tab.ShowsSharedStart || (!shareable && tab.Label.Text == StartTitle(tab)));
        RememberShortcutHistory(tab,url);
        // The overview is a layer over the current tab. Preserve the current
        // toolbar material until a destination is chosen, rather than showing
        // an unrelated default palette between light and dark pages.
        if(!_showOverview)UpdateChrome(start,shareable && !tab.RendererStopped,url);
        UpdateNavigationIndicator(tab,video,shareable);
        if (_smoke is null) {
            Control? host = _home.Visible ? _home : DisplayedTab?.Host;
            _toolbar.RefreshRefraction(DisplayedTab?.Window ?? IntPtr.Zero,host,
                _showOverview || WindowState == FormWindowState.Minimized || Form.ActiveForm != this || host?.Visible != true,
                isStartPage:start);
        }
        _back.Enabled = video is not null || tab.CanGoBack;
        _forward.Enabled = video?.CanGoForward ?? tab.CanGoForward;
    }

    private void UpdateNavigationIndicator(Tab tab,VideoSurface? video,bool shareable)
    {
        bool live=!tab.ShowsSharedStart && tab.Page!=IntPtr.Zero && !tab.RendererStopped;
        _toolbar.SetPageState(video is not null ? (video.Loading ? .45 : 1) :
            live ? Kit.WKPageGetEstimatedProgress(tab.Page) : 1,shareable,
            waitingForPage:video is null && live && tab.InitialLoadPending);
    }

    private void UpdateChrome(bool start,bool website,string url)
    {
        website=website && _preferences.TintChrome;
        var page = DisplayedTab?.Page ?? IntPtr.Zero;
        Rectangle? wallpaper = start && _homeAppearance != HomeAppearance.Dark && _area.Width > 1 && ClientSize.Height > 1
            ? new Rectangle(Point.Empty,ClientSize) : null;
        if (wallpaper is { } full) {
            _tabs.SetStartBackdrop(new Rectangle(full.X-_tabs.Left,-_tabs.Top,full.Width,full.Height),_homeAppearance,safariGlass:CurrentLook.StartChrome!="Tinted");
            int top = (int)Math.Round(_area.Top * 96d / DeviceDpi);
            if (page != IntPtr.Zero && Kit.WKPageGetEstimatedProgress(page) >= .95 &&
                (_wallpaperPage != page || _wallpaperTop != top)) {
                _wallpaperPage=page;
                _wallpaperTop=top;
                PageChrome.SetWallpaperOffset(page,top);
            }
        } else {
            _tabs.SetStartBackdrop(null);
            _wallpaperPage=IntPtr.Zero;
        }
        if (!website || _chromePage != page || _chromeAddress != url) {
            PageChrome.Cancel(_tintRequest);
            _tintRequest=0;
            _siteTint=_authoredSiteTopEdge=null;
            _siteTintAttempts=0;
            _pageGlassBackdrop?.Dispose();
            _pageGlassBackdrop=null;
            _tintNext=0;
            _chromePage=website ? page : IntPtr.Zero;
            _chromeAddress=website ? url : "";
        }
        var edgeVideo = website ? ActiveVideo : null;
        if (edgeVideo is not null && !SystemInformation.HighContrast &&
            WindowState != FormWindowState.Minimized) edgeVideo.RefreshHeaderColor();
        var videoTint=edgeVideo?.HeaderColor;
        // A settled viewport can show composited banners that CSS metadata misses.
        // Its actual top edge wins over the lower page, appearance theme and tint slider.
        var preview=website && DisplayedTab is {} topTab ? GetPreviewIdentity(topTab) : null;
        var renderedEdge=preview is {} current && HasCurrentPreview(current) ? _tabPreviews[current.Tab].TopEdge : null;
        var edgeTint=renderedEdge ?? videoTint ?? _authoredSiteTopEdge ?? _siteTint;
        bool matchPageEdge=website && edgeTint.HasValue;
        bool safariGlass=wallpaper.HasValue && CurrentLook.StartChrome!="Tinted";
        bool solidStart=start && _homeAppearance==HomeAppearance.Dark;
        _toolbar.SetBackdrop(wallpaper,edgeTint,start ? _homeAppearance : HomeAppearance.Pastel,
            website:website,matchPageEdge:matchPageEdge,windowAppearance:safariGlass ? (_homeAppearance==HomeAppearance.Custom ? (StartWallpaper.WantsDarkChrome(ClientSize)?"Dark":"Light") : (StartWallpaper.IsDarkPreset(_homeAppearance)?"Dark":"Light")) : CurrentLook.Theme,glassTint:CurrentLook.Tint,safariGlass:safariGlass,solidStart:solidStart,customChromeSample:_homeAppearance==HomeAppearance.Custom ? StartWallpaper.ChromeSample(ClientSize) : null,exactWebsiteEdge:matchPageEdge);
        _tabs.SetWebsitePalette(_toolbar.Palette,matchPageEdge:matchPageEdge||solidStart,siteChrome:website||solidStart);
        SynchronizeWebsiteChromeFrost(website,preview);
        if(start) _home.SetEditorPalette(_toolbar.Palette);
        _toolbar.SetStartBoundary(wallpaper.HasValue && !_tabs.Visible && !_fullscreen);
        if (_sidebar.Visible) _sidebar.SetAppearance(_toolbar.Palette,start ? _homeAppearance : null,_area.Top,safariGlass);
        long stamp=Environment.TickCount64;
        if (!website || SystemInformation.HighContrast || page == IntPtr.Zero || stamp < _tintNext ||
            _siteTintAttempts>=2 || _siteTint.HasValue || WindowState == FormWindowState.Minimized ||
            (_smoke is null && (!WindowChrome.IsForeground(Handle) || _sidebarMotion.Enabled || _inNativeSizeMove)) ||
            Kit.WKPageGetEstimatedProgress(page) < .98) return;
        PageChrome.Cancel(_tintRequest);
        _siteTintAttempts++;
        _tintNext=stamp+1600;
        _tintRequest=PageChrome.Sample(page,value => {
            if (_blankCheck is not null) _blankCheck.LastTintResult=value;
            if (IsDisposed || Disposing || _showOverview || DisplayedTab?.Page != page || _chromeAddress != url ||
                Kit.ReadUrl(page) != url || PageChrome.Parse(value,url) is not { } tint) return;
            _siteTint=tint; _authoredSiteTopEdge=PageChrome.ParseTopEdge(value,url);
            _pageGlassBackdrop?.Dispose();
            _pageGlassBackdrop=PageChrome.ParsePageSwatches(value,url) is { } samples
                ? GlassBackdrop.FromPageSwatches(samples,_area.Bounds) : null;
            UpdateChrome(start:false,website:true,url);
        });
    }

    private void FinishSmoke(string result, int exitCode)
    {
        ResetPlayerCursor();
        SmokeExitCode = exitCode;
        File.WriteAllText(_smoke!, result);
        Close();
    }
    private bool _timersDisposed;
    private void PositionFixtureDialog(Form dialog)
    {
        if(!_settingsCheck || Environment.GetEnvironmentVariable("SCARFARI_QA_OFFSCREEN_VIDEO")!="1")return;
        dialog.StartPosition=FormStartPosition.Manual;
        dialog.Location=new Point(SystemInformation.VirtualScreen.Right+4096,SystemInformation.VirtualScreen.Top);
    }
    private Task<bool>? _privacyNativeFixture;
    private void StopBrowserTimers()
    {
        if (_timersDisposed) return;
        _timersDisposed = true;
        StopSecurityFixture(false);
        StopProfileCookieFixture(false);
        StopAdGuardBundleFixture();
        CancelSmartWork(resetWarm:true);
        EndSidebarPaint();
        _sidebarMotion.Dispose();
        _dcompSidebar.Dispose();
        foreach (var timer in new[] { _fullscreenHover, _viewportSettle, _update }) {
            timer.Stop();
            timer.Dispose();
        }
        Application.RemoveMessageFilter(this);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) {
            _closing = true;
            EndMediaPresentation(false);
            StopBrowserTimers();
            ClearWebsiteChromeFrost();
        }
        base.Dispose(disposing);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel || _closing) return;
        _closing = true;
        EndMediaPresentation(false);
        ResetPlayerCursor();
        StopBrowserTimers();
        DisposePrecisionGestures();
        DisposePageFind();
        CloseReaderView();
        _appearanceControls?.Close();
        _settingsWindow?.Close();
        _downloads?.Dispose();
        _overviewHomePreview?.Dispose();
        ClearWebsiteChromeFrost();
        foreach(var preview in _tabPreviews.Values) preview.Image.Dispose();
        _tabPreviews.Clear();
        ForgetSharpOverview();
        PageChrome.Cancel(_tintRequest);
        _pageGlassBackdrop?.Dispose();
        _pageGlassBackdrop=null;
        ClearResizeFrame();
        _blankCheck?.Dispose();
        _videoCheck?.Dispose();
        _appearanceCheck?.Dispose();
        foreach (var video in _videoViews.Values) video.Dispose();
        _videoViews.Clear();
        _shortcutHistoryMenu?.Dispose();
        foreach (var tab in _items) { tab.Dispose();ReleasePrivateTabSession(tab); }
        _items.Clear();
        _navigationCheck?.Dispose();
        _searchCheck?.Dispose();
        if(_previewSiteSession is null)Kit.Release(_store);
        AdGuardBundle.Detach(_context);
        Kit.Release(_context);
        _previewSiteSession?.Dispose();

    }
}

internal sealed class StartViewport : Panel
{
    internal Func<Graphics,bool>? PaintStart { get; set; }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (PaintStart?.Invoke(e.Graphics) != true) base.OnPaintBackground(e);
    }
}

internal sealed class ResizeFrame : Control
{
    private Bitmap? _image;
    internal bool HasImage => _image is not null;
    internal ResizeFrame()
    {
        Visible = false;
        TabStop = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Opaque, true);
    }
    internal void SetImage(Bitmap? image)
    {
        _image?.Dispose();
        _image = image;
        if (image is not null) Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e) => PaintFrame(e.Graphics);
    private void PaintFrame(Graphics canvas)
    {
        if (_image is { } frame)
            canvas.DrawImage(frame, ClientRectangle);
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0084) { m.Result = new IntPtr(-1); return; } // HTTRANSPARENT
        base.WndProc(ref m);
    }
    internal bool FixtureEdgePainted()
    {
        if (Width < 32 || Height < 32) return false;
        using var bitmap = new Bitmap(Width, 32);
        using (var canvas = Graphics.FromImage(bitmap)) PaintFrame(canvas);
        var pixel = bitmap.GetPixel(Width - 12, 20);
        return pixel.B > pixel.R + 12 && pixel.B > 55;
    }
}

internal sealed partial class Tab : IDisposable
{
    internal Panel Host { get; }
    internal SafariTabStrip.TabItem Strip { get; set; } = null!;
    internal Button Label { get; set; } = null!;
    internal IntPtr View { get; private set; }
    internal IntPtr Page { get; private set; }
    internal IntPtr Window { get; private set; }
    private SearchCompatibility? _searchCompatibility;
    private IntPtr _context, _store;
    private nint _retainedTransferContext,_retainedTransferStore;
    private readonly SearchCompatibilityCheck? _searchCheck;
    private string? _startPageHtml;
    internal bool IsFreshStart { get; private set; }
    internal string? RestoreAddress { get; set; }
    internal bool ShowsSharedStart => (IsFreshStart && RestoreAddress is null) || _showStartHistory;
    internal bool CanGoBack => !ShowsSharedStart && Page != IntPtr.Zero && (_hasStartHistory || Kit.WKPageCanGoBack(Page));
    internal bool CanGoForward => Page != IntPtr.Zero && (_showStartHistory || Kit.WKPageCanGoForward(Page));
    private bool _hasStartHistory, _showStartHistory;
    private readonly Func<string,bool>? _routeVideo;
    private DateTime _hiddenAt;
    private bool _preferredDark;
    private bool _appearancePending = true;
    private string? _appearanceUrl;
    private Func<bool> _deferResize;
    private readonly bool _acceleratedForCheck, _miniBrowserMediaForCheck;
    private bool? _presented;
    private readonly bool _nativeSearchAgent;
    internal string? NavigationFailure => _searchCompatibility?.LastFailure;
    internal Tab(Panel host, IntPtr context, IntPtr store, Func<bool> deferResize, SearchCompatibilityCheck? searchCheck = null, bool freshStart = false, bool acceleratedForCheck = false, bool miniBrowserMediaForCheck = false, Func<string,bool>? routeVideo = null, bool nativeSearchAgent = false, bool preferredDark = false,nint popupConfiguration=0,bool youtubeAdFilter=false)
    {
        Host = host;
        _deferResize = deferResize;
        _acceleratedForCheck = acceleratedForCheck;
        _miniBrowserMediaForCheck = miniBrowserMediaForCheck;
        _context = context;
        _store = store;
        _searchCheck = searchCheck;
        IsFreshStart = freshStart;
        _routeVideo = routeVideo;
        _nativeSearchAgent = nativeSearchAgent;
        _preferredDark = preferredDark;
        _youtubeAdFilter = youtubeAdFilter;
        if (!freshStart) CreateView(popupConfiguration);
        Host.Resize += Resize;
    }

    private readonly bool _youtubeAdFilter;
    private void CreateView(nint suppliedConfiguration=0)
    {
        var host = Host;
        var config = suppliedConfiguration==0?Kit.WKPageConfigurationCreate():suppliedConfiguration;
        try {
            if(suppliedConfiguration==0){
            Kit.WKPageConfigurationSetContext(config, _context);
            Kit.WKPageConfigurationSetWebsiteDataStore(config, _store);
            // This WinCairo preview prefers predictable page painting over GPU compositing.
            Kit.ConfigureStableRendering(config, _acceleratedForCheck, _miniBrowserMediaForCheck);
            ConfigureSecurityPreferences(config);
            WebsiteFullscreenBridge.Configure(config);
            WebsiteAppearance.Configure(config, _youtubeAdFilter);
            }else TrackLoginSecurityPreferences(config);
            View = Kit.WKViewCreate(new Kit.Bounds { Right = host.ClientSize.Width, Bottom = host.ClientSize.Height }, config, host.Handle);
        } catch { ReleaseSecurityPreferences();throw; } finally { if(suppliedConfiguration==0)Kit.Release(config); }
        if (View == IntPtr.Zero) {ReleaseSecurityPreferences();throw new InvalidOperationException("WebKit could not create a view.");}
        ViewGeneration++;
        Page = Kit.WKViewGetPage(View);
        Window = Kit.WKViewGetWindow(View);
        AttachWebsiteFullscreenReceiver();
        AttachWebContextMenu();
        _searchCompatibility = new SearchCompatibility(Page, _searchCheck is null ? null : _searchCheck.Matches, _routeVideo, _nativeSearchAgent, RouteMiddleWebNavigation);
        ConfigureSecurityNavigation();
        AttachLoginWindows();
    }
    internal void SetPresented(bool presented)
    {
        if(MediaDetached){_presented=presented;return;}
        if (_presented == presented) return;
        _presented = presented;
        if (IsFreshStart) return;
        if (presented) {
            if (View == IntPtr.Zero) {
                CreateView();
                LoadStartPage(_startPageHtml!);
            }
            Host.Visible = true;
            // Resize and repaint once after the native child has become visible.
            Kit.WKViewSetIsInWindow(View, true);
            Kit.ShowWindow(Window, 8); // SW_SHOWNA sends visibility to WebKit without stealing focus.
            if (!_deferResize()) SyncViewport(repaint: true);
        } else {
            _hiddenAt = DateTime.UtcNow;
            if (View == IntPtr.Zero) return;
            Kit.ShowWindow(Window, 0);
            Host.Visible = false;
            Kit.WKViewSetIsInWindow(View, false);
        }
    }

    internal bool SleepUnusedStartPage()
    {
        // Only the browser's own new, untouched page is safe to recreate.
        // Never unload a site, video, form, or a tab with back/forward history.
        if (_presented != false || View == IntPtr.Zero || _startPageHtml is null ||
            DateTime.UtcNow - _hiddenAt < TimeSpan.FromSeconds(2) ||
            Kit.WKPageGetEstimatedProgress(Page) < .98 ||
            Kit.WKPageCanGoBack(Page) || Kit.WKPageCanGoForward(Page)) return false;
        if (Kit.ReadUrl(Page) is not ("" or "about:blank") ||
            Kit.ConsumeString(Kit.WKPageCopyTitle(Page)) != "Start Page") return false;
        ReleaseView();
        return true;
    }

    internal Bitmap? CaptureResizeFrame()
    {
        var size = Host.ClientSize;
        if (MediaDetached || _presented != true || !Kit.IsWindow(Window) || size.Width < 8 ||
            size.Height < 8 || (long)size.Width * size.Height > 9_000_000 ||
            Kit.WKPageGetEstimatedProgress(Page) < .95) return null;
        var bitmap = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        try {
            using var canvas = Graphics.FromImage(bitmap);
            canvas.Clear(Color.Magenta);
            var dc = canvas.GetHdc();
            try { WindowChrome.PaintPageClient(Window, dc); }
            finally { canvas.ReleaseHdc(dc); }
            if (bitmap.GetPixel(size.Width / 2, size.Height / 2).ToArgb() != Color.Magenta.ToArgb() &&
                bitmap.GetPixel(size.Width - 4, size.Height - 4).ToArgb() != Color.Magenta.ToArgb() &&
                bitmap.GetPixel(3, 3).ToArgb() != Color.Magenta.ToArgb())
                return bitmap;
        } catch (ExternalException) {
            // If the native surface isn't printable, keep the usual live resize.
        }
        bitmap.Dispose();
        return null;
    }

    private void Resize(object? sender, EventArgs e)
    {
        if (MediaDetached || _presented == true && !_deferResize()) SyncViewport(repaint: false);
    }
    internal void PrepareSidebarViewport(Size target) { if(!MediaDetached)SyncViewportSize(target,repaint:false); }
    internal void SyncViewport(bool repaint) => SyncViewportSize(Host.ClientSize,repaint);
    private void SyncViewportSize(Size target,bool repaint)
    {
        if (Host.IsDisposed || Window == IntPtr.Zero || !Kit.IsWindow(Window) ||
            target.Width < 1 || target.Height < 1) return;
        // Retain existing pixels and let WebKit handle WM_SIZE only for real size changes.
        if (!Kit.GetClientRect(Window, out var bounds) || bounds.Right != target.Width || bounds.Bottom != target.Height)
            Kit.SetWindowPos(Window, IntPtr.Zero, 0, 0, target.Width, target.Height, 0x0014);
        // Invalidate asynchronously without clearing the current frame.
        if (repaint) Kit.RedrawWindow(Window, IntPtr.Zero, IntPtr.Zero, 0x0021);
    }
    internal bool SetPreferredAppearance(bool dark)
    {
        if (_preferredDark == dark) return false;
        _preferredDark = dark;
        _appearancePending = true;
        if (Page != IntPtr.Zero && !RendererStopped && !SystemInformation.HighContrast)
            Kit.WKPageSetUseDarkAppearanceForTesting(Page,dark);
        return true;
    }

    internal void RefreshDarkAppearance()
    {
        if (SystemInformation.HighContrast || Kit.WKPageGetEstimatedProgress(Page) < .95) return;
        var url = Kit.ReadUrl(Page);
        if (!_appearancePending && string.Equals(url,_appearanceUrl,StringComparison.Ordinal)) return;
        // The pinned Win port ignores this until its content process has started.
        Kit.WKPageSetUseDarkAppearanceForTesting(Page,_preferredDark);
        _appearanceUrl=url;
        _appearancePending=false;
    }

    internal void BeginVisitFromStart(string address)
    {
        RestoreAddress=null;
        // Navigating from virtual Start clears that tab's forward branch, as on a normal page.
        if (View != IntPtr.Zero) ReleaseView();
        IsFreshStart = _showStartHistory = false;
        _hasStartHistory = true;
        _presented = null;
        CreateView();
        Load(address);
    }

    internal void ShowStart() { _showStartHistory = true; }

    internal void MoveHistory(bool forward)
    {
        if (Page == IntPtr.Zero) return;
        if (forward) {
            if (_showStartHistory) _showStartHistory = false;
            else if (Kit.WKPageCanGoForward(Page)) Kit.WKPageGoForward(Page);
        } else if (!_showStartHistory) {
            if (Kit.WKPageCanGoBack(Page)) Kit.WKPageGoBack(Page);
            else if (_hasStartHistory) _showStartHistory = true;
        }
    }

    internal bool InitialLoadPending => _searchCompatibility?.InitialLoadPending == true;
    internal void ReloadPage() { _searchCompatibility?.BeginPageLoad(); Kit.WKPageReload(Page); }
    internal void StopPageLoad() { _searchCompatibility?.EndPageLoad(); Kit.WKPageStopLoading(Page); }

    internal void Load(string address)
    {
        TrackExplicitNavigation(address);
        if(RendererStopped) ReplaceRendererView();
        ResetRendererWatch(address);
        _startPageHtml = null;
        _appearancePending = true;
        var url = Kit.WKURLCreateWithUTF8CString(address);
        try {
            if (url != IntPtr.Zero) {
                _searchCompatibility?.BeginPageLoad();
                Kit.WKPageLoadURL(Page,url);
                // Send the preference as soon as this load has a pending content process.
                // The normal load-complete pass resends it if WebKit swapped processes.
                if (!SystemInformation.HighContrast)
                    Kit.WKPageSetUseDarkAppearanceForTesting(Page,_preferredDark);
            }
        }
        finally { Kit.Release(url); }
    }
    internal void LoadHtml(string html)
    {
        _startPageHtml = null;
        LoadDocument(html);
    }
    internal void LoadStartPage(string html)
    {
        _startPageHtml = html;
        LoadDocument(html);
    }
    private void LoadDocument(string html)
    {
        _appearancePending = true;
        var code = Kit.WKStringCreateWithUTF8CString(html);
        try { if (code != IntPtr.Zero) Kit.WKPageLoadHTMLString(Page, code, IntPtr.Zero); }
        finally { Kit.Release(code); }
    }
    private void ReleaseView()
    {
        var returnMedia=BeforeMediaViewRelease;BeforeMediaViewRelease=null;returnMedia?.Invoke();
        if (View == IntPtr.Zero) return;
        DetachWebsiteFullscreenReceiver();
        DetachWebContextMenu();
        DetachLoginWindows();
        _searchCompatibility?.Dispose();
        _searchCompatibility = null;
        ReleaseSecurityPreferences();

        Kit.WKViewSetIsInWindow(View, false);
        Kit.WKPageClose(Page);
        // Deliver WM_DESTROY while WebKit still owns the callback target.
        if (Kit.IsWindow(Window)) Kit.DestroyWindow(Window);
        Kit.Release(View);
        RouteTransferredDownloads(null);
        View = Page = Window = IntPtr.Zero;
        ReleaseTransferReferences();
    }
    public void Dispose()
    {
        Host.Resize -= Resize;
        ReleaseView();
        Host.Dispose();
    }
}
