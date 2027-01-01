
using System.Drawing.Drawing2D;
using System.Diagnostics;

internal sealed class SafariTabStrip : Panel
{
    private const int RailHeight = 32, CapsuleHeight = 30;
    private static Color Base => SystemInformation.HighContrast ? SystemColors.Window : Color.FromArgb(26, 28, 32);
    private readonly AnimationPulse _animation=new();
    private readonly ToolbarShadowRenderer _testShadow=new();
    internal void SetTestShadow(ToolbarShadowValues values) {
        if(_testShadow.Values==values)return;
        _testShadow.Set(values);
        _railBacking?.Dispose();_railBacking=null;
        Invalidate(true);
    }
    internal bool CheckShadowForFixture(){
        if(SystemInformation.HighContrast || Width<10 || Height<10)return true;
        var old=_testShadow.Values;
        try{
            using var before=new Bitmap(Width,Height);
            using var after=new Bitmap(Width,Height);
            SetTestShadow(default);
            using(var g=Graphics.FromImage(before))RenderGlass(g);
            SetTestShadow(new ToolbarShadowValues(12,65,180));
            using(var g=Graphics.FromImage(after))RenderGlass(g);
            for(int y=0;y<Height;y++)for(int x=0;x<Width;x++)
                if(before.GetPixel(x,y)!=after.GetPixel(x,y))return true;
            return false;
        }finally{SetTestShadow(old);}
    }
    private bool _placing;
    private int _offset, _maxOffset;
    private Rectangle? _startImage;
    private WebsiteChromeFrost? _websiteFrost;
    private Size _websiteFrostBand;
    internal void SetWebsiteFrost(WebsiteChromeFrost? frost,Size band)
    {
        if (_websiteFrost==frost && _websiteFrostBand==band) return;
        _websiteFrost=frost;
        _websiteFrostBand=band;
        _railBacking?.Dispose();
        _railBacking=null;
        Invalidate(true);
    }
    private HomeAppearance _appearance;
    private bool _safariGlass;
    internal ChromePalette? WebsitePalette { get; private set; }
    private bool _matchPageEdge;
    private bool _siteSelection;
    internal void SetWebsitePalette(ChromePalette? palette,bool matchPageEdge=false,bool siteChrome=false)
    {
        if (WebsitePalette == palette && _matchPageEdge==matchPageEdge && _siteSelection==siteChrome) return;
        _matchPageEdge=matchPageEdge;
        _siteSelection=siteChrome;
        WebsitePalette = palette;
        Invalidate(true);
    }
    private bool LightBackdrop => !SystemInformation.HighContrast && (WebsitePalette?.Light ?? _startImage.HasValue);
    private long _slideStarted;
    private RectangleF _slideFrom;
    private double _slideVelocity;
    private const double SlideMilliseconds = 195;
    private float _slidePhase;
    private static bool AllowMotion => GlassMotion.Enabled;
    private TabItem? _selected, _dragging;
    internal event Action? OrderChanged;
    internal Func<TabItem,bool>? CanDetachTab;
    internal Func<TabItem,Bitmap?>? DragPreview;
    internal event Action<TabItem,Point>? TabDetached;
    private DragThumbnail? _dragThumbnail;
    private Point? _dragRelease;
    private bool _cancelledDrag;
    private readonly ToolTip _tips = new() { InitialDelay = 600, ReshowDelay = 200 };

    internal SafariTabStrip()
    {
        Font=ChromeText.Default;
        Height = LogicalToDeviceUnits(RailHeight);
        Padding = new Padding(LogicalToDeviceUnits(9), 1, LogicalToDeviceUnits(9), 1);
        BackColor = Base;
        Visible = false;
        AllowDrop = true;
        AccessibleName = "Browser tabs";
        AccessibleRole = AccessibleRole.PageTabList;
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
        DpiChangedAfterParent += (_, _) => {
            Height = LogicalToDeviceUnits(RailHeight);
            Padding = new Padding(LogicalToDeviceUnits(9), 1, LogicalToDeviceUnits(9), 1);
            PerformLayout();
        };
        _animation.Tick += (_, _) => {
            bool animations=AllowMotion;
            if (_slideStarted!=0) {
                // All child windows sample one continuous damped-spring position for this frame.
                double elapsed=GlassMotion.Elapsed(_slideStarted);
                if(!animations || elapsed>=SlideMilliseconds){
                    _slidePhase=1;
                    _slideVelocity=0;
                    FinishSlide();
                } else {
                    var (pos,_)=GlassMotion.DampedSpring(0,1,_slideVelocity,elapsed,SlideMilliseconds);
                    _slidePhase=(float)Math.Clamp(pos,0,1);
                }
                Invalidate(true);
            }
            bool moving=_slideStarted!=0;
            for(int i=0;i<Controls.Count;i++)
                if(Controls[i] is TabItem item)moving |= item.Advance(animations);
            if (!moving) _animation.Stop();
        };
        VisibleChanged += (_, _) => {
            if (!Visible) { _animation.Stop(); FinishSlide(); }
            else RequestAnimation();
        };
    }

    internal TabItem CreateTab(string title, Action activate, Action close) => new(this, title, activate, close);

