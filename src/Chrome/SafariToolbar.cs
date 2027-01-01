using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

// One shared semibold face at the existing native chrome sizes.
internal static class ChromeText {
    internal static readonly Font Default = new("Segoe UI Semibold",Control.DefaultFont.SizeInPoints);
    internal static readonly Font Menu = new("Segoe UI Semibold",(SystemFonts.MenuFont??Control.DefaultFont).SizeInPoints);
}

internal sealed class SafariToolbar : Panel
{
    internal static Color TextInk => SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(238, 243, 251);
    private static Color Frame => SystemInformation.HighContrast ? SystemColors.Window : Color.FromArgb(24, 25, 27);
    private static Color Glass => LiquidMaterial.FieldFace(ChromePalette.Default);
    private static Color Edge => SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(77, 79, 82);
    private readonly TextBox _address;
    private readonly GlassField _field;
    private readonly GlyphButton _green, _yellow;
    private readonly List<GlyphButton> _left = [], _right = [], _traffic = [];
    private readonly bool[] _rightVisible=[true,false,true,true];
    private ScarfariContextMenu? _customizationMenu;
    private readonly GlyphButton _search, _reload, _mediaPip;
    private bool _mediaAvailable;
    internal event Action? PictureInPictureRequested;
    internal bool MediaButtonForFixture=>_mediaPip.Visible;
    internal void ClickMediaForFixture()=>_mediaPip.ClickPointerForSmoke();
    internal void SetMediaAvailable(bool available){
        if(_mediaAvailable==available)return;_mediaAvailable=available;_mediaPip.Visible=available;
        PlaceAddressContents();
    }
    internal Control Back { get; }
    internal Control Forward { get; }
    internal bool IsLoading { get; private set; }
    internal event Action? PageMenuRequested;
    internal event Action<string>? AddressDropped;
    private bool _pageAvailable;
    internal Rectangle AddressBounds => _field.Bounds;
    internal Control PageMenuButton => _search;
    internal Control SidebarMenuButton => _sidebarMenuButton;
    private Rectangle _nav, _actions, _sidebarCapsule;
    private Sidechick? _dockedSidebar;
    private int _sidebarInset,_sidebarFullWidth;
    private double _sidebarReveal;
    private Control? _movingTrafficHost;
    private readonly GlyphButton _sidebarGroup, _sidebarToggle, _sidebarMenuButton;
    internal event Action<Control>? SidebarMenuRequested;
    private bool _immersive;
    private int _windowControls;
    private bool RightTraffic => _windowControls != 0;
    private bool WindowsTraffic => _windowControls == 1;
    private int ClosedGroups => Px(RightTraffic ? 10 : 100);
    private int TrafficReserve => RightTraffic ? Px(3*TrafficPitch+14+6) : 0;
    internal void SetWindowControls(string? controls)
    {
        int mode=Math.Max(0,Array.IndexOf(BrowserPreferences.WindowControlChoices,controls));
        if(mode==_windowControls)return;
        _windowControls=mode;
        ReparentTraffic();
        if(_dockedSidebar is {} side) LayoutSidebarHeader(side.Header,EventArgs.Empty);
        SetFullscreenState(_immersive);
        Place();
    }
    private void ReparentTraffic()
    {
        foreach(var button in _traffic) {
            button.Parent=RightTraffic ? this : _movingTrafficHost ?? (Control?)_dockedSidebar?.Header ?? this;
            button.BringToFront();
        }
    }
    private readonly Form _window;
    private readonly PageRefraction _refraction = new();
    private readonly ToolbarShadowRenderer _shadow=new();
    internal void SetTestShadow(ToolbarShadowValues values) {
        if(_shadow.Values==values)return;
        _shadow.Set(values);Invalidate(true);
    }
    private ChromePalette _palette = ChromePalette.Default;
    private Rectangle? _startImage;
    private WebsiteChromeFrost? _websiteFrost;
    private Size _websiteFrostBand;
    internal void SetWebsiteFrost(WebsiteChromeFrost? frost,Size band)
    {
        if (_websiteFrost==frost && _websiteFrostBand==band) return;
        _websiteFrost=frost;
        _websiteFrostBand=band;
        Invalidate(true);
    }
    private HomeAppearance _appearance;
    private bool _matchPageEdge;
    private bool _websiteControls;
    private bool _startBoundary;
    internal bool SafariStartGlass {get;private set;}
    internal void SetStartBoundary(bool value){if(_startBoundary!=value){_startBoundary=value;Invalidate(true);}}
    internal ChromePalette Palette => SystemInformation.HighContrast ? ChromePalette.Default : _palette;
    internal void SetBackdrop(Rectangle? startImage, Color? site, HomeAppearance appearance = HomeAppearance.Pastel, bool website = false, bool matchPageEdge = false, string windowAppearance = "Automatic", int glassTint=AppearanceLook.DefaultTint,bool safariGlass=false,bool solidStart=false,Color? customChromeSample=null,bool exactWebsiteEdge=false)
    {
        var sample = startImage.HasValue ? (appearance == HomeAppearance.Custom ? customChromeSample ?? StartWallpaper.At(.5f,.05f,appearance) : appearance == HomeAppearance.Pink ? Color.FromArgb(246,213,230) : Color.FromArgb(203,221,214)) : site;
        var palette = solidStart ? ChromePalette.Matching(ThemeCrossfade.SettingsLight(windowAppearance)?StartWallpaper.PlainLight:StartWallpaper.SolidStartChrome) :
            exactWebsiteEdge && sample is {} measured ? ChromePalette.Matching(measured) : ChromePalette.Window(sample,website,matchPageEdge,windowAppearance,glassTint);
        if(safariGlass && !SystemInformation.HighContrast)
            palette=appearance==HomeAppearance.Pink
                ? new ChromePalette(Color.FromArgb(242,233,231),Color.FromArgb(255,249,247),
                    Color.FromArgb(34,30,30),Color.FromArgb(91,75,76),true)
                : LiquidMaterial.NeutralStartPalette(palette);
        matchPageEdge|=solidStart;
        if (_startImage == startImage && _palette == palette && _appearance == appearance && _matchPageEdge==matchPageEdge && SafariStartGlass==safariGlass && _websiteControls==(website||solidStart)) return;
        bool layoutChanged=_websiteControls!=(website||solidStart);
        _websiteControls=website||solidStart;
        SafariStartGlass=safariGlass;
        _appearance = appearance;
        _matchPageEdge=matchPageEdge;
        _startImage = startImage;
        _palette = palette;
        _address.BackColor = LiquidMaterial.FieldFace(palette);
        _address.ForeColor = palette.Ink;
        if(layoutChanged)Place();
        Invalidate(true);
    }
    private const float ControlScale = 1.06f;
    private const int ToolbarHeight = 54, GroupHeight = 39, SlotWidth = 35, SidebarWidth = 76;
    private bool UsesSiteMaterial => _websiteControls && !SystemInformation.HighContrast;
    private int Px(int size) => LogicalToDeviceUnits(size);
    private int ControlPx(int size) => (int)Math.Round(Px(size) * ControlScale);