    internal void SelectItem(Panel panel)
    {
        if (panel is not TabItem item || item == _selected) return;
        bool wasSliding=_slideStarted!=0;
        _slideFrom = SelectionBounds();
        _selected?.SetSelected(false);
        _selected = item;
        item.SetSelected(true);
        EnsureSelectionVisible();
        // Preserve normalized momentum direction on rapid mid-flight tab switches.
        double carried = wasSliding
            ? GlassMotion.DampedSpring(0,1,_slideVelocity,
                  GlassMotion.Elapsed(_slideStarted),SlideMilliseconds).Velocity
            : 0;
        _slideVelocity = Math.Clamp(carried * 0.35, -0.004, 0.004);
        _slidePhase=0;
        _slideStarted = Visible && AllowMotion && !_slideFrom.IsEmpty ? Stopwatch.GetTimestamp() : 0;
        Invalidate(true);
        if (_slideStarted != 0) RequestAnimation();
    }

    internal void EnsureSelectionVisible()
    {
        if (_selected is not { IsDisposed: false } item || item.Parent != this) return;
        int shift = item.Left < Padding.Left ? item.Left - Padding.Left :
            Math.Max(0,item.Right - (ClientSize.Width - Padding.Right));
        ScrollTo(_offset + shift);
    }

    internal void SettleSelectionForChromeBlend(){FinishSlide();Invalidate(true);}
    private void FinishSlide()
    {
        _slideStarted=0;
        _slideVelocity=0;
        if(!_sidekickBacking){_railBacking?.Dispose();_railBacking=null;}
    }

    private void ScrollTo(int target)
    {
        int next = Math.Clamp(target,0,_maxOffset);
        if (next == _offset) return;
        _offset = next;
        FinishSlide();
        PerformLayout();
        Invalidate(true);
    }

    internal bool LayoutFits()
    {
        var items = Controls.OfType<TabItem>().ToArray();
        return items.All(item => item.Height == LogicalToDeviceUnits(CapsuleHeight) && item.Width >= LogicalToDeviceUnits(92))
            && items.Zip(items.Skip(1)).All(pair => pair.First.Right <= pair.Second.Left && pair.First.Top == pair.Second.Top);
    }

    internal static bool CheckDividersForFixture() => TabItem.CheckDividersForFixture();

    private TabItem? Adjacent(TabItem item,int direction)
    {
        if(item.Parent!=this)return null;
        for(int i=Controls.GetChildIndex(item)+direction;i>=0 && i<Controls.Count;i+=direction)
            if(Controls[i] is TabItem neighbor)return neighbor;
        return null;
    }

    private void RequestAnimation()
    {
        if (!Visible || IsDisposed || _animation.Enabled) return;
        _animation.Start();
    }

    protected override void OnControlRemoved(ControlEventArgs e)
    {
        if (_selected == e.Control) _selected = null;
        base.OnControlRemoved(e);
        Invalidate(true);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        if (_placing) { base.OnLayout(e); return; }
        _placing = true;
        try {
            var items = Controls.OfType<TabItem>().ToArray();
            base.OnLayout(e);
            if (items.Length == 0) { _offset = _maxOffset = 0; return; }
            // WinForms AutoScroll reserved scrollbar height even when the bar
            // was hidden. Keep the rail fixed and move only the tab controls.
            int gap = LogicalToDeviceUnits(2);
            int space = Math.Max(0,ClientSize.Width-Padding.Horizontal-gap*(items.Length-1));
            int width = Math.Max(space/items.Length,LogicalToDeviceUnits(92));
            int height = LogicalToDeviceUnits(CapsuleHeight);
            _maxOffset = Math.Max(0,width*items.Length-space);
            _offset = Math.Min(_offset,_maxOffset);
            int x = Padding.Left-_offset;
            for (int i=0; i<items.Length; i++) {
                int remainder = _maxOffset == 0 && i < space%items.Length ? 1 : 0;
                items[i].SetBounds(x, (Height-height)/2, width+remainder, height);
                x += width+remainder+gap;
            }
        } finally { _placing = false; }
    }

    internal void SetStartBackdrop(Rectangle? image, HomeAppearance appearance = HomeAppearance.Pastel,bool safariGlass=false)
    {
        if (_startImage == image && _appearance == appearance && _safariGlass==safariGlass) return;
        _safariGlass=safariGlass;
        _appearance = appearance;
        _startImage = image;
        Invalidate(true);
    }
    private RectangleF SelectionBounds()
    {
        if (_selected is not { IsDisposed: false } item || item.Parent != this || item.Width < 4)
            return RectangleF.Empty;
        var end = RectangleF.Inflate(item.Bounds, -1f, -.75f);
        if (_slideStarted == 0) return end;
        float e=_slidePhase;
        static float Mix(float a,float b,float x) => a+(b-a)*x;
        return new RectangleF(Mix(_slideFrom.X,end.X,e),Mix(_slideFrom.Y,end.Y,e),
            Mix(_slideFrom.Width,end.Width,e),Mix(_slideFrom.Height,end.Height,e));
    }

    private bool _sidekickBacking;
    private Bitmap? _railBacking;
    private (Size Size,Rectangle? Origin,HomeAppearance Art,ChromePalette? Palette,bool Material,bool Match,
        bool SiteSelection,bool Contrast,int Outline,int Revision,RectangleF Selection) _railKey;
    internal void SetSidekickBacking(bool enabled)
    {
        if (_sidekickBacking==enabled) return;
        _sidekickBacking=enabled;
        if (!enabled) { _railBacking?.Dispose(); _railBacking=null; }
        Invalidate(true);
    }

    internal bool CheckComposedSidekickRail()
    {
        if (!Visible || Width<4 || Height<4) return false;
        using var frame=new Bitmap(Width,Height);
        DrawToBitmap(frame,ClientRectangle);
        // Default/blank HWND backing is pure black or transparent. The
        // selected Start Page fixture deliberately uses a pale wallpaper.
        for(int y=0;y<frame.Height;y+=2)
            for(int x=0;x<frame.Width;x+=2) {
                var pixel=frame.GetPixel(x,y);
                if (pixel.A==0 || (pixel.R<8 && pixel.G<8 && pixel.B<8)) return false;
            }
        return true;
    }

    protected override void OnPaintBackground(PaintEventArgs e) => PaintGlass(e.Graphics);
    private void PaintGlass(Graphics g)
    {
        if ((!_sidekickBacking && _slideStarted==0) || Width<4 || Height<4) { RenderGlass(g); return; }
        var selected=SelectionBounds();
        var key=(Size,_startImage,_appearance,WebsitePalette,_safariGlass,_matchPageEdge,_siteSelection,SystemInformation.HighContrast,
            LiquidMaterial.OutlineStrength,StartWallpaper.Revision,selected);
        if (_railBacking is null || _railKey!=key) {
            if (_railBacking is null || _railBacking.Width<Width || _railBacking.Height!=Height) {
                // Keep capacity while the sidebar is moving. Never reallocate
                // the strip backing for each pixel of the slide.
                _railBacking?.Dispose();
                int capacity=_sidekickBacking?Math.Max(Width,Parent?.ClientSize.Width??Width):Width;
                _railBacking=new Bitmap(capacity,Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            }
            using var target=Graphics.FromImage(_railBacking!);
            target.Clear(WebsitePalette?.Frame ?? Base);
            RenderGlass(target,selected);
            _railKey=key;
        }
        StartWallpaper.DrawRasterSlice(g,_railBacking!,ClientRectangle,ClientRectangle);
    }

    private void RenderGlass(Graphics g,RectangleF? composedSelection=null)
    {
        if (Width < 4 || Height < 4) return;
        g.SmoothingMode = SmoothingMode.None;
        var row = new Rectangle(0,0,Width,Height);
        int height = LogicalToDeviceUnits(CapsuleHeight);
        var rail = new RectangleF(Padding.Left,(Height-height)/2,Math.Max(2,Width-Padding.Horizontal),height);
        using var railShape = Pill(rail);
        if (SystemInformation.HighContrast) {
            g.FillRectangle(SystemBrushes.Window,row);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using var edge = new Pen(SystemColors.GrayText);
            g.DrawPath(edge,railShape);
        } else {
            if (_safariGlass && _startImage is { } art) StartWallpaper.PaintToolbar(g,art,row,_appearance,WebsitePalette ?? ChromePalette.Home,safariGlass:true);
            else if (_startImage.HasValue) StartWallpaper.PaintChrome(g,row,WebsitePalette ?? ChromePalette.Home,bottomEdge:true);
            else if (_websiteFrost is { } website && WebsitePalette is { } frostedSite)
                website.Paint(g,row,Location,_websiteFrostBand,frostedSite);
            else {
                // Identical to the toolbar when a website texture is not ready.
                using var matte=new SolidBrush((WebsitePalette ?? ChromePalette.Default).Frame);
                g.FillRectangle(matte,row);
            }
            g.SmoothingMode=SmoothingMode.AntiAlias;
            _testShadow.Paint(g,rail,DeviceDpi);
            if (_siteSelection) {
                using var veil=new SolidBrush(Color.FromArgb(LightBackdrop ? 17 : 18, LightBackdrop ? Color.Black : Color.White));
                g.FillPath(veil,railShape);
            } else if (_startImage.HasValue) {
                using var railTint=new SolidBrush(_safariGlass ? (LightBackdrop?Color.FromArgb(63,247,247,247):Color.FromArgb(81,0,0,0)) : Color.FromArgb(LightBackdrop ? 32 : 58,13,17,28));
                g.FillPath(railTint,railShape);
            }
        }
        if(!SystemInformation.HighContrast && (_siteSelection || _safariGlass))
            SafariToolbar.PaintGlassEndCaps(g,rail,LightBackdrop?.85f:1.25f,LightBackdrop?65:183);
        var selected = composedSelection ?? SelectionBounds();
        if (selected.Width < 3 || selected.Height < 3) return;
        using var shape=Pill(selected);
        _testShadow.Paint(g,selected,DeviceDpi);
        if (SystemInformation.HighContrast) g.FillPath(SystemBrushes.Highlight,shape);
        else if(_siteSelection) {
            WebsiteChromeFrost.PaintCapsule(g,shape,selected,WebsitePalette ?? ChromePalette.Default,selected:true,mirrorLower:true);
        }
        else if(_safariGlass) {
            var colors=WebsitePalette ?? ChromePalette.Home;
            // Preserve the selected tab's intensity with the shared lower
            // material reflected on top, and blend the same neutral end caps.
            using var tint=LiquidMaterial.StartGlassFace(selected,colors,selected:true,mirrorLower:true);
            g.FillPath(tint,shape);
            LiquidMaterial.Rim(g,shape,selected,colors,neutral:true,mirrorLower:true);
        }
        else {
            using var tint=new LinearGradientBrush(selected,LiquidMaterial.Selection(LightBackdrop),
                Color.FromArgb(LightBackdrop?40:54,LiquidMaterial.Accent(LightBackdrop)),LinearGradientMode.Vertical);
            g.FillPath(tint,shape);
            using var rim=new Pen(Color.FromArgb(LightBackdrop?89:108,LiquidMaterial.Accent(LightBackdrop)),1f);
            g.DrawPath(rim,shape);
        }
        if(!SystemInformation.HighContrast && (_siteSelection || _safariGlass))
            SafariToolbar.PaintGlassEndCaps(g,selected,LightBackdrop?.9f:1.25f,LightBackdrop?78:183);
    }
    internal Point DarkGlassSamplePoint()
    {
        var selected=SelectionBounds();
        return new Point((int)(selected.Left+selected.Width*.22f),(int)(selected.Top+selected.Height*.58f));
    }

    private static GraphicsPath Pill(RectangleF bounds)
    {
        var path=new GraphicsPath();
        float d=Math.Min(bounds.Width,bounds.Height);
        path.AddArc(bounds.Left,bounds.Top,d,d,90,180);
        path.AddArc(bounds.Right-d,bounds.Top,d,d,270,180);
        path.CloseFigure();
        return path;
    }

    internal bool MoveTab(Panel item, int target)
    {
        if (item is not TabItem || item.Parent != this || target < 0 || target >= Controls.Count ||
            Controls.GetChildIndex(item) == target) return false;
        Controls.SetChildIndex(item, target);
        for (int i = 0; i < Controls.Count; i++) Controls[i].TabIndex = i;
        OrderChanged?.Invoke();
        PerformLayout();
        EnsureSelectionVisible();
        Invalidate(true);
        return true;
    }

    private void BeginTabDrag(TabItem item)
    {
        if (_dragging is not null || item.Parent!=this) return;
        bool mayDetach=CanDetachTab?.Invoke(item)==true;
        if(Controls.Count<2 && !mayDetach)return;
        int original=Controls.GetChildIndex(item);
        _dragging=item; _cancelledDrag=false; _dragRelease=null;
        if(mayDetach)_dragThumbnail=new DragThumbnail(DragPreview?.Invoke(item),item.Label.Text,
            WebsitePalette??ChromePalette.Default,LogicalToDeviceUnits(120));
        DragDropEffects effect=DragDropEffects.None;
        try {
            // Paint the preview before OLE enters its nested drag loop.
            // It follows the pointer during reordering as well as detaching.
            UpdateDragThumbnail();
            var data=new DataObject();
            data.SetData("Scarfari.TabDrag",false,"Scarfari tab");
            effect=DoDragDrop(data,DragDropEffects.Move);
        } finally{
            _dragging=null;
            _dragThumbnail?.Dispose();
            _dragThumbnail=null;
        }
        if(IsDisposed || item.IsDisposed || item.Parent!=this)return;
        if(!_cancelledDrag && effect==DragDropEffects.Move)return;
        MoveTab(item,original); // Escape and unsuccessful drops restore the source order.
        if(!_cancelledDrag && _dragRelease is {} point && OutsideDetachBand(point) &&
            CanDetachTab?.Invoke(item)==true)
            BeginInvoke(()=>{if(!item.IsDisposed && item.Parent==this)TabDetached?.Invoke(item,point);});
    }

    private bool OutsideDetachBand(Point screen){
        var strip=RectangleToScreen(ClientRectangle);
        int margin=LogicalToDeviceUnits(27);
        return screen.Y>strip.Bottom+margin || screen.Y<strip.Top-margin;
    }

    protected override void OnQueryContinueDrag(QueryContinueDragEventArgs e){
        base.OnQueryContinueDrag(e);
        if(_dragging is null)return;
        if(e.EscapePressed){_cancelledDrag=true;_dragRelease=null;_dragThumbnail?.Hide();return;}
        if((e.KeyState&1)==0){_dragRelease=Cursor.Position;return;}
        UpdateDragThumbnail();
    }

    protected override void OnGiveFeedback(GiveFeedbackEventArgs e){
        base.OnGiveFeedback(e);
        UpdateDragThumbnail();
    }

    private void UpdateDragThumbnail(){
        if(_dragThumbnail is not {} card)return;
        var point=Cursor.Position;
        var location=new Point(point.X+LogicalToDeviceUnits(12),point.Y+LogicalToDeviceUnits(15));
        if(card.Location!=location)card.Location=location;
        if(!card.Visible && FindForm() is {} owner){card.ShowNonActivating(owner);card.Update();}
    }

    protected override void OnDragEnter(DragEventArgs e) => e.Effect = _dragging is null ? DragDropEffects.None : DragDropEffects.Move;
    protected override void OnDragOver(DragEventArgs e){
        e.Effect=_dragging is null?DragDropEffects.None:DragDropEffects.Move;
        ReorderAt(new Point(e.X,e.Y));
        UpdateDragThumbnail();
    }
    protected override void OnDragDrop(DragEventArgs e){
        if(_dragging is null)return;
        ReorderAt(new Point(e.X,e.Y));
        e.Effect=DragDropEffects.Move;
    }
    private void ReorderAt(Point screen){
        if(_dragging is not {} item || item.Parent!=this)return;
        int x=PointToClient(screen).X, current=Controls.GetChildIndex(item);
        int target=current;
        for(int i=0;i<Controls.Count;i++){
            if(Controls[i] is not TabItem candidate || i==current)continue;
            int midpoint=candidate.Left+candidate.Width/2;
            if(i<current && x<midpoint){target=i;break;}
            if(i>current && x>midpoint)target=i;
        }
        if(target!=current)MoveTab(item,target);
    }

    internal static Bitmap CreateTinyDragPreview(Bitmap source){
        const int maxEdge=96;
        double scale=Math.Min(1,maxEdge/(double)Math.Max(source.Width,source.Height));
        var tiny=new Bitmap(Math.Max(1,(int)Math.Round(source.Width*scale)),Math.Max(1,(int)Math.Round(source.Height*scale)),
            System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using var g=Graphics.FromImage(tiny);
        g.InterpolationMode=InterpolationMode.Low;
        g.DrawImage(source,new Rectangle(Point.Empty,tiny.Size));
        return tiny;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint GetActiveWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    internal bool CheckDragThumbnailForFixture(){
        using var sample=new Bitmap(1200,800);
        using(var g=Graphics.FromImage(sample))g.Clear(Color.CornflowerBlue);
        var tiny=CreateTinyDragPreview(sample);
        using var card=new DragThumbnail(tiny,"Test preview",ChromePalette.Default,LogicalToDeviceUnits(120));
        if(tiny.Width!=96 || tiny.Height!=64 || FindForm() is not {} owner)return false;
        card.Location=PointToScreen(new Point(16,Height+16));
        var before=Form.ActiveForm;
        nint nativeActive=GetActiveWindow(),foreground=GetForegroundWindow();
        card.ShowNonActivating(owner);card.Update();
        bool FocusPreserved()=>ReferenceEquals(Form.ActiveForm,before) &&
            GetActiveWindow()==nativeActive && GetForegroundWindow()==foreground;
        if(!FocusPreserved() || !card.Visible || !card.NativeTopMost)return false;
        // Follow a synthetic drag position, then exercise cancel/reopen. No
        // global cursor movement or simulated user input is needed.
        card.Location=new Point(card.Left+12,card.Top+9);
        card.Update();
        if(!FocusPreserved())return false;
        card.Hide();
        if(card.Visible || !FocusPreserved())return false;
        card.ShowNonActivating(owner);card.Update();
        using var rendered=new Bitmap(card.Width,card.Height);
        card.DrawToBitmap(rendered,card.ClientRectangle);
        var px=rendered.GetPixel(card.Width/2,card.Height/3);
        return card.Visible && card.NativeTopMost && FocusPreserved() && px.B>px.R+60;
    }
    private sealed class DragThumbnail : Form {
        private readonly Bitmap? _preview;
        private readonly string _title;
        private readonly ChromePalette _colors;
        internal DragThumbnail(Bitmap? preview,string title,ChromePalette colors,int width){
            _preview=preview;_title=title;_colors=colors;
            FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
            Font=ChromeText.Default;
            ShowInTaskbar=false;DoubleBuffered=true;
            // WinForms applies TopMost during HWND creation without preserving
            // activation. Promote the shown preview explicitly instead.
            Size=new Size(width,Math.Max(34,(int)(width*.65)));
            using var shape=SafariSearchPopup.Round(ClientRectangle,9);
            Region=new Region(shape);
        }
        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SetWindowPos")]
        private static extern bool SetThumbnailWindowPos(nint hwnd,nint insertAfter,int x,int y,int width,int height,uint flags);
        [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetWindowLongW")]
        private static extern int GetThumbnailWindowLong(nint hwnd,int index);
        internal bool NativeTopMost=>IsHandleCreated && (GetThumbnailWindowLong(Handle,-20)&8)!=0;
        internal void ShowNonActivating(Form owner){
            Show(owner);
            SetThumbnailWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x1|0x2|0x10); // TOPMOST, NOSIZE, NOMOVE, NOACTIVATE
        }
        protected override bool ShowWithoutActivation=>true;
        protected override CreateParams CreateParams{
            get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20;return p;}
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x84){m.Result=-1;return;} // HTTRANSPARENT
            if(m.Msg==0x21){m.Result=3;return;}  // MA_NOACTIVATE
            if(m.Msg==0x46 && m.LParam!=0){
                // WINDOWPOS.flags follows two HWNDs and four ints.
                int offset=2*IntPtr.Size+4*sizeof(int);
                int flags=System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam,offset);
                System.Runtime.InteropServices.Marshal.WriteInt32(m.LParam,offset,flags|0x10); // SWP_NOACTIVATE
            }
            base.WndProc(ref m);
        }
        protected override void OnPaint(PaintEventArgs e){
            e.Graphics.Clear(_colors.Frame);
            if(_preview is {} image){
                e.Graphics.InterpolationMode=InterpolationMode.Low;
                e.Graphics.DrawImage(image,new Rectangle(0,0,Width,Height-22));
            }else{
                // A deferred or not-yet-rendered tab stays cheap and truthful.
                TextRenderer.DrawText(e.Graphics,_title,Font,new Rectangle(4,0,Width-8,Math.Max(1,Height-22)),_colors.Ink,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
            }
            TextRenderer.DrawText(e.Graphics,_title,Font,new Rectangle(5,Height-22,Width-10,22),_colors.Ink,
                TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
        }
        protected override void Dispose(bool disposing){
            if(disposing)_preview?.Dispose();
            base.Dispose(disposing);
        }
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        EnsureSelectionVisible();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (_maxOffset == 0) { base.OnMouseWheel(e); return; }
        ScrollTo(_offset - Math.Sign(e.Delta)*LogicalToDeviceUnits(104));
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _animation.Dispose(); _tips.Dispose(); _railBacking?.Dispose(); _testShadow.Dispose(); }
        base.Dispose(disposing);
    }

    internal sealed class TabItem : Panel
    {
        private readonly SafariTabStrip _owner;
        private readonly TabFace _face;
        private readonly Button _close;
        private bool _selected, _over;
        private Point? _press;
        private float _hoverLevel,_hoverFrom;
        private long _hoverStarted;
        private readonly long _created = Stopwatch.GetTimestamp();
        private float _arrival;
        internal Button Label => _face;
        internal event Action<bool>? PreviewHoverChanged;
        internal event Action? PreviewPressed;
        internal event Action? SiteIconChanged;
        [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool Video {
            get => _video;
            set { if (_video != value) { _video = value; _face.Invalidate(); SiteIconChanged?.Invoke(); } }
        }
        private bool _video;
        private bool _youtubeMark;
        internal bool ShowsYouTubeMark=>_youtubeMark;
        internal bool HasSiteLogo=>_youtubeMark||Video||_favicon!=null;
        internal void SetYouTubeMark(bool value)
        {
            if(_youtubeMark==value)return;
            _youtubeMark=value;
            if(!IsDisposed){_face.Invalidate();SiteIconChanged?.Invoke();}
        }
        private Bitmap? _favicon;
        internal Bitmap? CopyFavicon()=>_favicon is {} bitmap ? new Bitmap(bitmap) : null;
        internal Color? FaviconCenterForFixture=>_favicon?.GetPixel(12,12);
        internal void SetFavicon(Bitmap? replacement)
        {
            if(ReferenceEquals(_favicon,replacement))return;
            _favicon?.Dispose();
            _favicon=replacement;
            if(!IsDisposed){_face.Invalidate();SiteIconChanged?.Invoke();}
        }
        // Both tab rail and Sidebar render this exact same owned icon.
        // No extra downloads, duplicate bitmap caches or stale copied favicons.
        internal void PaintSiteIcon(Graphics g,Rectangle b,Color ink,bool start)
        {
            bool high=SystemInformation.HighContrast;
            float x=b.X,y=b.Y,icon=b.Width;
            if((Video || _youtubeMark) && !high){
                using var red=new SolidBrush(Color.FromArgb(241,26,42));
                using var badge=Pill(new RectangleF(x,y+icon*.12f,icon,icon*.76f));
                g.FillPath(red,badge);
                g.FillPolygon(Brushes.White,new PointF[]{
                    new(x+icon*.40f,y+icon*.31f),new(x+icon*.40f,y+icon*.69f),new(x+icon*.72f,y+icon*.50f)
                });
            }else if(!high && _favicon is {} favicon){
                var prior=g.InterpolationMode;
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.DrawImage(favicon,b);
                g.InterpolationMode=prior;
            }else TabFace.DrawPageIcon(g,b,ink,start);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){_favicon?.Dispose();_favicon=null;SiteIconChanged=null;}
            base.Dispose(disposing);
        }

        internal TabItem(SafariTabStrip owner, string title, Action activate, Action close)
        {
            _owner = owner;
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            TabStop = false;
            _face = new TabFace(this) {
                Text = title, AccessibleName = title, AccessibleRole = AccessibleRole.PageTab,
                Dock = DockStyle.Fill, UseMnemonic = false, TabStop = true
            };
            _close = new CloseFace(this) {
                Text = "", FlatStyle = FlatStyle.Flat, UseMnemonic = false, TabStop = false,
                Cursor = Cursors.Hand, AccessibleName = "Close " + title, Visible = false,
                ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(225,230,240)
            };
            _close.FlatAppearance.BorderSize = 0;
            _face.Enter += (_,_) => { if (_selected) _owner.EnsureSelectionVisible(); };
            _face.Click += (_, _) => activate();
            _close.Click += (_, _) => close();
            _face.KeyDown += (_, e) => {
                if (e.KeyCode == Keys.Delete) { e.Handled = e.SuppressKeyPress = true; close(); return; }
                if (e.Modifiers != Keys.None || e.KeyCode is not (Keys.Left or Keys.Right or Keys.Home or Keys.End)) return;
                var all = _owner.Controls.OfType<TabItem>().ToArray();
                int at = Array.IndexOf(all, this);
                if (at < 0) return;
                int target = e.KeyCode switch {
                    Keys.Home => 0, Keys.End => all.Length - 1,
                    Keys.Left => Math.Max(0, at - 1), _ => Math.Min(all.Length - 1, at + 1)
                };
                e.Handled = e.SuppressKeyPress = true;
                all[target]._face.Focus();
                all[target]._face.PerformClick();
            };
            _face.TextChanged += (_, _) => {
                _face.AccessibleName = _face.Text;
                _close.AccessibleName = "Close " + _face.Text;
                // The tab hover card supplies the title visually; accessibility name stays on the tab.
            };
            _face.MouseEnter+=(_,_)=>PreviewHoverChanged?.Invoke(true);
            _face.MouseLeave+=(_,_)=>PreviewHoverChanged?.Invoke(false);
            _face.MouseMove+=(_,e)=>{if(e.Button==MouseButtons.None)PreviewHoverChanged?.Invoke(true);};
            _face.MouseDown+=(_,_)=>PreviewPressed?.Invoke();
            _close.MouseEnter+=(_,_)=>PreviewHoverChanged?.Invoke(false);
            _owner._tips.SetToolTip(_close, "Close tab");
            _face.Enter += (_, _) => { UpdateClose(); _face.Invalidate(); };
            _face.Leave += (_, _) => { UpdateClose(); _face.Invalidate(); };
            Controls.Add(_face);
            Controls.Add(_close);
            _close.BringToFront();
            foreach (Control c in new Control[] { this, _face, _close }) {
                c.MouseEnter += (_, _) => SetHover(true);
                c.MouseLeave += (_, _) => {
                    if (!ClientRectangle.Contains(PointToClient(Cursor.Position))) SetHover(false);
                };
            }
            _face.MouseDown += (_, e) => {
                if (e.Button == MouseButtons.Middle) close();
                else if (e.Button == MouseButtons.Left) _press = e.Location;
            };
            _face.MouseUp += (_, _) => _press = null;
            _face.MouseMove += (_, e) => {
                if (e.Button != MouseButtons.Left || _press is not { } origin) return;
                var box = new Rectangle(origin.X - SystemInformation.DragSize.Width / 2,
                    origin.Y - SystemInformation.DragSize.Height / 2,
                    SystemInformation.DragSize.Width,SystemInformation.DragSize.Height);
                if (box.Contains(e.Location)) return;
                _press = null;
                _owner.BeginTabDrag(this);
            };
            _close.MouseDown += (_, e) => { if (e.Button == MouseButtons.Middle) close(); };
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (_close is null) return;
            int side = LogicalToDeviceUnits(18);
            _close.SetBounds(LogicalToDeviceUnits(5), (Height-side)/2, side, side);
            _close.BringToFront();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var state=e.Graphics.Save();
            e.Graphics.TranslateTransform(-Left,-Top);
            _owner.PaintGlass(e.Graphics);
            e.Graphics.Restore(state);
        }

        private void SetHover(bool enabled)
        {
            if (_over == enabled) return;
            _hoverFrom=_hoverLevel;
            _hoverStarted=GlassMotion.Now;
            _over = enabled;
            UpdateClose();
            _owner.RequestAnimation();
            _face.Invalidate();
        }

        internal void SetSelected(bool selected)
        {
            _selected = selected;
            UpdateClose();
            _owner.RequestAnimation();
            _face.Invalidate();
            if (_face.IsHandleCreated) _face.NotifySelectionChanged();
        }

        private void UpdateClose()
        {
            _close.Visible = _over || _face.Focused;
            _close.Invalidate();
        }

        // Each tab paints the separator on its right; its right neighbor has
        // equal say in suppressing it when selected or hovered.
        private const float DividerHoverCutoff=.08f;
        private bool SuppressDivider => _selected || _hoverLevel>=DividerHoverCutoff;
        private bool ShowTrailingDivider => !SuppressDivider &&
            _owner.Adjacent(this,1) is { SuppressDivider:false };

        internal static bool CheckDividersForFixture()
        {
            using var strip=new SafariTabStrip { Width=600 };
            var left=strip.CreateTab("Left",()=>{},()=>{});
            var middle=strip.CreateTab("Middle",()=>{},()=>{});
            var right=strip.CreateTab("Right",()=>{},()=>{});
            var last=strip.CreateTab("Last",()=>{},()=>{});
            strip.Controls.AddRange([left,middle,right,last]);
            if(!left.ShowTrailingDivider || !middle.ShowTrailingDivider ||
               !right.ShowTrailingDivider || last.ShowTrailingDivider)return false;
            strip.SelectItem(middle);
            if(left.ShowTrailingDivider || middle.ShowTrailingDivider || !right.ShowTrailingDivider)return false;
            strip.SelectItem(last);
            middle.SetHover(true);
            middle.Advance(animations:false);
            if(left.ShowTrailingDivider || middle.ShowTrailingDivider || right.ShowTrailingDivider)return false;
            middle.SetHover(false);
            middle.Advance(animations:false);
            if(!left.ShowTrailingDivider || !middle.ShowTrailingDivider || right.ShowTrailingDivider)return false;
            if(!strip.MoveTab(last,1) || left.ShowTrailingDivider || last.ShowTrailingDivider || !middle.ShowTrailingDivider)return false;
            strip.Controls.Remove(last);
            last.Dispose();
            return left.ShowTrailingDivider && middle.ShowTrailingDivider && !right.ShowTrailingDivider;
        }

        internal bool Advance(bool animations)
        {
            if (IsDisposed) return false;
            float oldH = _hoverLevel, oldR = _arrival;
            float target=_over?1:0;
            if(_hoverLevel!=target)
                _hoverLevel=animations?GlassMotion.Feedback(_hoverFrom,target,GlassMotion.Progress(_hoverStarted,GlassMotion.HoverMs)):target;
            if(_arrival<1)_arrival=animations?GlassMotion.Progress(_created,165):1;
            if (oldH != _hoverLevel || oldR != _arrival) { _face.Invalidate(); _close.Invalidate(); }
            if ((oldH<DividerHoverCutoff)!=(_hoverLevel<DividerHoverCutoff))
                _owner.Adjacent(this,-1)?._face.Invalidate();
            return _hoverLevel != (_over ? 1 : 0) || _arrival < 1;
        }


        private sealed class TabFace : Button
        {
            private readonly TabItem _tab;
            internal TabFace(TabItem tab)
            {
                _tab = tab;
                Cursor = Cursors.Hand;
                SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                         ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.Opaque, true);
            }

            protected override bool IsInputKey(Keys keyData) =>
                keyData is Keys.Left or Keys.Right or Keys.Home or Keys.End || base.IsInputKey(keyData);

            internal void NotifySelectionChanged() => AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);

            protected override AccessibleObject CreateAccessibilityInstance() => new TabAccessibility(this);

            private sealed class TabAccessibility(TabFace owner) : ControlAccessibleObject(owner)
            {
                public override AccessibleRole Role => AccessibleRole.PageTab;
                public override string DefaultAction => "Switch tab";
                public override void DoDefaultAction() => owner.PerformClick();
                public override AccessibleStates State => base.State | AccessibleStates.Selectable |
                    (owner._tab._selected ? AccessibleStates.Selected : AccessibleStates.None);
            }

            protected override void OnPaint(PaintEventArgs e)=>PaintTab(e.Graphics);

            internal void PaintTab(Graphics g)
            {
                var state=g.Save();
                g.TranslateTransform(-_tab.Left,-_tab.Top);
                _tab._owner.PaintGlass(g);
                g.Restore(state);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                var box=Rectangle.Inflate(ClientRectangle,-1,-2);
                if(box.Width<8 || box.Height<8) return;
                bool high=SystemInformation.HighContrast;
                bool selected=_tab._selected;
                if(!high && _tab._hoverLevel>.01f) {
                    bool light=_tab._owner.LightBackdrop;
                    float level=_tab._hoverLevel*(selected?.55f:1f);
                    using var hover=new SolidBrush(_tab._owner._safariGlass || _tab._owner._siteSelection
                        ? Color.FromArgb((int)(level*(light?20:24)),light?Color.Black:Color.White)
                        : LiquidMaterial.Hover(light,level));
                    using var outline=Pill(box);
                    g.FillPath(hover,outline);
                }
                if (_tab.ShowTrailingDivider) {
                    using var divider=new Pen(high ? SystemColors.GrayText : (_tab._owner._safariGlass?Color.FromArgb(23,_tab._owner.LightBackdrop?Color.Black:Color.White):Color.FromArgb(_tab._owner._siteSelection?13:32,190,207,244)));
                    g.DrawLine(divider,box.Right,box.Top+5,box.Right,box.Bottom-5);
                }

                int inset=LogicalToDeviceUnits(24);
                var content=Rectangle.Inflate(box,-inset,0);
                if (Width < LogicalToDeviceUnits(155)) content.Width += LogicalToDeviceUnits(14);
                Color ink=high ? (selected ? SystemColors.HighlightText : SystemColors.WindowText) :
                    _tab._owner.LightBackdrop ? Color.FromArgb(29,40,56) :
                    _tab._owner._safariGlass ? Color.FromArgb(247,247,247) :
                    Color.FromArgb(selected ? 248 : 224,selected ? 249 : 232,selected ? 255 : 245);
                const TextFormatFlags flags=TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.PreserveGraphicsTranslateTransform;
                int icon=LogicalToDeviceUnits(14), gap=LogicalToDeviceUnits(6);
                if(content.Width>icon+gap) {
                    const TextFormatFlags measure = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                    int titleWidth=TextRenderer.MeasureText(g,Text,Font,new Size(4096,box.Height),measure).Width;
                    int label=Math.Min(content.Width-icon-gap,titleWidth+3);
                    int x=content.Left+(content.Width-icon-gap-label)/2;
                    float reveal=GlassMotion.EaseInOut(_tab._arrival);
                    int y=box.Top+(box.Height-icon)/2+(int)MathF.Round((1-reveal)*LogicalToDeviceUnits(3));
                    _tab.PaintSiteIcon(g,new Rectangle(x,y,icon,icon),ink,Text=="Start Page");
                    var labelBox=new Rectangle(x+icon+gap,box.Top+(int)MathF.Round((1-reveal)*2),label,box.Height);
                    if(label>0) TextRenderer.DrawText(g,Text,Font,labelBox,ink,flags);
                }
                if(Focused && ShowFocusCues)
                    ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(box,-4,-3),ink,Base);
            }