    internal SafariToolbar(Form window, TextBox address, Action sidebar, Action back, Action forward, Action reload, Action open, Action overview, Action share, Action fullscreen, Action minimize, Action<Control>? showDownloads=null)
    {
        _window = window;
        _address = address;
        Dock = DockStyle.Top;
        Height = Px(ToolbarHeight);
        SetStyle(ControlStyles.Opaque | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        DoubleBuffered = true;
        BackColor = Frame;
        AccessibleName = "Browser toolbar";

        GlyphButton AddTo(List<GlyphButton> list, string id, string name, Action action, bool pressAction = false)
        {
            var button = new GlyphButton(id, name, action, pressAction);
            list.Add(button);
            Controls.Add(button);
            _tips.SetToolTip(button, name);
            button.MouseUp+=(_,e)=>{if(e.Button==MouseButtons.Right)ShowCustomizationMenu(button.PointToScreen(e.Location));};
            return button;
        }
        AddTo(_traffic, "close", "Close window", window.Close, pressAction:true);
        _yellow = AddTo(_traffic, "min", "Minimize window", minimize, pressAction:true);
        _green = AddTo(_traffic, "max", "Enter full screen", () => { if ((ModifierKeys & Keys.Alt) != 0 || (WindowsTraffic && !_immersive)) ToggleMaximize(); else fullscreen(); }, pressAction:true);
        foreach (var button in _traffic) {
            button.TrafficOwner = this;
            button.MouseEnter += (_, _) => InvalidateTraffic();
            button.MouseLeave += (_, _) => InvalidateTraffic();
        }
        _window.Activated += WindowTrafficActivationChanged;
        _window.Deactivate += WindowTrafficActivationChanged;
        var sidekickButton=AddTo(_left, "sidebar-compact", "Show or hide Sidekick", sidebar);
        _tips.SetToolTip(sidekickButton,"Sidekick");
        _sidebarMenuButton = new GlyphButton("sidebar-chevron", "Sidekick menu", () => SidebarMenuRequested?.Invoke(_sidebarMenuButton!));
        Controls.Add(_sidebarMenuButton);
        _tips.SetToolTip(_sidebarMenuButton,"Sidekick menu");
        _sidebarMenuButton.MouseUp+=(_,e)=>{if(e.Button==MouseButtons.Right)ShowCustomizationMenu(_sidebarMenuButton.PointToScreen(e.Location));};
        _sidebarGroup = new GlyphButton("group", "Tab group actions", () => _dockedSidebar?.OpenGroupActions());
        _sidebarToggle = new GlyphButton("sidebar-compact", "Hide Sidekick", sidebar);
        _tips.SetToolTip(_sidebarGroup,"Tab group actions");
        _tips.SetToolTip(_sidebarToggle,"Sidekick");
        Back = AddTo(_left, "back", "Go back", back);
        Forward = AddTo(_left, "forward", "Go forward", forward);
        GlyphButton? download=null;
        download=AddTo(_right,"downloads","Downloads",()=>{ if(download is not null) showDownloads?.Invoke(download); });
        AddTo(_right, "share", "Share: copy page link", share).Visible=false;
        AddTo(_right, "plus", "New tab", open);
        AddTo(_right, "tabs", "Tab overview", overview);

        _field = new GlassField { BackColor = Glass, AccessibleName = "Smart Search field", TabStop = true, IsEditing=()=>_address.Focused };
        Controls.Add(_field);
        _address.Dock = DockStyle.None;
        _address.Margin = Padding.Empty;
        _address.BackColor = Glass;
        _address.ForeColor = TextInk;
        _address.Font = new Font("Segoe UI Semibold", 9.5F);
        _address.TextAlign = HorizontalAlignment.Left;
        _address.AccessibleName = "Search or enter website address";
        _address.TabStop = false;
        _search = new GlyphButton("search", "Focus address bar", () => {
            if(_pageAvailable)PageMenuRequested?.Invoke();
            else FocusAddress(selectAll:true);
        });
        _search.TabStop = false;
        _reload = new GlyphButton("reload", "Reload page", reload);
        _mediaPip=new GlyphButton("pip","Picture in Picture",()=>PictureInPictureRequested?.Invoke()){TabStop=false,Visible=false};
        _tips.SetToolTip(_mediaPip,"Picture in Picture · Shift-click for Scarfari player");
        _tips.SetToolTip(_reload, "Reload page");
        _search.TabIndex = 0;
        _address.TabIndex = 1;
        _reload.TabIndex = 2;
        _field.Controls.Add(_search);
        _field.Controls.Add(_address);
        _field.Controls.Add(_reload);
        _field.Controls.Add(_mediaPip);
        AddressDrop.Install(_field,address=>AddressDropped?.Invoke(address));
        AddressDrop.Install(_address,address=>AddressDropped?.Invoke(address));
        _address.Visible = false;
        _field.IdleMessage = () => _address.Visible || _address.Focused ? null : IdleAddressText();
        _field.FocusFrame=PlaceAddressContents;
        _field.Font = _address.Font;
        _field.GotFocus += (_, _) => FocusAddress(selectAll: true);
        _field.MouseDown += (_, _) => FocusAddress(selectAll: true);
        _address.TextChanged += (_, _) => {if(!_address.Focused)PlaceAddressContents();_field.Invalidate();};
        _address.VisibleChanged += (_, _) => _field.Invalidate(true);
        _address.GotFocus += (_, _) => _field.AnimateFocus(true);
        _address.LostFocus += (_, _) => {
            if (!_field.IsHandleCreated || _field.IsDisposed) return;
            _field.Invalidate(true);
            _field.BeginInvoke((Action)(() => {
                if (_field.IsDisposed || _address.IsDisposed || _address.Focused) return;
                _address.Visible = false;
                _field.AnimateFocus(false);
            }));
        };
        SizeChanged += (_, _) => Place();
        DpiChangedAfterParent += (_, _) => { Height = Px(ToolbarHeight); Place(); };
        Place();
    }
    private readonly ToolTip _tips = new() { InitialDelay = 550 };
    private void ToggleMaximize()
    {
        if (!_window.IsHandleCreated || _window.IsDisposed) return;
        // Let the button finish its click before resizing the HWND tree.
        // Routing through the native system command never invokes a page action.
        _window.BeginInvoke((Action)(() => {
            if (!_window.IsHandleCreated || _window.IsDisposed) return;
            IntPtr h = _window.Handle;
            bool wasMaximized = IsZoomed(h);
            SendMessage(h, 0x0112, new IntPtr(wasMaximized ? 0xF120 : 0xF030), IntPtr.Zero);
            if (IsZoomed(h) == wasMaximized)
                ShowWindow(h, wasMaximized ? 9 : 3);
        }));
    }
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window,int showCommand);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wparam, IntPtr lparam);

    private void Place()
    {
        if (_field is null || _search is null || _reload is null || Width <= 0) return;
        int touch = ControlPx(SlotWidth), h = ControlPx(GroupHeight), y = (Height - h) / 2;
        if (_dockedSidebar is null || RightTraffic) PlaceTraffic();
        int groups = ClosedGroups, spacing = Px(4), sideWidth = ControlPx(SidebarWidth);
        _sidebarCapsule = new Rectangle(groups,y,sideWidth,h);
        int toggleWidth=ControlPx(43);
        _left[0].SetBounds(groups,y,toggleWidth,h);
        _sidebarMenuButton.SetBounds(groups+toggleWidth,y,sideWidth-toggleWidth,h);
        int closedNav=groups+sideWidth+spacing;
        int openedNav=Math.Max(Px(9),_sidebarFullWidth+Px(6));
        int navX=_dockedSidebar is null ? closedNav : (int)Math.Round(closedNav+(openedNav-closedNav)*_sidebarReveal);
        _nav = new Rectangle(navX,y,touch*2,h);
        for (int i=1; i<_left.Count; i++) _left[i].SetBounds(_nav.X+(i-1)*touch,y,touch,h);
        int visibleActions=_rightVisible.Count(v=>v);
        _actions = new Rectangle(Width-Px(8)-TrafficReserve-touch*visibleActions,y,touch*visibleActions,h);
        int slot=0;
        for(int i=0; i<_right.Count; i++) {
            _right[i].SetBounds(_rightVisible[i]?_actions.X+slot++*touch:-touch,y,touch,h);
        }
        var l = _nav.Right + Px(8);
        var r = _actions.Left - Px(8);
        var center = _sidebarInset+(Width-_sidebarInset)/2;
        var symmetrical = 2 * Math.Min(center-l, r-center);
        var size = Math.Max(Px(90), Math.Min(ControlPx(650), Math.Max(ControlPx(200), (int)Math.Round(Width*(_websiteControls?.405:.42*ControlScale)))));
        size = Math.Min(size, Math.Max(Px(90), symmetrical));
        size = Math.Min(size,Math.Max(1,r-l));
        var x = Math.Clamp(center-size/2,l,Math.Max(l,r-size));
        _field.SetBounds(x,y,size,h);
        _reload.SetBounds(size-touch-Px(2),Px(3),touch,h-Px(6));
        PlaceAddressContents();

        _field.Invalidate(true);
        Invalidate();
    }
    // Safarium reference: the magnifier and label travel together from the
    // center to the leading edge while the capsule itself stays stationary.
    private string IdleAddressText()=>_address.TextLength==0?_address.PlaceholderText:_address.Text;
    private int _addressIdleLeft;
    private void PlaceAddressContents()
    {
        if(_field is null || _search is null || _reload is null || _field.Width<1)return;
        int touch=ControlPx(SlotWidth),h=_field.Height,size=_field.Width;
        int inset=touch+(_mediaAvailable?touch:0)+Px(2);
        int right=Math.Max(inset+12,_reload.Left);
        if(!_address.Focused || _field.FocusPhase<=0){
            int textWidth=Math.Min(Math.Max(0,right-inset),
                TextRenderer.MeasureText(IdleAddressText(),_address.Font,Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width);
            _addressIdleLeft=Math.Clamp((size-textWidth)/2+(_pageAvailable?0:Px(6)),inset,Math.Max(inset,right-12));
        }
        int left=(int)Math.Round(_addressIdleLeft+(inset-_addressIdleLeft)*_field.FocusPhase);
        left=Math.Clamp(left,inset,Math.Max(inset,right-12));
        // Only the Start Page magnifier travels. The real page-menu button
        // remains fixed and usable on websites.
        int iconLeft=_pageAvailable?Px(2):Math.Max(Px(2),left-touch);
        _search.SetBounds(iconLeft,Px(3),touch,Math.Max(1,h-Px(6)));
        if(_mediaAvailable)_mediaPip.SetBounds(iconLeft+touch,Px(3),touch,Math.Max(1,h-Px(6)));
        _field.LabelInset=inset;
        _field.LabelLeft=left;
        int textHeight=_address.PreferredHeight;
        _address.SetBounds(left,(h-textHeight)/2,Math.Max(12,right-left),textHeight);
        _field.Invalidate(true);
    }
    internal void ConfigureCustomization(Action customize,Action downloads)
    {
        if (_customizationMenu is not null) return;
        var menu=new ScarfariContextMenu(()=>Palette) { AccessibleName="Toolbar actions",ShowImageMargin=false };
        menu.Items.Add("Customize Toolbar...",null,(_,_)=>customize());
        menu.Items.Add("Show Downloads",null,(_,_)=>downloads());
        _customizationMenu=menu;
    }

    internal void ShowCustomizationMenu(Point screen)
    {
        if(_customizationMenu is not {Visible:false} menu || IsDisposed || Disposing) return;
        menu.Show(this,PointToClient(screen));
    }

    internal void ApplyCustomization(ToolbarChoices preferences,bool hasDownloads)
    {
        bool[] visible=[preferences.AlwaysShowDownloads||hasDownloads,preferences.Share,preferences.NewTab,preferences.AllTabs];
        if(visible.SequenceEqual(_rightVisible))return;
        SuspendLayout();
        try{
            for(int i=0;i<visible.Length;i++){
                _rightVisible[i]=visible[i];
                _right[i].Visible=visible[i];
            }
            Place();
        } finally { ResumeLayout(true); }
        Invalidate(true);
    }

    internal void SetDownloadIconProgress(DownloadIconState state)=>_right[0].SetDownloadProgress(state);
    internal void AnimateDownloadIcon(bool saved)=>_right[0].AnimateDownload(saved);
    internal void SetDownloadUnread(int count){
        _right[0].SetUnread(count);
        _tips.SetToolTip(_right[0],count>0?$"Downloads ({count} new { (count==1?"file":"files") })":"Downloads");
    }

    internal Rectangle DownloadAnchor => _rightVisible[0] && _right[0].Visible
        ? _right[0].RectangleToScreen(_right[0].ClientRectangle)
        : RectangleToScreen(new Rectangle(Math.Max(0,Width-Px(43)),0,Px(34),Height));

    internal bool CheckCustomizationForFixture()
    {
        try {
            ApplyCustomization(ToolbarChoices.Defaults,false);
            if(_right[1].Visible || new BrowserPreferences().ToolbarChoices.Share || _actions.Width!=3*ControlPx(SlotWidth))return false;
            ApplyCustomization(new(false,true,true,true),false);
            if(!_right[1].Visible)return false;
            var savedChoice=new BrowserPreferences();
            savedChoice.StoreToolbarChoices(new(true,true,true,true));
            string json=System.Text.Json.JsonSerializer.Serialize(savedChoice);
            if(System.Text.Json.JsonSerializer.Deserialize<BrowserPreferences>(json)?.ToolbarChoices.Share!=true)return false;
            int empty= _actions.Width;
            if(_right[0].Visible || empty!=3*ControlPx(SlotWidth))return false;
            ApplyCustomization(new(false,true,true,true),true);
            if(!_right[0].Visible || _actions.Width!=4*ControlPx(SlotWidth))return false;
            ApplyCustomization(new(true,false,false,false),false);
            if(!_right[0].Visible || _right.Skip(1).Any(x=>x.Visible) || _actions.Width!=ControlPx(SlotWidth))return false;
            ApplyCustomization(new(false,false,false,false),false);
            return _actions.Width==0 && _right.All(x=>!x.Visible) && DownloadAnchor.Width>0;
        } finally { ApplyCustomization(ToolbarChoices.Defaults,false); }
    }

    private const int TrafficPitch=24, TrafficHitHeight=36;
    private bool TrafficGroupHovered => _traffic.Any(button => !button.IsDisposed && button.IsHandleCreated && button.Visible &&
        button.ClientRectangle.Contains(button.PointToClient(Control.MousePosition)));
    private void InvalidateTraffic()
    {
        foreach (var button in _traffic)
            if (!button.IsDisposed) button.Invalidate();
    }
    private void WindowTrafficActivationChanged(object? sender, EventArgs e) => InvalidateTraffic();
    private void PlaceTraffic()
    {
        int start=RightTraffic ? Width-Px(14+3*TrafficPitch) : Px(14);
        for (int i=0; i<_traffic.Count; i++) {
            int slot=WindowsTraffic ? 2-i : i;
            // Windows order is minimize, maximize, close, using existing actions.
            if(WindowsTraffic) slot=i==0?2:i-1;
            _traffic[i].SetBounds(start+slot*Px(TrafficPitch), (Height-Px(TrafficHitHeight))/2, Px(TrafficPitch), Px(TrafficHitHeight));
        }
    }
    internal void DockInSidebar(Sidechick? sidebar)
    {
        if (_dockedSidebar==sidebar) return;
        if (_dockedSidebar is { } old){
            old.Header.SizeChanged-=LayoutSidebarHeader;
            old.HeaderControlsPaint=null;
            old.HeaderControlsBounds=Rectangle.Empty;
            old.Header.Invalidate();
        }
        _dockedSidebar=sidebar;
        ReparentTraffic();
        _sidebarGroup.Parent=sidebar?.Header;
        _sidebarToggle.Parent=sidebar?.Header;
        _left[0].Visible=sidebar is null;
        _sidebarMenuButton.Visible=sidebar is null;
        if (sidebar is not null) {
            sidebar.HeaderControlsPaint=PaintSidebarHeaderControls;
            sidebar.Header.SizeChanged+=LayoutSidebarHeader;
            LayoutSidebarHeader(sidebar.Header,EventArgs.Empty);
        }
        Place();
    }

    internal void SetSidebarInset(int inset,int fullWidth,double reveal)
    {
        if (_sidebarInset==inset && _sidebarFullWidth==fullWidth && _sidebarReveal==reveal) return;
        _sidebarInset=inset;
        _sidebarFullWidth=fullWidth;
        _sidebarReveal=reveal;
        Place();
    }
    internal IEnumerable<Control> SidebarTrafficControls=>_traffic;
    internal void SetMovingTrafficHost(Control? host)
    {
        if(_movingTrafficHost==host)return;
        _movingTrafficHost=host;
        ReparentTraffic();
        PlaceTraffic();
        InvalidateTraffic();
    }
    internal void RefreshMovingTraffic()
    {
        if(_movingTrafficHost is null || RightTraffic)return;
        // BringToFront in list order leaves the last button at index zero.
        // Most slide frames only need fresh pixels, not three HWND reorders.
        var controls=_movingTrafficHost.Controls;
        for(int i=0;i<_traffic.Count;i++){
            if(controls.GetChildIndex(_traffic[i],false)==_traffic.Count-1-i)continue;
            foreach(var button in _traffic)button.BringToFront();
            break;
        }
        InvalidateTraffic();
    }
    private void PaintMovingTrafficChrome(Graphics g,Rectangle buttonBounds)
    {
        var clip=g.Save();
        g.SetClip(buttonBounds,CombineMode.Intersect);
        PaintChrome(g);
        if(_dockedSidebar is { Visible:true } sidebar) {
            var side=Rectangle.Intersect(sidebar.Bounds,buttonBounds);
            if(side.Width>0 && side.Height>0) {
                g.SetClip(side,CombineMode.Intersect);
                sidebar.PaintHeaderAt(g,new Point(-sidebar.Left,-sidebar.Top),buttonBounds);
            }
        }
        g.Restore(clip);
    }
    internal bool CheckMovingSidebarChrome(Control owner)
    {
        int closed=ClosedGroups+ControlPx(SidebarWidth)+Px(4);
        int opened=Math.Max(Px(9),_sidebarFullWidth+Px(6));
        Control trafficHost=RightTraffic ? this : owner;
        int trafficStart=RightTraffic ? Width-Px(14+3*TrafficPitch) : Px(14);
        return _movingTrafficHost==owner && _traffic.Select((button,i)=>
            button.Visible && button.Parent==trafficHost &&
            button.Left==trafficStart+(WindowsTraffic ? (i==0?2:i-1) : i)*Px(TrafficPitch)).All(x=>x) &&
            Math.Abs(_nav.Left-(closed+(opened-closed)*_sidebarReveal))<=1;
    }
    private void LayoutSidebarHeader(object? sender,EventArgs e)
    {
        if (sender is not Control header || header.Width<1) return;
        PlaceTraffic();
        // Reference spacing: equal 34-DIP glass buttons, 3-DIP gap,
        // and a little more breathing room at the sidebar's right edge.
        int h=Px(33), y=(Height-h)/2;
        int right=Px(14),gap=Px(3);
        int trafficEnd=RightTraffic ? Px(14) : _traffic[^1].Right;
        int available=Math.Max(2,header.Width-right-trafficEnd-Px(5)-gap);
        int slot=Math.Max(1,Math.Min(Px(34),available/2));
        int toggleX=header.Width-right-slot;
        int groupX=toggleX-gap-slot;
        _sidebarGroup.SetBounds(groupX,y,slot,h);
        _sidebarToggle.SetBounds(toggleX,y,slot,h);
        if(_dockedSidebar is {} side){
            side.HeaderControlsBounds=Rectangle.Union(_sidebarGroup.Bounds,_sidebarToggle.Bounds);
            header.Invalidate(true);
        }
    }
    private void PaintSidebarHeaderControls(Graphics g)
    {
        if(_dockedSidebar is not {} sidebar || sidebar.HeaderControlsBounds is not {Width:>5,Height:>5} bounds)return;
        var colors=sidebar.Palette;
        // One outline, one V4 glass face and one shadow, spanning both
        // independent hit targets and the small inter-button gap.
        _shadow.Paint(g,Rectangle.Inflate(bounds,-1,-2),DeviceDpi);
        PaintLens(g,bounds,palette:colors,siteMaterial:true,cleanEdge:true,mirrorLower:true);
        using var seam=new Pen(SystemInformation.HighContrast?SystemColors.WindowText:Color.FromArgb(18,colors.Ink));
        int center=bounds.Left+bounds.Width/2;
        g.DrawLine(seam,center,bounds.Top+Px(7),center,bounds.Bottom-Px(7));
    }
    internal bool CheckDockedSidebar(Sidechick sidebar) => _dockedSidebar==sidebar &&
        _traffic.All(b=>b.Parent==(RightTraffic ? (Control)this : sidebar.Header) && b.Visible) && _sidebarGroup.Parent==sidebar.Header &&
        _sidebarToggle.Parent==sidebar.Header && !_left[0].Visible && !_sidebarMenuButton.Visible &&
        _sidebarGroup.Width==_sidebarToggle.Width &&
        _sidebarToggle.Left-_sidebarGroup.Right==Px(3) &&
        _sidebarToggle.Right==sidebar.Header.Width-Px(14) &&
        sidebar.HeaderControlsPaint!=null &&
        sidebar.HeaderControlsBounds==Rectangle.Union(_sidebarGroup.Bounds,_sidebarToggle.Bounds);

    internal void FocusAddress(bool selectAll)
    {
        if (IsDisposed) return;
        _address.Visible = true;
        _address.Focus();
        if (selectAll) _address.SelectAll();
        _field.Invalidate(true);
    }
    internal bool IsWindowCaption(Point local)
    {
        if (_field is null || !ClientRectangle.Contains(local) || _field.Bounds.Contains(local))
            return false;
        foreach (var button in _traffic)
            if (button.Parent==this && button.Visible && button.Bounds.Contains(local)) return false;
        foreach (var button in _left)
            if (button.Parent==this && button.Visible && button.Bounds.Contains(local)) return false;
        if(_sidebarMenuButton.Visible && _sidebarMenuButton.Bounds.Contains(local)) return false;
        foreach (var button in _right)
            if (button.Parent==this && button.Visible && button.Bounds.Contains(local)) return false;
        return true;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WindowChrome.HitTestMessage &&
            IsWindowCaption(PointToClient(WindowChrome.ScreenPoint(m.LParam)))) {
            m.Result=new IntPtr(-1); // HTTRANSPARENT to the parent in this UI thread.
            return;
        }
        base.WndProc(ref m);
    }

    internal void ClickPlusForSmoke() => _right[2].ClickPointerForSmoke();
    internal bool CheckSidekickTooltip() => _tips.GetToolTip(_left[0])=="Sidekick" &&
        _tips.GetToolTip(_sidebarToggle)=="Sidekick" && _tips.GetToolTip(_sidebarMenuButton)=="Sidekick menu";
    internal void ClickSidebarMenuForFixture() => _sidebarMenuButton.ClickPointerForSmoke();
    internal void ClickPageMenuForFixture() => _search.ClickPointerForSmoke();
    internal void ClickSidebarForSmoke() => (_dockedSidebar is null ? _left[0] : _sidebarToggle).ClickPointerForSmoke();
    internal void ClickOverviewForSmoke() => _right[3].ClickPointerForSmoke();
    internal void ClickGreenForSmoke() => _green.PressForSmoke();
    internal void ClickYellowForSmoke() => _yellow.PressForSmoke();
    internal void SetFullscreenState(bool full)
    {
        _immersive = full;
        var name = full ? "Exit full screen" : WindowsTraffic ? "Maximize or restore window" : "Enter full screen";
        _green.AccessibleName = name;
        _tips.SetToolTip(_green, name);
        InvalidateTraffic();
    }

    internal bool HasChromaticRefraction => _refraction.HasChromaticSource;
    internal bool UsesStartPageBackdrop => _refraction.UsesStartPageBackdrop;
    internal bool RefreshRefraction(IntPtr view, Control? host, bool suspended, bool isStartPage = false)
    {
        if (IsDisposed || Disposing) return false;
        bool sample = !suspended && isStartPage && IsHandleCreated &&
            host is { IsDisposed: false, Disposing: false, IsHandleCreated: true };
        int left = sample ? PointToClient(host!.PointToScreen(Point.Empty)).X : 0;
        if (_refraction.Refresh(left, sample ? host!.Width : 0, !sample, isStartPage, _appearance)) Invalidate(true);
        return _refraction.HasSource;
    }

    internal static bool CheckRefractionWithDisposedHost(SafariToolbar toolbar)
    {
        using var host = new Panel();
        _ = host.Handle;
        host.Dispose();
        return !toolbar.RefreshRefraction(IntPtr.Zero, host, false, isStartPage: true);
    }

    internal void SetPageState(double progress, bool shareable,bool waitingForPage=false)
    {
        _right[1].Enabled = shareable;
        if(_pageAvailable!=shareable) {
            _pageAvailable=shareable;
            _search.SetGlyph(shareable?"page":"search",shareable?"Page Menu":"Focus address bar");
            _tips.SetToolTip(_search,_search.AccessibleName);
            PlaceAddressContents();
        }
        bool measured = double.IsFinite(progress) && progress > 0 && progress < 1;
        bool loading = measured || waitingForPage;
        if (loading != IsLoading) {
            IsLoading = loading;
            _reload.SetGlyph(loading ? "stop" : "reload", loading ? "Stop loading" : "Reload page");
            _tips.SetToolTip(_reload, _reload.AccessibleName);
        }
        ((GlassField)_field).SetProgress(measured ? progress : 0);
    }

    internal bool CheckWindowControlLayoutForFixture(int mode,Sidechick? sidebar)
    {
        // Check actual live child geometry and caption routing, not a duplicate layout formula.
        int old=_windowControls;
        if(old!=mode) return false;
        var order=_traffic.OrderBy(b=>b.Left).ToArray();
        var expected=mode==1 ? new[]{_traffic[1],_traffic[2],_traffic[0]} : _traffic.ToArray();
        Control owner=mode!=0 || sidebar is null ? this : sidebar.Header;
        return order.SequenceEqual(expected) &&
            order.All(b=>b.Parent==owner && b.Visible && b.Left>=0 && b.Right<=owner.ClientSize.Width &&
                b.Height==Px(TrafficHitHeight) && b.Width==Px(TrafficPitch)) &&
            order.Zip(order.Skip(1)).All(x=>x.First.Right==x.Second.Left) &&
            (mode==0 || order[0].Left>=_actions.Right) &&
            (owner!=this || order.All(b=>!IsWindowCaption(new Point(b.Left+b.Width/2,b.Top+b.Height/2)))) &&
            (sidebar is null || CheckDockedSidebar(sidebar));
    }

    internal bool LayoutPasses()
    {
        Place();
        return Math.Abs(_field.Left+_field.Width/2-Width/2)<=2 &&
               _field.Left>_nav.Right && _field.Right<_actions.Left &&
               _address.Left>=_search.Right-2 && _address.Right<=_reload.Left+2 &&
               _field.Height == ControlPx(GroupHeight) && _sidebarCapsule.Width == ControlPx(SidebarWidth) &&
               Rectangle.Union(_left[0].Bounds,_sidebarMenuButton.Bounds)==_sidebarCapsule &&
               _left[0].Right==_sidebarMenuButton.Left && _sidebarMenuButton.Width>=Px(28) &&
               _right.All(button => button.Width == ControlPx(SlotWidth) && button.Height == _field.Height) &&
               _traffic.All(button => button.Width == Px(TrafficPitch) && button.Height == Px(TrafficHitHeight)) &&
               _traffic.OrderBy(b=>b.Left).Zip(_traffic.OrderBy(b=>b.Left).Skip(1)).All(pair => pair.Second.Left-pair.First.Left==Px(TrafficPitch)) &&
               (!RightTraffic || (_traffic.All(b=>b.Parent==this && b.Left>=_actions.Right && b.Right<=Width))) &&
               GlyphButton.CheckTrafficPainting();
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e) => PaintChrome(e.Graphics);
    protected override void OnInvalidated(InvalidateEventArgs e)
    {
        _field?.InvalidateSurface();
        base.OnInvalidated(e);
    }

    private void PaintChrome(Graphics g)
    {
        g.SmoothingMode=SmoothingMode.None;
        var rect = new Rectangle(0, 0, Math.Max(1, Width), Math.Max(1, Height));
        var palette = Palette;
        if (_startImage is { } image && !SystemInformation.HighContrast)
            StartWallpaper.PaintToolbar(g,image,rect,_appearance,palette,bottomEdge:_startBoundary&&!SafariStartGlass,safariGlass:SafariStartGlass);
        else if (_websiteFrost is { } website && !SystemInformation.HighContrast)
            website.Paint(g,rect,Location,_websiteFrostBand,palette);
        else {
            using var bg = new SolidBrush(palette.Frame);
            g.FillRectangle(bg,rect);
        }
        if(_shadow.Enabled) {
            // Paint shadows behind the actual chrome, once per cached mask.
            if(_left.Count>0 && _dockedSidebar is null)_shadow.Paint(g,Rectangle.Inflate(_sidebarCapsule,-1,-2),DeviceDpi);
            _shadow.Paint(g,Rectangle.Inflate(_nav,-1,-2),DeviceDpi);
            _shadow.Paint(g,Rectangle.Inflate(_actions,-1,-2),DeviceDpi);
            _shadow.Paint(g,Rectangle.Inflate(_field.Bounds,-1,-2),DeviceDpi);
            if(!WindowsTraffic && (_dockedSidebar is null || RightTraffic) && _movingTrafficHost is null)
                foreach(var button in _traffic)if(button.Visible) {
                    float d=15.5f*DeviceDpi/96f;
                    var b=button.Bounds;
                    _shadow.Paint(g,new RectangleF(b.X+(b.Width-d)/2,b.Y+(b.Height-d)/2,d,d),DeviceDpi);
                }
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        // A glyph or the address box asks us for a small patch of its
        // background; do not build off-clip refraction textures for it.
        var clip=g.VisibleClipBounds;
        bool Overlaps(Rectangle bounds) => StartWallpaper.FullRasterTimingBaseline ||
            clip.IntersectsWith(Rectangle.Inflate(bounds,3,3));
        if (_left.Count > 0 && _dockedSidebar is null && Overlaps(_sidebarCapsule))
            PaintLens(g, _sidebarCapsule, optics: _refraction.Texture(_sidebarCapsule), palette: palette,safariGlass:SafariStartGlass,siteMaterial:UsesSiteMaterial,mirrorLower:true);
        if (Overlaps(_nav)) PaintLens(g, _nav, optics: _refraction.Texture(_nav), palette: palette,safariGlass:SafariStartGlass,cleanEdge:true,siteMaterial:UsesSiteMaterial,mirrorLower:true);
        if (Overlaps(_actions)) PaintLens(g, _actions, optics: _refraction.Texture(_actions), palette: palette,safariGlass:SafariStartGlass,siteMaterial:UsesSiteMaterial,mirrorLower:true);
        using var seam = new Pen(SystemInformation.HighContrast ? Edge : Color.FromArgb(UsesSiteMaterial ? 16 : 68,palette.Ink));
        // Short centered divider between the two navigation glyphs, matching
        // the marked reference without changing the capsule or hit targets.
        if (_dockedSidebar is null && _sidebarCapsule.Height>10) {
            int lineHeight=Px(16), startY=_sidebarCapsule.Top+(_sidebarCapsule.Height-lineHeight)/2;
            g.DrawLine(seam,_sidebarMenuButton.Left,startY,_sidebarMenuButton.Left,startY+lineHeight);
        }
        if (_nav.Height > 10) {
            int lineHeight=Math.Min(Px(16),Math.Max(1,_nav.Height-Px(8)));
            int startY=_nav.Top+(_nav.Height-lineHeight)/2;
            int centerX=_nav.Left+_nav.Width/2;
            g.DrawLine(seam,centerX,startY,centerX,startY+lineHeight);
        }
    }

    // Tint and refracted color share one antialiased silhouette, with one final edge.
    // Repainting a glyph samples exactly this surface rather than another control face.
    private static void PaintLens(Graphics g, Rectangle bounds, bool focused = false, Bitmap? optics = null, ChromePalette? palette = null,float phase=1,bool safariGlass=false,bool cleanEdge=false,bool siteMaterial=false,bool mirrorLower=false)
    {
        if (bounds.Width < 3 || bounds.Height < 3) return;
        if(mirrorLower && !siteMaterial && !focused && !SystemInformation.HighContrast) {
            // The Start Page has its own material. Reflect the lower half of
            // the actual glass layer, including its rim, not the wallpaper
            // or the text. Draw the original lower half unmodified.
            using var layer=new Bitmap(bounds.Width,bounds.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using(var lg=Graphics.FromImage(layer)) {
                lg.SmoothingMode=SmoothingMode.AntiAlias;
                PaintLens(lg,new Rectangle(Point.Empty,layer.Size),focused,optics,palette,phase,safariGlass,cleanEdge,siteMaterial,mirrorLower:false);
            }
            int mid=bounds.Height/2;
            // Bright glass mirrors its lighter upper material; dark glass
            // retains the previously approved lower-edge appearance.
            if(palette?.Light==true)layer.RotateFlip(RotateFlipType.RotateNoneFlipY);
            var state=g.Save();
            g.SetClip(new Rectangle(bounds.X,bounds.Y+mid,bounds.Width,bounds.Height-mid),CombineMode.Intersect);
            g.DrawImageUnscaled(layer,bounds.Location);
            g.Restore(state);
            layer.RotateFlip(RotateFlipType.RotateNoneFlipY);
            state=g.Save();
            g.SetClip(new Rectangle(bounds.X,bounds.Y,bounds.Width,mid),CombineMode.Intersect);
            g.DrawImageUnscaled(layer,bounds.Location);
            g.Restore(state);
            PaintAddressSideRim(g,bounds,palette?.Light==true);
            return;
        }
        var outlineBounds = Rectangle.Inflate(bounds, -1, -2);
        using var silhouette = CapsulePath(outlineBounds);
        bool contrast = SystemInformation.HighContrast;
        var colors = palette ?? ChromePalette.Default;
        if (siteMaterial && !focused && !contrast) {
            WebsiteChromeFrost.PaintCapsule(g,silhouette,outlineBounds,colors,selected:false,mirrorLower:mirrorLower);
            if(mirrorLower)PaintAddressSideRim(g,bounds,palette?.Light==true);
            return;
        }
        if (optics is not null && !contrast && !focused && (!safariGlass || colors.Light)) {
            // Blend the softly refracted color into the tint before drawing the shape.
            // An inset refraction mask would produce a visible second contour.
            using var material = new Bitmap(optics.Width, optics.Height);
            using (var surface = Graphics.FromImage(material)) {
                var sample = new Rectangle(Point.Empty, material.Size);
                using Brush tint=safariGlass ? LiquidMaterial.StartGlassFace(sample,colors) : LiquidMaterial.CompactTint(sample,colors,false);
                surface.FillRectangle(tint,sample);
                surface.DrawImageUnscaled(optics, 0, 0);
            }
            using var brush = new TextureBrush(material, WrapMode.Clamp);
            using var map = new Matrix((float)outlineBounds.Width / material.Width, 0, 0,
                (float)outlineBounds.Height / material.Height, outlineBounds.X, outlineBounds.Y);
            brush.Transform = map;
            g.FillPath(brush, silhouette);
        } else {
            using Brush tint=safariGlass && !focused && !contrast ? LiquidMaterial.StartGlassFace(outlineBounds,colors) : LiquidMaterial.CompactTint(outlineBounds,colors,focused);
            g.FillPath(tint, silhouette);
        }
        if(safariGlass && !focused && !contrast) LiquidMaterial.StartGlassHighlight(g,silhouette,outlineBounds,colors);
        if(cleanEdge && !contrast){
            // Keep the rim fully inside the fill. Otherwise a stroke sits half
            // on the wallpaper and appears as a stray line under the pill.
            var rimBounds=RectangleF.Inflate(outlineBounds,-.9f,-.9f);
            using var rim=CapsulePath(rimBounds);
            LiquidMaterial.Rim(g,rim,rimBounds,colors,focused,phase,focusWidth:safariGlass?3.1f:2f,neutral:safariGlass);
        } else LiquidMaterial.Rim(g,silhouette,outlineBounds,colors,focused,phase,focusWidth:safariGlass?3.1f:2f,neutral:safariGlass);
    }

    // The reference has a dark, thin specular-occlusion line wrapping only
    // the rounded end caps. Fade it into the top/bottom rim without drawing
    // a second outline or reducing text contrast.
    private static void PaintAddressSideRim(Graphics g,Rectangle bounds,bool bright=false) =>
        PaintGlassEndCaps(g,Rectangle.Inflate(bounds,-1,-2),bright?.9f:1.25f,bright?78:183);
    internal static void PaintGlassEndCaps(Graphics g,RectangleF rim,float strokeWidth=1.25f,int shadowAlpha=183)
    {
        if(SystemInformation.HighContrast || rim.Width<8 || rim.Height<8)return;
        float cap=Math.Min(rim.Width,rim.Height);
        using var darkness=new LinearGradientBrush(rim,Color.FromArgb(0,Color.Black),Color.FromArgb(0,Color.Black),LinearGradientMode.Vertical);
        darkness.InterpolationColors=new ColorBlend {
            Colors=[Color.FromArgb(0,Color.Black),Color.FromArgb((int)(shadowAlpha*.56f),Color.Black),Color.FromArgb(shadowAlpha,Color.Black),Color.FromArgb((int)(shadowAlpha*.56f),Color.Black),Color.FromArgb(0,Color.Black)],
            Positions=[0f,.20f,.5f,.80f,1f]
        };
        using var pen=new Pen(darkness,strokeWidth);
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.DrawArc(pen,rim.Left,rim.Top,cap,cap,90,180);
        g.DrawArc(pen,rim.Right-cap,rim.Top,cap,cap,270,180);
        g.Restore(state);
    }

    internal Point[] DarkGlassSamplePoints() => [
        new Point(_nav.Left+_nav.Width*2/5,_nav.Top+_nav.Height/2+LogicalToDeviceUnits(8)),
        new Point(_actions.Left+_actions.Width/2,_actions.Top+_actions.Height/2+LogicalToDeviceUnits(8))
    ];

    private bool CheckAddressFocusGeometry()
    {
        if(_address.Focused || _field.Width<ControlPx(300))return true;
        bool page=_pageAvailable;
        double phase=_field.FocusPhase;
        try {
            _pageAvailable=false;
            _field.SetFocusPhaseForFixture(0);
            int center=_address.Left,iconCenter=_search.Left;
            _field.SetFocusPhaseForFixture(.5);
            int middle=_address.Left,iconMiddle=_search.Left;
            _field.SetFocusPhaseForFixture(1);
            int edge=_address.Left,iconEdge=_search.Left,edgeIconRight=_search.Right;
            _field.SetFocusPhaseForFixture(.5);
            if(_address.Left!=middle || _search.Left!=iconMiddle)return false;
            if(Environment.GetEnvironmentVariable("SCARFARI_QA_SEARCH_FOCUS") is {Length:>0} report) File.WriteAllText(report,$"field={_field.Width}, center={center}, middle={middle}, edge={edge}, icon={iconCenter}/{iconMiddle}/{iconEdge}, right={_address.Right}/{_reload.Left}, font={_address.Font.FontFamily.Name}");
            return center>=middle && middle>=edge && iconCenter>=iconMiddle && iconMiddle>=iconEdge &&
                (center-edge<3 || center>middle && middle>edge) &&
                edge>=edgeIconRight-2 && _address.Right<=_reload.Left+2 && _address.Font.FontFamily.Name.Contains("Semibold",StringComparison.OrdinalIgnoreCase);
        } finally {_pageAvailable=page;_field.SetFocusPhaseForFixture(phase);}
    }
    internal bool CheckAddressCapsuleForFixture()
    {
        if(SystemInformation.HighContrast)return true;
        if(!ToolbarShadowRenderer.Check() || !CheckAddressFocusGeometry())return false;
        var was=_field.IsEditing;
        try{
            foreach(bool light in new[]{false,true}){
                var shade=light?Color.FromArgb(244,244,244):Color.FromArgb(18,18,18);
                SetBackdrop(null,shade,website:true,matchPageEdge:true,exactWebsiteEdge:true);
                foreach(bool editing in new[]{true,false,true}){
                    _field.IsEditing=()=>editing;
                    using var all=new Bitmap(_field.Width,_field.Height);
                    using(var g=Graphics.FromImage(all))_field.PaintField(g);
                    if(!editing && Environment.GetEnvironmentVariable("SCARFARI_QA_ADDRESS_GLASS_DUMP") is {Length:>0} output) {
                        using var before=new Bitmap(all.Width,all.Height);
                        using(var g=Graphics.FromImage(before)){
                            g.Clear(Palette.Frame);
                            PaintLens(g,new Rectangle(Point.Empty,before.Size),false,palette:Palette,siteMaterial:true);
                        }
                        // Verify lower fill matches the original and upper fill mirrors it.
                        int x=all.Width/2;
                        for(int y=5;y<all.Height/2;y++){
                            var upper=all.GetPixel(x,y);var lower=all.GetPixel(x,all.Height-1-y);
                            var oldLower=before.GetPixel(x,all.Height-1-y);
                            if(Math.Abs(upper.R-lower.R)>2 || (!light && Math.Abs(lower.R-oldLower.R)>2))return false;
                        }
                        using var comparison=new Bitmap(all.Width,all.Height*2+6);
                        using(var g=Graphics.FromImage(comparison)){
                            g.Clear(Palette.Frame);
                            g.DrawImageUnscaled(before,0,0);
                            g.DrawImageUnscaled(all,0,all.Height+6);
                        }
                        comparison.Save(output+(light?".light.png":".dark.png"));
                    }
                    if(editing){
                        var expected=_address.BackColor.ToArgb();
                        var y=all.Height/2;
                        // The native editor is a rectangular HWND. Its whole text
                        // area and adjacent glyph background must have one color.
                        foreach(int x in new[]{_search.Left+_search.Width/2,_address.Left+1,
                            all.Width/2,_address.Right-2,_reload.Left+_reload.Width/2}){
                            if(all.GetPixel(x,y).ToArgb()!=expected)return false;
                        }
                        // The keyboard focus ring remains present on both the
                        // middle and the sides, outside the edit HWND.
                        var accent=LiquidMaterial.Accent(Palette.Light);
                        if(!Enumerable.Range(0,5).Any(top=>all.GetPixel(all.Width/2,top).ToArgb()==accent.ToArgb()))return false;
                    }
                    foreach(var glyph in new[]{_search,_reload}){
                        using var patch=new Bitmap(glyph.Width,glyph.Height);
                        using(var g=Graphics.FromImage(patch))_field.PaintField(g,glyph.Location);
                        foreach(int y in new[]{0,patch.Height/2,patch.Height-1})
                            foreach(int x in new[]{0,patch.Width/2,patch.Width-1})
                                if(patch.GetPixel(x,y).ToArgb()!=all.GetPixel(glyph.Left+x,glyph.Top+y).ToArgb())return false;
                    }
                }
            }
            using(var capTest=new Bitmap(120,40)){
                using(var g=Graphics.FromImage(capTest)){
                    g.Clear(Color.FromArgb(106,106,106));
                    PaintAddressSideRim(g,new Rectangle(0,0,120,40));
                }
                if(Enumerable.Range(0,4).Min(x=>capTest.GetPixel(x,20).R)>=80 || Enumerable.Range(116,4).Min(x=>capTest.GetPixel(x,20).R)>=80 ||
                   capTest.GetPixel(60,2).R!=106 || capTest.GetPixel(60,37).R!=106 ||
                   capTest.GetPixel(60,20).R!=106)return false;
            }
            // Test the Start Page capsule independently on a flat dark base:
            // preserve lower pixels and reflect them to the upper half.
            var area=new Rectangle(0,0,400,40);
            var startPalette=ChromePalette.Matching(Color.FromArgb(19,22,45));
            using var original=new Bitmap(area.Width,area.Height);
            using var mirrored=new Bitmap(area.Width,area.Height);
            foreach(var img in new[]{original,mirrored}) {
                using var g=Graphics.FromImage(img);
                g.Clear(startPalette.Frame);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                PaintLens(g,area,palette:startPalette,safariGlass:true,mirrorLower:img==mirrored);
            }
            static bool CloseColor(Color a,Color b)=>Math.Abs(a.R-b.R)<=2 && Math.Abs(a.G-b.G)<=2 && Math.Abs(a.B-b.B)<=2;
            for(int y=3;y<area.Height/2;y++) {
                int sy=area.Height-1-y;
                if(!CloseColor(mirrored.GetPixel(200,y),mirrored.GetPixel(200,sy)) ||
                   !CloseColor(mirrored.GetPixel(200,sy),original.GetPixel(200,sy)))return false;
            }
            if(Environment.GetEnvironmentVariable("SCARFARI_QA_ADDRESS_GLASS_DUMP") is {Length:>0} output2){
                using var comparison=new Bitmap(area.Width,area.Height*2+6);
                using(var g=Graphics.FromImage(comparison)){
                    g.Clear(startPalette.Frame);
                    g.DrawImageUnscaled(original,0,0);
                    g.DrawImageUnscaled(mirrored,0,area.Height+6);
                }
                comparison.Save(output2+".start.png");
            }
            return true;
        }finally{
            _field.IsEditing=was;
            _field.Invalidate(true);
        }
    }

    internal static bool CheckNavigationEdge()
    {
        if(SystemInformation.HighContrast)return true;
        using var image=new Bitmap(96,68);
        using var canvas=Graphics.FromImage(image);
        using var optics=new Bitmap(24,12);
        using(var sample=Graphics.FromImage(optics)) sample.Clear(Color.FromArgb(102,82,132,242));
        var background=Color.FromArgb(120,152,196);
        canvas.Clear(background);
        canvas.SmoothingMode=SmoothingMode.AntiAlias;
        var group=new Rectangle(10,10,72,36);
        var previous=LiquidMaterial.ChromaticStrength;
        try {
            LiquidMaterial.ChromaticStrength=100;
            PaintLens(canvas,group,optics:optics,palette:ChromePalette.Home,safariGlass:true,cleanEdge:true);
        } finally {LiquidMaterial.ChromaticStrength=previous;}
        int rgb=background.ToArgb();
        for(int x=group.Left;x<=group.Right;x++)
            if(image.GetPixel(x,group.Bottom-1).ToArgb()!=rgb || image.GetPixel(x,group.Bottom).ToArgb()!=rgb)return false;
        for(int y=group.Top;y<=group.Bottom;y++)
            if(image.GetPixel(group.Right,y).ToArgb()!=rgb)return false;
        return image.GetPixel(group.Left+group.Width/2,group.Top+group.Height/2).ToArgb()!=rgb;
    }

    private static GraphicsPath CapsulePath(RectangleF box)
    {
        float d = Math.Min(box.Height, box.Width);
        var path = new GraphicsPath();
        path.AddArc(box.Left, box.Top, d, d, 90, 180);
        path.AddArc(box.Right - d, box.Top, d, d, 270, 180);
        path.CloseFigure();
        return path;
    }

    private static void DrawCapsule(Graphics g, Rectangle rect, Brush fill, Pen? stroke)
    {
        if (rect.Width < 3 || rect.Height < 3) return;
        using var path = CapsulePath(Rectangle.Inflate(rect, -1, -1));
        g.FillPath(fill, path);
        if (stroke is not null) g.DrawPath(stroke, path);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) {
            _window.Activated -= WindowTrafficActivationChanged;
            _window.Deactivate -= WindowTrafficActivationChanged;
            _customizationMenu?.Dispose(); _tips.Dispose(); _refraction.Dispose(); _shadow.Dispose();
        }
        base.Dispose(disposing);
    }
    private sealed class GlassField : Panel
    {
        private Bitmap? _backing;
        private bool _dirty=true;
        private bool _backingFocused;
        private int _backingWallpaper;
        private double _progress;
        private long _focusStart;
        private double _focusFrom,_focusTarget,_focusVelocity,_focusVelocityFrom;
        internal double FocusPhase {get;private set;}
        [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal Action? FocusFrame {get;set;}
        [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal int LabelLeft {get;set;}
        private const double FocusDuration=180;
        private readonly AnimationPulse _focusMotion=new();
        [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal Func<string?>? IdleMessage { get; set; }
        [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal Func<bool>? IsEditing { get; set; }
        [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal int LabelInset { get; set; }
        public void SetProgress(double value)
        {
            if (Math.Abs(_progress - value) < .004) return;
            _progress = value;
            Invalidate(true);
        }
        public GlassField()
        {
            SetStyle(ControlStyles.Selectable | ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            DoubleBuffered = true;
            _focusMotion.Tick+=(_,_)=>AdvanceFocus();
        }
        private void AdvanceFocus()
        {
            double elapsed=GlassMotion.Elapsed(_focusStart);
            (FocusPhase,_focusVelocity)=GlassMotion.DampedSpring(_focusFrom,_focusTarget,_focusVelocityFrom,elapsed,FocusDuration);
            FocusPhase=Math.Clamp(FocusPhase,0,1);
            if(elapsed>=FocusDuration){FocusPhase=_focusTarget;_focusVelocity=0;_focusMotion.Stop();}
            FocusFrame?.Invoke();Invalidate(true);
        }
        internal void SetFocusPhaseForFixture(double phase){FocusPhase=phase;FocusFrame?.Invoke();}
        internal void AnimateFocus(bool editing)
        {
            double target=editing?1:0;
            if(_focusMotion.Enabled && target==_focusTarget)return;
            _focusFrom=FocusPhase;_focusTarget=target;_focusVelocityFrom=_focusVelocity;
            _focusStart=GlassMotion.Now;
            if(GlassMotion.Enabled && Math.Abs(FocusPhase-target)>.001)_focusMotion.Start();
            else { _focusMotion.Stop();FocusPhase=target;_focusVelocity=0; }
            FocusFrame?.Invoke();Invalidate(true);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){_focusMotion.Dispose();_backing?.Dispose();}
            base.Dispose(disposing);
        }
        internal void InvalidateSurface()=>_dirty=true;
        protected override void OnInvalidated(InvalidateEventArgs e)
        {
            InvalidateSurface();
            base.OnInvalidated(e);
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            PaintField(e.Graphics);
            PaintIdleLabel(e.Graphics);
        }

        private void PaintIdleLabel(Graphics g)
        {
            string? message=IdleMessage?.Invoke();
            if(string.IsNullOrEmpty(message))return;
            var label=new Rectangle(LabelLeft,3,Math.Max(0,Width-LabelInset-LabelLeft),Math.Max(0,Height-6));
            if(label.Width<1 || label.Height<1)return;
            var palette=(Parent as SafariToolbar)?.Palette ?? ChromePalette.Default;
            var color=SystemInformation.HighContrast?SystemColors.WindowText:
                ChromePalette.Mix(palette.Ink,palette.Face,palette.Light?.12f:.06f);
            // Keep text out of the reused premultiplied material. Rasterize
            // it once at device size with grayscale coverage instead of GDI
            // ClearType color fringing on a backing that is later composited.
            var state=g.Save();
            g.SetClip(label,CombineMode.Intersect);
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using var brush=new SolidBrush(color);
            using var format=new StringFormat {
                Alignment=StringAlignment.Near,LineAlignment=StringAlignment.Center,
                Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap
            };
            g.DrawString(message,Font,brush,label,format);
            g.Restore(state);
        }

        // Compose the capsule once in its owning coordinate space. Glyph HWNDs
        // copy their exact patch instead of independently reconstructing focused glass.
        internal void PaintField(Graphics g,Point offset=default)
        {
            if(Width<1 || Height<1)return;
            if (_backing?.Size!=ClientSize) {
                _backing?.Dispose();
                _backing=new Bitmap(Width,Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                _dirty=true;
            }
            bool focused=IsEditing?.Invoke()==true;
            int wallpaper=StartWallpaper.Revision;
            if(_dirty || _backingFocused!=focused || _backingWallpaper!=wallpaper) {
                using var canvas=Graphics.FromImage(_backing!);
                RenderField(canvas,focused);
                _backingFocused=focused;
                _backingWallpaper=wallpaper;
                _dirty=false;
            }
            g.DrawImageUnscaled(_backing!,-offset.X,-offset.Y);
        }

        private void RenderField(Graphics g,bool editing)
        {
            var owner=Parent as SafariToolbar;
            g.Clear(owner?.Palette.Frame ?? Frame);
            if (Parent is SafariToolbar toolbar) {
                var state = g.Save();
                g.TranslateTransform(-Left, -Top);
                toolbar.PaintChrome(g);
                g.Restore(state);
            } else {
                using var fill = new SolidBrush(Frame);
                g.FillRectangle(fill, ClientRectangle);
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var colors = (Parent as SafariToolbar)?.Palette ?? (Parent?.Parent as Sidechick)?.Palette ?? ChromePalette.Default;
            if(editing) {
                // The native edit HWND needs a solid background. Use that exact
                // color across the entire pill, not just the center rectangle.
                var bounds=Rectangle.Inflate(ClientRectangle,-2,-2);
                if(bounds.Width>3 && bounds.Height>3){
                    using var silhouette=CapsulePath(bounds);
                    using var face=new SolidBrush(LiquidMaterial.FieldFace(colors));
                    g.FillPath(face,silhouette);
                    float outer=owner?.SafariStartGlass==true?2.5f:2f;
                    float phase=_focusMotion.Enabled?(float)FocusPhase:1;
                    if(!SystemInformation.HighContrast && phase<1){
                        LiquidMaterial.Rim(g,silhouette,bounds,colors,neutral:true);
                        using var ring=new Pen(Color.FromArgb((int)Math.Round(255*phase),LiquidMaterial.Accent(colors.Light)),1.5f+(outer-1.5f)*phase);
                        g.DrawPath(ring,silhouette);
                    }else LiquidMaterial.Rim(g,silhouette,bounds,colors,focused:true,focusWidth:outer,neutral:true);
                }
            }else{
                PaintLens(g,ClientRectangle,false,owner?._refraction.Texture(Bounds),colors,
                    safariGlass:owner?.SafariStartGlass==true,siteMaterial:owner?.UsesSiteMaterial==true,mirrorLower:true);
                if(_focusMotion.Enabled && FocusPhase>0 && !SystemInformation.HighContrast){
                    var bounds=Rectangle.Inflate(ClientRectangle,-2,-2);
                    using var shape=CapsulePath(bounds);
                    using var ring=new Pen(Color.FromArgb((int)Math.Round(255*FocusPhase),LiquidMaterial.Accent(colors.Light)),2f);
                    g.DrawPath(ring,shape);
                }
            }
            if (_progress > 0) {
                int inset = Math.Max(12, Height / 2);
                using var line = new Pen(SystemInformation.HighContrast ? SystemColors.Highlight : LiquidMaterial.Accent(colors.Light), 1.5F);
                g.DrawLine(line, inset, Height-3, inset + (float)((Width-2*inset)*_progress), Height-3);
            }
        }
    }

    internal static Panel CreateDialogTrafficLights(Form window,string closeName,Action close)
    {
        var strip=new Panel{AccessibleName="Window controls",TabStop=false};
        GlyphButton[] buttons=[
            new("close",closeName,close,pressAction:true),
            new("min","Minimize window",()=>{},pressAction:true){Enabled=false},
            new("max","Enter full screen",()=>{},pressAction:true){Enabled=false}
        ];
        void Repaint(){if(!strip.IsDisposed)strip.Invalidate(true);}
        void Arrange(){
            int pitch=window.LogicalToDeviceUnits(TrafficPitch);
            for(int i=0;i<buttons.Length;i++)buttons[i].SetBounds(i*pitch,0,pitch,strip.Height);
        }
        foreach(var button in buttons){
            button.DialogTraffic=new(window,strip,()=>strip.ClientRectangle.Contains(strip.PointToClient(Control.MousePosition)));
            button.MouseEnter+=(_,_)=>Repaint();
            button.MouseLeave+=(_,_)=>Repaint();
        }
        strip.MouseEnter+=(_,_)=>Repaint();strip.MouseLeave+=(_,_)=>Repaint();
        strip.Controls.AddRange(buttons);
        strip.SizeChanged+=(_,_)=>Arrange();
        window.Activated+=(_,_)=>Repaint();window.Deactivate+=(_,_)=>Repaint();
        Arrange();
        return strip;
    }
    private sealed record DialogTrafficState(Form Owner,Panel Strip,Func<bool> Hover);

    private sealed class GlyphButton : Button
    {
        private string _glyph;
        private readonly Action _action;
        private readonly bool _pressAction;
        [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal SafariToolbar? TrafficOwner { get; set; }
        [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal DialogTrafficState? DialogTraffic {get;set;}
        private bool IsTrafficLight => TrafficOwner is not null || DialogTraffic is not null;
        private AnimationPulse? _downloadPulse;
        private DownloadIconState _downloadState;
        private long _downloadBegan,_downloadProgressBegan;
        private bool _downloadSaved;
        private int _downloadUnread;
        private float _downloadProgress,_downloadProgressFrom;
        private DownloadIconMotion.Frame _downloadFrame=DownloadIconMotion.Rest;

        private void TickDownload()
        {
            if(!Visible || IsDisposed || !GlassMotion.Enabled){
                _downloadFrame=DownloadIconMotion.Rest;_downloadBegan=_downloadProgressBegan=0;
                _downloadProgress=_downloadState.Fraction??0;
                _downloadPulse?.Stop();Invalidate();return;
            }
            if(_downloadBegan!=0){
                double elapsed=GlassMotion.Elapsed(_downloadBegan);
                _downloadFrame=DownloadIconMotion.At(elapsed,_downloadSaved,_downloadState.Active>0);
                if(elapsed>=(_downloadSaved?DownloadIconMotion.CompletionMs:DownloadIconMotion.ArrivalMs))_downloadBegan=0;
            }
            if(_downloadProgressBegan!=0){
                float t=GlassMotion.Progress(_downloadProgressBegan,DownloadIconMotion.ProgressMs);
                _downloadProgress=_downloadProgressFrom+((_downloadState.Fraction??0)-_downloadProgressFrom)*GlassMotion.EaseOut(t);
                if(t>=1)_downloadProgressBegan=0;
            }
            if(_downloadBegan==0&&_downloadProgressBegan==0)_downloadPulse?.Stop();
            Invalidate();
        }
        internal void SetDownloadProgress(DownloadIconState state)
        {
            if(_glyph!="downloads"||IsDisposed||state==_downloadState)return;
            var prior=_downloadState;_downloadState=state;
            if(_downloadPulse!=null&&GlassMotion.Enabled&&Visible&&prior.Active>0&&state.Active>0&&prior.Fraction.HasValue&&state.Fraction.HasValue){
                _downloadProgressFrom=_downloadProgress;_downloadProgressBegan=GlassMotion.Now;_downloadPulse.Start();
            }else{_downloadProgressBegan=0;_downloadProgress=state.Fraction??0;}
            Invalidate();
        }
        internal void SetUnread(int unread)
        {
            if(_glyph!="downloads"||IsDisposed)return;
            _downloadUnread=Math.Max(0,unread);
            AccessibleName=unread>0?$"Downloads, {unread} new {(unread==1?"file":"files")}":"Downloads";
            Invalidate();
        }
        internal void AnimateDownload(bool saved)
        {
            if(_downloadPulse is null||IsDisposed||!Visible||!GlassMotion.Enabled)return;
            _downloadSaved=saved;_downloadBegan=GlassMotion.Now;_downloadFrame=DownloadIconMotion.At(0,saved,_downloadState.Active>0);
            _downloadPulse.Start();Invalidate();
        }
        private readonly AnimationPulse _motion=new();
        private double _level, _start, _goal, _velocity;
        private long _began;
        private bool _hover, _down, _mouseClickArmed;
        private Point _pointer;
        public GlyphButton(string glyph,string name,Action action,bool pressAction=false)
        {
            _glyph=glyph;
            _action=action;
            _pressAction=pressAction;
            if(glyph=="downloads"){_downloadPulse=new AnimationPulse();_downloadPulse.Tick+=(_,_)=>TickDownload();}
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Frame;
            UseVisualStyleBackColor = false;
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            AccessibleName = name;
            AccessibleRole = AccessibleRole.PushButton;
            TabStop = true;
            Click += (_, _) => { if (Enabled) action(); };
            GotFocus += (_, _) => Invalidate();
            LostFocus += (_, _) => { _down = false; Target(); Invalidate(); };
            EnabledChanged += (_, _) => Invalidate();
            MouseEnter+=(_,_)=>{_hover=true;_pointer=PointToClient(MousePosition);Target();};
            MouseMove+=(_,e)=>{if(_pointer!=e.Location){_pointer=e.Location;if(_level>.01f) Invalidate();}};
            MouseLeave+=(_,_)=>{_hover=false;_down=false;Target();};
            MouseDown+=(_,e)=>{if(e.Button==MouseButtons.Left){_down=true;Target();}};
            MouseUp+=(_,_)=>{_down=false;Target();};
            MouseCaptureChanged+=(_,_)=>{if (!Capture) _mouseClickArmed=false; _down=false;Target();};
            _motion.Tick+=(_,_)=>{
                double elapsed=GlassMotion.Elapsed(_began);
                var (pos,_)=GlassMotion.DampedSpring(_start,_goal,_velocity,elapsed,GlassMotion.HoverMs);
                _level=pos;
                if(elapsed>=GlassMotion.HoverMs){_velocity=0;_level=_goal;_motion.Stop();}
                Invalidate();
            };
        }
        internal void SetGlyph(string glyph, string name)
        {
            _glyph = glyph;
            AccessibleName = name;
            Invalidate();
        }
        private void Target()
        {
            double goal=_down ? 2 : _hover ? 1 : 0;
            if(goal==_goal) return;
            if(_motion.Enabled){
                var (pos,vel)=GlassMotion.DampedSpring(_start,_goal,_velocity,GlassMotion.Elapsed(_began),GlassMotion.HoverMs);
                _start=pos;_velocity=vel;
            } else {
                _start=_level;_velocity=0;
            }
            _goal=goal;_began=GlassMotion.Now;
            if(!IsTrafficLight && GlassMotion.Enabled) _motion.Start();
            else {_motion.Stop();_velocity=0;_level=goal;Invalidate();}
        }
        private void RunWindowPress()
        {
            if (Enabled && !IsDisposed) _action();
        }

        internal void PressForSmoke() => RunWindowPress();
        internal void ClickPointerForSmoke()
        {
            var middle = new IntPtr((Height / 2 << 16) | (Width / 2));
            SendMessage(Handle, 0x0201, new IntPtr(1), middle);
            SendMessage(Handle, 0x0202, IntPtr.Zero, middle);
        }

        protected override void WndProc(ref Message m)
        {
            if (_pressAction) {
                switch (m.Msg) {
                    case 0x0201: // WM_LBUTTONDOWN
                        // Match Meridian's pointer-pressed window controls:
                        // do not wait for a release after the window moves.
                        if (Enabled) { _down=true; Target(); Invalidate(); }
                        RunWindowPress();
                        m.Result=IntPtr.Zero;
                        return;
                    case 0x0202: // WM_LBUTTONUP: do not synthesize a second click
                        _down=false;
                        Target();
                        Invalidate();
                        m.Result=IntPtr.Zero;
                        return;
                    case 0x0203: // WM_LBUTTONDBLCLK: suppress the repeated press
                        m.Result=IntPtr.Zero;
                        return;
                }
            }
            if (!_pressAction) {
                // Keep pointer dispatch under our control; keyboard and accessibility still use Button.Click.
                if (m.Msg is 0x0201 or 0x0203) {
                    if (Enabled && AnchoredMenuToggle.ConsumePointerDown(this)) {
                        _mouseClickArmed = _down = false; Target(); m.Result=IntPtr.Zero; return;
                    }
                    if (Enabled) {
                        if(TabStop)Focus();
                        Capture = true;
                        _mouseClickArmed = Capture;
                        _down = _mouseClickArmed;
                        Target();
                    }
                    m.Result = IntPtr.Zero;
                    return;
                }
                if (m.Msg == 0x0202) {
                    bool click = _mouseClickArmed && Enabled && ClientRectangle.Contains(WindowChrome.ScreenPoint(m.LParam));
                    _mouseClickArmed = _down = false;
                    if (Capture) Capture = false;
                    Target();
                    if (click) OnClick(EventArgs.Empty);
                    m.Result = IntPtr.Zero;
                    return;
                }
            }
            base.WndProc(ref m);
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            var token = e.Graphics.Save();
            e.Graphics.TranslateTransform(-Left, -Top);
            if (Parent is SafariToolbar toolbar) toolbar.PaintChrome(e.Graphics);

            else if (Parent?.Parent is Sidechick sidebar && Parent==sidebar.Header) {
                sidebar.PaintAt(e.Graphics,Parent.Location);
                if(!IsTrafficLight)sidebar.HeaderControlsPaint?.Invoke(e.Graphics);
            }
            else if(TrafficOwner is {} moving && moving._movingTrafficHost==Parent) moving.PaintMovingTrafficChrome(e.Graphics,Bounds);
            e.Graphics.Restore(token);
            if (DialogTraffic is {} standalone) e.Graphics.Clear(standalone.Strip.BackColor);
            if (Parent is GlassField field) field.PaintField(e.Graphics,Location);
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            bool light=IsTrafficLight;
            var feedbackClip=e.Graphics.Save();
            if (Parent is SafariToolbar root && (ReferenceEquals(this,root.Back) || ReferenceEquals(this,root.Forward))) {
                var inside=RectangleF.Inflate(Rectangle.Inflate(root._nav,-1,-2),-1,-1);
                inside.Offset(-Left,-Top);
                using var clip=CapsulePath(inside);
                e.Graphics.SetClip(clip,CombineMode.Intersect);
            } else if(Parent is SafariToolbar closed && (ReferenceEquals(this,closed._left[0]) || ReferenceEquals(this,closed._sidebarMenuButton))) {
                var inside=RectangleF.Inflate(Rectangle.Inflate(closed._sidebarCapsule,-1,-2),-1,-1);
                inside.Offset(-Left,-Top);
                using var clip=CapsulePath(inside);
                e.Graphics.SetClip(clip,CombineMode.Intersect);
            } else if(Parent?.Parent is Sidechick side && Parent==side.Header && !IsTrafficLight &&
                side.HeaderControlsBounds.Width>8){
                var inside=RectangleF.Inflate(Rectangle.Inflate(side.HeaderControlsBounds,-1,-2),-1,-1);
                inside.Offset(-Left,-Top);
                using var clip=CapsulePath(inside);
                e.Graphics.SetClip(clip,CombineMode.Intersect);
            } else if(Parent is GlassField addressField && addressField.Width>8 && addressField.Height>8) {
                var inside=RectangleF.Inflate(addressField.ClientRectangle,-3,-3);
                inside.Offset(-Left,-Top);
                using var clip=CapsulePath(inside);
                e.Graphics.SetClip(clip,CombineMode.Intersect);
            }
            if (!light && _level>.01f && Enabled) {
                var hit = Rectangle.Inflate(ClientRectangle, -2, -2);
                if (SystemInformation.HighContrast) {
                    using var contrast = new SolidBrush(SystemColors.Highlight);
                    DrawCapsule(e.Graphics, hit, contrast, null);
                } else if (hit.Width > 4 && hit.Height > 4) {
                    // Original Windows approximation of a directional glass highlight.
                    var colorsForHover = ((Parent as SafariToolbar) ?? (Parent?.Parent as SafariToolbar))?.Palette ?? (Parent?.Parent as Sidechick)?.Palette ?? ChromePalette.Default;
                    var tint = Color.FromArgb(colorsForHover.Light ? 18 : 32,colorsForHover.Light ? Color.Black : Color.White);
                    var x = Math.Clamp(_pointer.X, hit.Left + 2, hit.Right - 2);
                    using var shape = new GraphicsPath();
                    shape.AddEllipse(hit);
                    using var highlight = new PathGradientBrush(shape) {
                        CenterPoint = new PointF(x, hit.Top + hit.Height * .38F),
                        CenterColor = Color.FromArgb((int)(Math.Min(1.5f,_level)*(tint.A+16)),tint),
                        SurroundColors = [Color.FromArgb(0,tint)],
                    };
                    e.Graphics.FillPath(highlight, shape);
                }
            }
            if(Focused && ShowFocusCues){
                using var outline=new Pen(SystemInformation.HighContrast ? SystemColors.Highlight : LiquidMaterial.Accent(((Parent as SafariToolbar) ?? (Parent?.Parent as SafariToolbar))?.Palette.Light ?? (Parent?.Parent as Sidechick)?.Palette.Light ?? false),1.5F);
                using var transparent=new SolidBrush(Color.Transparent);
                DrawCapsule(e.Graphics,Rectangle.Inflate(ClientRectangle,-1,-1),transparent,outline);
            }
            e.Graphics.Restore(feedbackClip);
            var state=e.Graphics.Save();
            float dpi=DeviceDpi/96f;
            float scale=dpi*(light ? 1f : GlassMotion.Scale((float)_level)*ControlScale);
            e.Graphics.TranslateTransform(Width/2f,Height/2f);
            e.Graphics.ScaleTransform(scale,scale);
            var colors = ((Parent as SafariToolbar) ?? (Parent?.Parent as SafariToolbar))?.Palette ?? (Parent?.Parent as Sidechick)?.Palette ?? ChromePalette.Default;
            var ink = Enabled ? colors.Ink : colors.Muted;
            using var pen=new Pen(ink,1.4F) { StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round };
            var g=e.Graphics;
            switch(_glyph) {
                case "close": case "min": case "max":
                    var owner=TrafficOwner;
                    bool groupHover=DialogTraffic?.Hover() ?? (owner?.TrafficGroupHovered==true);
                    bool showSymbol=groupHover || (Focused && ShowFocusCues);
                    var trafficPalette=DialogTraffic is {} dialog?GlassControlPaint.Palette(dialog.Strip):colors;
                    if(owner?.WindowsTraffic==true && DialogTraffic is null)
                    {
                        bool hovering=ClientRectangle.Contains(PointToClient(Control.MousePosition));
                        if(hovering || _down){using var fill=new SolidBrush(_glyph=="close" ? Color.FromArgb(210,196,42,51) : Color.FromArgb(30,trafficPalette.Ink));g.FillRectangle(fill,-11,-17,22,34);}
                        using var captionPen=new Pen(_glyph=="close" && hovering ? Color.White : trafficPalette.Ink,1.1f);
                        if(_glyph=="close"){g.DrawLine(captionPen,-5,-5,5,5);g.DrawLine(captionPen,5,-5,-5,5);}
                        else if(_glyph=="min")g.DrawLine(captionPen,-5,3,5,3);
                        else if(owner._immersive || owner._window.WindowState==FormWindowState.Maximized){g.DrawRectangle(captionPen,-3,-5,8,8);g.DrawRectangle(captionPen,-5,-3,8,8);}
                        else g.DrawRectangle(captionPen,-5,-5,10,10);
                    }
                    else DrawTrafficLight(g,_glyph,trafficPalette,Form.ActiveForm == (DialogTraffic?.Owner ?? owner?._window),groupHover,_down,
                        showSymbol,owner?._immersive==true,(ModifierKeys & Keys.Alt)!=0,Enabled);
                    break;
                case "sidebar-chevron":
                    g.DrawLines(pen,new PointF[] {new(-3.5F,-1.8F),new(0,1.7F),new(3.5F,-1.8F)});
                    break;
                case "sidebar-compact":
                    g.DrawRectangle(pen,-7,-5,14,10); g.DrawLine(pen,-2.5F,-5,-2.5F,5);
                    g.DrawLine(pen,-5.5F,-2,-4,-2); g.DrawLine(pen,-5.5F,0,-4,0);
                    break;
                case "group":
                    g.DrawLines(pen,new PointF[]{new(-7,2),new(-7,-6),new(2,-6),new(2,-4)});
                    g.DrawRectangle(pen,-3,-3,10,9); g.DrawLine(pen,0,1.5F,4,1.5F); g.DrawLine(pen,2,-.5F,2,3.5F);
                    break;
                case "back": g.DrawLines(pen,new PointF[] { new(1.5F,-4.5F),new(-3,0),new(1.5F,4.5F) });break;
                case "forward": g.DrawLines(pen,new PointF[] { new(-1.5F,-4.5F),new(3,0),new(-1.5F,4.5F) });break;
                case "page":
                    g.DrawRectangle(pen,-6,-6,12,6);g.DrawLine(pen,-5,3,5,3);g.DrawLine(pen,-4,6,4,6);break;
                case "media": g.DrawRectangle(pen,-6,-5,12,10);g.DrawLines(pen,new PointF[]{new(-1,-2),new(3,0),new(-1,2),new(-1,-2)});break;
                case "pip": g.DrawRectangle(pen,-6,-5,12,10);g.DrawRectangle(pen,0,0,5,4);break;
                case "search": g.DrawEllipse(pen,-5,-5,8,8);g.DrawLine(pen,2,2,5,5);break;
                case "reload": g.DrawArc(pen,-5,-5,10,10,10,312);g.DrawLines(pen,new PointF[] { new(4,-6),new(4,-2),new(0,-2) });break;
                case "stop": g.DrawLine(pen,-3.5F,-3.5F,3.5F,3.5F);g.DrawLine(pen,3.5F,-3.5F,-3.5F,3.5F);break;
                case "downloads":
                    DownloadIconMotion.Paint(g,ink,SystemInformation.HighContrast?SystemColors.Highlight:LiquidMaterial.Accent(colors.Light),
                        _downloadState,_downloadProgress,_downloadFrame,_downloadUnread);
                    break;
                case "share": g.DrawLines(pen,new PointF[] { new(-2,-2),new(-5,-2),new(-5,6),new(5,6),new(5,-2),new(2,-2) });g.DrawLine(pen,0,1,0,-7);g.DrawLines(pen,new PointF[] { new(-2.6F,-4.5F),new(0,-7),new(2.6F,-4.5F) });break;
                case "plus": g.DrawLine(pen,-5,0,5,0);g.DrawLine(pen,0,-5,0,5);break;
                case "tabs":
                    using(var rear=SafariSearchPopup.Round(new Rectangle(-7,-7,10,10),2))
                    using(var front=SafariSearchPopup.Round(new Rectangle(-3,-3,10,10),2)) {
                        var saved=g.Save();
                        g.SetClip(front,CombineMode.Exclude);
                        g.DrawPath(pen,rear);
                        g.Restore(saved);
                        g.DrawPath(pen,front);
                    }
                    break;
            }
            e.Graphics.Restore(state);
        }

        private const float TrafficDiameter=15.5f;
        private static void DrawTrafficLight(Graphics g,string glyph,ChromePalette palette,bool active,bool hover,bool pressed,
            bool showSymbol,bool fullscreen,bool maximizeModifier,bool enabled)
        {
            // Keep the native-size color-coded traffic lights, adding the same
            // mirrored glass highlights and dark curved side edges at their scale.
            bool contrast=SystemInformation.HighContrast;
            Color hue=glyph switch {
                "close"=>Color.FromArgb(255,95,87),
                "min"=>Color.FromArgb(255,189,46),
                _=>Color.FromArgb(40,200,65),
            };
            bool colored=enabled&&(active||hover);
            Color face=contrast ? (enabled ? SystemColors.Highlight : SystemColors.Control) :
                colored ? ChromePalette.Mix(hue,Color.Black,pressed ? .18f : .025f) :
                ChromePalette.Mix(palette.Frame,palette.Ink,palette.Light ? .16f : .25f);
            Color edge=contrast ? SystemColors.WindowText :
                colored ? Color.FromArgb(62,Color.Black) : Color.FromArgb(48,palette.Ink);
            var circle=new RectangleF(-TrafficDiameter/2,-TrafficDiameter/2,TrafficDiameter,TrafficDiameter);
            using var rim=new Pen(edge,1f) { Alignment=PenAlignment.Inset };
            if(contrast){
                using var fill=new SolidBrush(face);
                g.FillEllipse(fill,circle);
                g.DrawEllipse(rim,circle);
            }else{
                var pole=ChromePalette.Mix(face,Color.White,colored?.10f:.07f);
                using var glass=new LinearGradientBrush(circle,pole,pole,LinearGradientMode.Vertical);
                glass.InterpolationColors=new ColorBlend {Colors=[pole,face,face,pole],Positions=[0f,.25f,.75f,1f]};
                g.FillEllipse(glass,circle);
                g.DrawEllipse(rim,circle);
                // The light rim fades before the side arcs so the outline is
                // thin, continuous and never competes with the hover symbols.
                using var glint=new LinearGradientBrush(circle,Color.FromArgb(77,Color.White),Color.FromArgb(77,Color.White),LinearGradientMode.Vertical);
                glint.InterpolationColors=new ColorBlend {Colors=[Color.FromArgb(77,Color.White),Color.FromArgb(0,Color.White),Color.FromArgb(0,Color.White),Color.FromArgb(77,Color.White)],Positions=[0f,.27f,.73f,1f]};
                using var shine=new Pen(glint,.8f);
                var inset=RectangleF.Inflate(circle,-.55f,-.55f);
                g.DrawEllipse(shine,inset);
                PaintGlassEndCaps(g,inset,palette.Light?.78f:.95f,palette.Light?82:145);
            }
            if (!showSymbol && !contrast) return;
            Color ink=contrast ? (enabled ? SystemColors.HighlightText : SystemColors.GrayText) :
                colored ? ChromePalette.Mix(hue,Color.Black,.72f) : palette.Ink;
            using var stroke=new Pen(ink,1.2f) { StartCap=LineCap.Round, EndCap=LineCap.Round };
            if(glyph=="close"){
                g.DrawLine(stroke,-2.45f,-2.45f,2.45f,2.45f);
                g.DrawLine(stroke,2.45f,-2.45f,-2.45f,2.45f);
            } else if(glyph=="min" || maximizeModifier){
                g.DrawLine(stroke,-3f,0,3f,0);
                if(glyph=="max")g.DrawLine(stroke,0,-3f,0,3f);
            } else {
                using var arrows=new SolidBrush(ink);
                if(fullscreen){
                    g.FillPolygon(arrows,new PointF[]{new(-3.6f,-1f),new(-1f,-3.6f),new(-1f,-1f)});
                    g.FillPolygon(arrows,new PointF[]{new(3.6f,1f),new(1f,3.6f),new(1f,1f)});
                } else {
                    g.FillPolygon(arrows,new PointF[]{new(-3.35f,-3.35f),new(.8f,-3.35f),new(-3.35f,.8f)});
                    g.FillPolygon(arrows,new PointF[]{new(3.35f,3.35f),new(-.8f,3.35f),new(3.35f,-.8f)});
                }
            }
        }

        internal static bool CheckTrafficPainting()
        {
            if (SystemInformation.HighContrast) return true;
            Color Sample(string glyph, bool active, bool hover, bool pressed, Point at) {
                using var bitmap=new Bitmap(22,22);
                using(var graphics=Graphics.FromImage(bitmap)) {
                    graphics.SmoothingMode=SmoothingMode.AntiAlias;
                    graphics.TranslateTransform(11,11);
                    DrawTrafficLight(graphics,glyph,ChromePalette.Default,active,hover,pressed,hover,false,false,true);
                }
                return bitmap.GetPixel(at.X,at.Y);
            }
            var face=Sample("close",true,false,false,new Point(11,7));
            var pressed=Sample("close",true,true,true,new Point(11,7));
            var mutedClose=Sample("close",false,false,false,new Point(11,7));
            var mutedGreen=Sample("max",false,false,false,new Point(11,7));
            var hoveredOff=Sample("min",false,true,false,new Point(11,8));
            var hoverGlyph=Sample("close",true,true,false,new Point(11,11));
            var pole=Sample("close",true,false,false,new Point(11,4));
            var side=Sample("close",true,false,false,new Point(4,11));
            return pole.R>side.R && face.R>face.G+90 && pressed.R<face.R &&
                mutedClose==mutedGreen && hoveredOff.R>hoveredOff.B+90 && hoverGlyph.R<face.R;
        }
        protected override void Dispose(bool disposing){if(disposing){_motion.Dispose();_downloadPulse?.Dispose();}base.Dispose(disposing);}
    }
}