            internal static void DrawPageIcon(Graphics g,Rectangle b,Color ink,bool start)
            {
                using var pen=new Pen(ink,1.05f) { LineJoin=LineJoin.Round };
                if (!start) {
                    g.DrawEllipse(pen,b);
                    g.DrawEllipse(pen,Rectangle.Inflate(b,-b.Width/3,0));
                    g.DrawLine(pen,b.Left,b.Top+b.Height/2,b.Right,b.Top+b.Height/2);
                    return;
                }
                var points=new PointF[10];
                float r=b.Width*.5f;
                for(int i=0;i<points.Length;i++) {
                    float angle=-MathF.PI/2+i*MathF.PI/5, distance=i%2==0 ? r : r*.45f;
                    points[i]=new PointF(b.Left+r+MathF.Cos(angle)*distance,b.Top+r+MathF.Sin(angle)*distance);
                }
                g.DrawPolygon(pen,points);
            }
        }

        private sealed class CloseFace : Button
        {
            private readonly TabItem item;
            internal CloseFace(TabItem owner) {
                item=owner;
                SetStyle(ControlStyles.UserPaint|ControlStyles.Opaque|ControlStyles.AllPaintingInWmPaint|
                    ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g=e.Graphics;
                var save=g.Save();
                g.TranslateTransform(-Left,-Top);
                item._face.PaintTab(g);
                g.Restore(save);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                float x=Width*.5f,y=Height*.5f,d=LogicalToDeviceUnits(3);
                using var pen=new Pen(SystemInformation.HighContrast ?
                    (item._selected ? SystemColors.HighlightText : SystemColors.WindowText) :
                    item._owner.LightBackdrop ? Color.FromArgb(34,48,65) : Color.FromArgb(222,233,247),1.35f) { StartCap=LineCap.Round,EndCap=LineCap.Round };
                g.DrawLine(pen,x-d,y-d,x+d,y+d);
                g.DrawLine(pen,x+d,y-d,x-d,y+d);
            }
        }
    }
}
