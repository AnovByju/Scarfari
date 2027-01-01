using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal sealed record SafariOverviewEntry(object Key, string Title, string Address, Image? Preview,
    bool Selected, Action Activate, Action Close);

internal sealed partial class SafariTabOverview : Panel
{
    private readonly List<SafariOverviewEntry> _entries = [];
    private readonly List<Tile> _tiles = [];
    private readonly ScrollField _grid;
    private readonly SearchField _search;
    private readonly MotionCanvas _motionCanvas;
    private readonly Label _heading, _empty;
    private readonly AnimationPulse _motion=new();
    private HomeAppearance _appearance, _cachedAppearance;
    private int _wallpaperRevision;
    private Bitmap? _blurred;
    private ChromePalette _backdropPalette;
    private Action? _add;
    private long _animationStart, _firstFrameDeadline, _refreshPeriod;
    // The original spring settled in about 340/236 ms on the 144 Hz reference
    // display. Integrate in wall time so 60/120/144 Hz preserve that motion.
    private const double SpringReferenceHz=144;
    private float _velocity;
    private float _animationPhase=1;
    private object? _motionPreviewKey;
    internal Action<float>? MotionFrameForFixture;
    internal bool? MotionOverrideForFixture;
    internal float CurrentPhaseForFixture=>_animationPhase;
    internal bool MotionRunningForFixture=>_motion.Enabled;
    private Action? _dismiss;
    private bool _layouting, _replacing, _interactiveMotion;
    private bool _motionSurfaceActive,_focusSearchAfterMotion;
    internal bool MotionSurfaceIsolatedForFixture=>_motionSurfaceActive && _motionCanvas.Visible &&
         !_grid.Visible && !_heading.Visible && !_search.Visible && !_selectionBar.Visible;
    internal bool GridRestoredForFixture=>!_motionSurfaceActive && !_motionCanvas.Visible &&
        _grid.Visible && _search.Visible;
    private void SetMotionSurface(bool active)
    {
        if(_motionSurfaceActive==active)return;
        _motionSurfaceActive=active;
        SuspendLayout();
        try{
            if(active){
                // A single opaque HWND owns every pixel of the transition.
                // Native tile/scroll/search children otherwise preserve old
                // framebuffer pixels while their OnPaint is being skipped.
                _motionCanvas.Visible=true;
                _motionCanvas.BringToFront();
                _grid.Visible=false;_heading.Visible=false;
                _search.Visible=false;_selectionBar.Visible=false;
            }else{
                _grid.Visible=true;_search.Visible=true;
                _heading.Visible=_batchSelection.Count==0;
                _selectionBar.Visible=_batchSelection.Count>0;
                // Paint real controls while the motion cover remains in
                // front, then reveal them together (never one tile at a time).
                if(Visible && _grid.IsHandleCreated){
                    _grid.Invalidate(true);_search.Invalidate(true);
                    WindowChrome.PaintStartFrame(_grid.Handle);
                    WindowChrome.PaintStartFrame(_search.Handle);
                }
                _motionCanvas.Visible=false;
                if(Visible && _focusSearchAfterMotion){_focusSearchAfterMotion=false;_search.Input.Focus();}
            }
        }finally{ResumeLayout(false);}
    }
    private float _motionTo=1;
    private int Pi(int value) => LogicalToDeviceUnits(value);
    private bool HighContrast => SystemInformation.HighContrast;
    private ChromePalette _palette=ChromePalette.Home;
    private ChromePalette Palette => _palette;
    private bool Dark => !Palette.Light;
    private Color Ink => HighContrast ? SystemColors.WindowText : Dark ? Color.FromArgb(243,246,252) : Color.FromArgb(30,40,56);
    private Color Muted => HighContrast ? SystemColors.GrayText : Dark ? Color.FromArgb(180,189,208) : Color.FromArgb(69,82,103);
    private Color Chrome => HighContrast ? SystemColors.Window : _palette.Frame;
    private Color SearchSurface => LiquidMaterial.FieldFace(_palette);
    private Color NeutralHover => Dark ? Color.FromArgb(32,255,255,255) : Color.FromArgb(26,0,0,0);

    internal SafariTabOverview()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw,true);
        AccessibleName = "Tab overview";
        _grid = new ScrollField(this) { AccessibleName = "Open tabs", AutoScroll = true, TabStop = false };
        _heading = new Label {
            Text = "All Tabs", Font = new Font("Segoe UI Semibold",12), TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true, BackColor = Color.Transparent, TabStop = false
        };
        _search = new SearchField(this) { TabIndex = 0 };
        _motionCanvas = new MotionCanvas(this) { Visible=false,TabStop=false };
        Visible = false;
        _empty = new Label {
            Text = "No matching tabs", AutoEllipsis = true, TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI",10), BackColor = Color.Transparent, TabStop = false, Visible = false
        };
        _search.Input.TextChanged += (_,_) => { if (!_replacing) Rebuild(); };
        _search.Input.KeyDown += (_,e) => {
            if (e.KeyCode == Keys.Escape && _search.Input.TextLength > 0) {
                _search.Input.Clear(); e.Handled = e.SuppressKeyPress = true;
            } else if (e.KeyCode == Keys.Enter && FilteredEntryCount == 1) {
                _tiles[0].PerformClick(); e.Handled = e.SuppressKeyPress = true;
            } else if (e.KeyCode == Keys.Down && _tiles.Count > 0) {
                _tiles[0].Focus(); e.Handled = e.SuppressKeyPress = true;
            }
        };
        Controls.Add(_grid);
        Controls.Add(_heading);
        Controls.Add(_search);
        Controls.Add(_motionCanvas);
        _grid.Controls.Add(_empty);
        InitializeInput();
        _motion.Tick += (_,_) => AdvanceMotion();
    }

    private void AdvanceMotion()
    {
        long now=Stopwatch.GetTimestamp();
        // A slow native view handoff must not consume the first frame.
        if (_animationStart==0) {
            if(now<_firstFrameDeadline) { PaintMotionFrame(); return; }
            _animationStart=now;
        }
        long elapsed=now-_animationStart;
        if(_refreshPeriod>0 && elapsed<_refreshPeriod/2)return;
        _animationStart=now;
        // True elapsed-time integration so 60/120/144 Hz stay consistent even
        // when a frame is missed. Cap only extreme debugger/suspend pauses.
        double steps=Math.Min(150,elapsed*1000.0/Stopwatch.Frequency)*SpringReferenceHz/1000;
        bool settled=AdvancePickerElapsed(ref _animationPhase,ref _velocity,_motionTo,steps);
        if(!settled) {
            PaintMotionFrame();
            return;
        }
        var done=_dismiss;
        // Hide the overview as a unit. Hiding the canvas first can expose
        // a partially repainted grid for one compositor frame.
        if (done is not null) {
            _motion.Stop();
            _dismiss=null;
            done();
            return;
        }
        StopAnimation(_motionTo);
        PaintMotionFrame();
    }

    internal int EntryCount => _entries.Count;
    internal bool CheckPreviewQualityForFixture(object active,object background)
    {
        var sharp=_entries.FirstOrDefault(e=>ReferenceEquals(e.Key,active))?.Preview;
        var low=_entries.FirstOrDefault(e=>ReferenceEquals(e.Key,background))?.Preview;
        return sharp!=null && low!=null && Math.Max(sharp.Width,sharp.Height)>540 &&
               Math.Max(low.Width,low.Height)<=540;
    }

    internal int VisibleCardCount => _tiles.Count;
    internal int RenderedColumnCount => _tiles.Count == 0 ? 0 : _tiles.Count(tile => tile.Top == _tiles[0].Top);
    internal void ActivateFirstForCheck() => ActivateEntryForSmoke(0);
    internal bool CheckSearchForFixture()
    {
        if (_entries.Count == 0) return false;
        string original = _search.Input.Text;
        try {
            _search.Input.Text = "scarfari-fixture-" + Guid.NewGuid().ToString("N");
            bool empty = FilteredEntryCount == 0 && _tiles.Count == 0;
            _search.Input.Clear();
            return empty && FilteredEntryCount == _entries.Count && _tiles.Count == _entries.Count + 1;
        } finally { _search.Input.Text = original; }
    }
    private bool ShouldAnimate => !HighContrast && (MotionOverrideForFixture ?? GlassMotion.Enabled);
    internal void DismissAnimated(Action complete,object? previewKey=null)
    {
        if (!Visible || !ShouldAnimate) { complete(); return; }
        if (_dismiss is not null) return;
        _focusSearchAfterMotion=false;
        if ((_motion.Enabled || _interactiveMotion) && !ReferenceEquals(_motionPreviewKey ?? _entries.FirstOrDefault(e=>e.Selected)?.Key,previewKey))
            ReleaseMotionCards();
        _motionPreviewKey=previewKey;
        TransitionTo(0,complete);
    }

    internal void TrackPinch(float phase,object? previewKey=null)
    {
        if (!ShouldAnimate) return;
        var key=previewKey??_entries.FirstOrDefault(e=>e.Selected)?.Key;
        if(!ReferenceEquals(key,_motionPreviewKey)){
            _motionPreviewKey=key;
            ReleaseMotionCards();
        }
        _interactiveMotion=true;
        _dismiss=null;
        _motion.Stop();
        _animationStart=0;
        _animationPhase=Math.Clamp(phase,0,1);
        _velocity=0;
        SetMotionSurface(true);
        PaintMotionFrame();
    }

    internal void SettlePinchOpen()
    {
        if (!_interactiveMotion) return;
        if (!ShouldAnimate) { StopAnimation(1); PaintMotionFrame(); return; }
        TransitionTo(1);
    }

    internal void PresentMotion(bool animate,bool reversing)
    {
        if (!animate || !ShouldAnimate) {
            StopAnimation(1);
            PaintMotionFrame();
            return;
        }
        if (!reversing) { _motionPreviewKey=null; StopAnimation(0); }
        TransitionTo(1);
    }

    internal int FilteredEntryCount => _tiles.Count(t => t.Entry is not null);
    internal void ActivateEntryForSmoke(int index) => _tiles.Where(t => t.Entry is not null).ElementAt(index).PerformClick();
    internal void FocusSearch(){if(_motionSurfaceActive)_focusSearchAfterMotion=true;else _search.Input.Focus();}

    internal void SetEntries(IEnumerable<SafariOverviewEntry> entries, Action add,
        HomeAppearance appearance = HomeAppearance.Pastel, bool animate = true, ChromePalette? palette = null, bool resetSearch = false)
    {
        _replacing = true;
        try {
            DisposeEntries();
            _entries.AddRange(entries);
            _appearance = appearance;
            _palette=palette ?? (appearance==HomeAppearance.Dark ? ChromePalette.Default : ChromePalette.Home);
            _add = add;
            _heading.ForeColor = Ink;
            _empty.ForeColor = Muted;
            _search.UpdatePalette();
            if (animate || resetSearch) _search.Input.Clear();
            Rebuild();
            Invalidate(true);
            if (animate) PresentMotion(animate:true,reversing:false);
        } finally { _replacing = false; }
    }

    internal void ClearEntries()
    {
        _replacing = true;
        try {
            StopAnimation(1);
            _motionPreviewKey=null;
            _focusSearchAfterMotion=false;
            _add = null;
            _batchSelection.Clear();
            _batchAnchor=null;
            UpdateBatch();
            DisposeEntries();
            _search.Input.Clear();
            _empty.Visible = false;
            _grid.AutoScrollMinSize = Size.Empty;
            _grid.AutoScrollPosition = Point.Empty;
            _blurred?.Dispose();
            _blurred=null;
        } finally { _replacing = false; }
    }

    private void DisposeEntries()
    {
        DisposeTiles();
        var images = new HashSet<Image>(ReferenceEqualityComparer.Instance);
        foreach (var entry in _entries) if (entry.Preview is { } image && images.Add(image)) image.Dispose();
        _entries.Clear();
    }

    private void DisposeTiles()
    {
        ReleaseMotionCards();
        foreach (var tile in _tiles) tile.Dispose();
        _tiles.Clear();
    }

    private void Rebuild()
    {
        _grid.SuspendLayout();
        try {
            DisposeTiles();
            _grid.AutoScrollPosition = Point.Empty;
            var query = _search.Input.Text.Trim();
            foreach (var entry in _entries) {
                if (query.Length > 0 && !entry.Title.Contains(query,StringComparison.CurrentCultureIgnoreCase)
                    && !entry.Address.Contains(query,StringComparison.OrdinalIgnoreCase)) continue;
                AddTile(new Tile(this,entry,entry.Activate,_tiles.Count));
            }
            if (query.Length == 0 && _add is { } add) AddTile(new Tile(this,null,add,_tiles.Count));
            _empty.Visible = _tiles.Count == 0;
            PruneBatch();
            PlaceTiles();
        } finally { _grid.ResumeLayout(false); }
    }

    private void AddTile(Tile tile)
    {
        _tiles.Add(tile);
        _grid.Controls.Add(tile);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) StopAnimation(1);
    }

    private void StopAnimation(float phase)
    {
        _animationStart = 0;
        _interactiveMotion=false;
        _motionTo=_animationPhase=phase;
        _velocity=0;
        bool showingCards=_motionSurfaceActive && phase==1;
        SetMotionSurface(false);
        _motionHeader?.Dispose();
        _motionHeader=null;
        if (showingCards) _grid.Invalidate(true);
        _headerAttrs?.Dispose();
        _headerAttrs=null;
        ReleaseMotionCards();
        _dismiss = null;
        _motion.Stop();
    }

    private void PaintMotionFrame()
    {
        if (_motion.Enabled || _interactiveMotion) { _motionCanvas.Invalidate();return; }
        foreach (var tile in _tiles)
            if (!tile.IsDisposed && _grid.ClientRectangle.IntersectsWith(tile.Bounds)) tile.Invalidate(true);
    }

    private void TransitionTo(float target,Action? complete=null)
    {
        _dismiss=complete;
        bool fromPinch=_interactiveMotion;
        _interactiveMotion=false;
        _motionTo=target;
        // A reversal only changes the destination. Keep the current velocity,
        // canvas and first-paint state until the new destination is reached.

        if (_motion.Enabled) {
            if (_animationStart!=0) _animationStart=Stopwatch.GetTimestamp();
            return;
        }
        if (_animationPhase==target) {
            StopAnimation(target);
            complete?.Invoke();
            PaintMotionFrame();
            return;
        }
        _animationStart=0;
        var timing=new CompositionTiming { Size=CompositionTiming.ByteSize };
        _refreshPeriod=DwmGetCompositionTimingInfo(0,ref timing)==0 ? timing.RefreshPeriod : 0;
        _firstFrameDeadline=Stopwatch.GetTimestamp()+(fromPinch ? 0 : Stopwatch.Frequency/2);
        SetMotionSurface(true);
        _motion.Start();
        PaintMotionFrame();
    }

    internal void PaintHandoffFrame()
    {
        if((_motion.Enabled || _interactiveMotion) && _motionCanvas.Visible)_motionCanvas.Update();
    }

    internal bool MotionCoversViewportForFixture => _motionCanvas.Bounds==ClientRectangle;
    private Bitmap? _motionHeader;
    private Bitmap? MotionHeader()
    {
        if(_motionHeader is not null)return _motionHeader;
        int height=_grid.Top;
        if(Width<2 || height<2 || (long)Width*height>500_000)return null;
        var strip=new Bitmap(Width,height,PixelFormat.Format32bppPArgb);
        try {
            using(var g=Graphics.FromImage(strip))DrawBackdrop(g);
            if(_batchSelection.Count==0)_heading.DrawToBitmap(strip,_heading.Bounds);
            _search.DrawToBitmap(strip,_search.Bounds);
            if(_batchSelection.Count>0) _selectionBar.DrawToBitmap(strip,_selectionBar.Bounds);
            return _motionHeader=strip;
        } catch {strip.Dispose();throw;}
    }
    private static float HeaderReveal(float phase)
    {
        float t=Math.Clamp((phase-.22f)/.66f,0,1);
        return t*t*(3-2*t);
    }
    private ImageAttributes? _headerAttrs;
    private readonly ColorMatrix _headerMatrix=new();
    private void PaintMotionHeader(Graphics g,float phase)
    {
        float alpha=HeaderReveal(phase);
        if(alpha==0 || MotionHeader() is not {} strip)return;
        var area=new Rectangle(Point.Empty,strip.Size);
        _headerAttrs??=new ImageAttributes();
        _headerMatrix.Matrix33=alpha;
        _headerAttrs.SetColorMatrix(_headerMatrix);
        g.DrawImage(strip,area,0,0,strip.Width,strip.Height,GraphicsUnit.Pixel,_headerAttrs);
    }

    private float Progress() => _animationPhase;

    // The already diffuse 34 x 23 backdrop needs fewer samples than the
    // text and thumbnails. Keep their combined bytes below the old full raster.
    private readonly Dictionary<Tile,Bitmap> _motionCards=new();
    private long _cardBytes;
    private void ReleaseMotionCards()
    {
        foreach (var image in _motionCards.Values) image.Dispose();
        _motionCards.Clear();
        _cardBytes=0;
    }

    private Bitmap? MotionCard(Tile tile,bool anchored)
    {
        if (_motionCards.TryGetValue(tile,out var found)) return found;
        if (HighContrast || _blurred is null || _appearance==HomeAppearance.Dark || tile.Width<=0 || tile.Height<=0) return null;
        long budget=4L*((long)Width*(Height-_grid.Top)-(long)_blurred.Width*_blurred.Height);
        long bytes=4L*tile.Width*tile.Height;
        if (_cardBytes+bytes>budget) return null;
        var image=new Bitmap(tile.Width,tile.Height,PixelFormat.Format32bppPArgb);
        try {
            using var painter=Graphics.FromImage(image);
            painter.TranslateTransform(-tile.Left,-tile.Top-_grid.Top);
            painter.DrawImage(_blurred,ClientRectangle);
            painter.ResetTransform();
            tile.DrawAt(painter,paintBackdrop:false,anchoredPreview:anchored,rasterizing:true);
            _motionCards.Add(tile,image);
        } catch { image.Dispose(); throw; }
        _cardBytes+=bytes;
        return image;
    }

    // Opaque motion images only. Copy directly into the existing WinForms
    // back buffer, restoring the DC before any managed drawing resumes.
    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        internal uint size;
        internal int width,height;
        internal ushort planes,bits;
        internal uint compression,imageSize;
        internal int xPels,yPels;
        internal uint used,important;
    }
    [DllImport("gdi32.dll")] private static extern int SaveDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool RestoreDC(nint dc,int saved);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(nint dc,int mode);
    [DllImport("gdi32.dll")] private static extern int ExtSelectClipRgn(nint dc,nint region,int mode);
    [DllImport("gdi32.dll")] private static extern int StretchDIBits(nint dc,int x,int y,int w,int h,
        int sx,int sy,int sw,int sh,nint data,ref BitmapHeader bitmap,uint usage,uint op);

    private static bool Blit(Graphics g,Bitmap image,Rectangle dest,bool clipped=false,bool background=false)
    {
        var format=image.PixelFormat;
        if (format is not (PixelFormat.Format24bppRgb or PixelFormat.Format32bppArgb or PixelFormat.Format32bppPArgb)) return false;
        var source=new Rectangle(Point.Empty,image.Size);
        int depth=Image.GetPixelFormatSize(format);
        var pixels=image.LockBits(source,ImageLockMode.ReadOnly,format);
        try {
            if (pixels.Stride!=((source.Width*depth/8+3)&~3)) return false;
            var header=new BitmapHeader { size=40,width=source.Width,height=-source.Height,planes=1,bits=(ushort)depth };
            using var clip=clipped ? g.Clip : null;
            nint region=clip?.GetHrgn(g) ?? 0;
            try {
                nint dc=g.GetHdc();
                int saved=SaveDC(dc);
                try {
                    if (saved==0 || (region!=0 && ExtSelectClipRgn(dc,region,1)==0)) return false;
                    // The diffuse backdrop only needs pixel replication. Keep
                    // halftone filtering for moving text and page thumbnails.
                    if (dest.Size!=source.Size) SetStretchBltMode(dc,background ? 3 : 4);
                    return StretchDIBits(dc,dest.X,dest.Y,dest.Width,dest.Height,
                        0,0,source.Width,source.Height,pixels.Scan0,ref header,0,0xcc0020)>0;
                } finally {
                    if (saved!=0) RestoreDC(dc,saved);
                    g.ReleaseHdc(dc);
                }
            } finally { if (region!=0) clip!.ReleaseHrgn(region); }
        } finally { image.UnlockBits(pixels); }
    }

    private void DrawMotionScene(Graphics g)
    {
        float phase=Progress();
        if (HighContrast || _appearance==HomeAppearance.Dark || !BackdropReady ||
            !Blit(g,_blurred!,ClientRectangle,background:true))DrawBackdrop(g);
        PaintMotionHeader(g,phase);
        var selected=_tiles.FirstOrDefault(t=>_grid.ClientRectangle.IntersectsWith(t.Bounds) &&
            t.Entry is { Preview:not null } entry &&
            (_motionPreviewKey is null ? entry.Selected : ReferenceEquals(entry.Key,_motionPreviewKey)));
        foreach (var tile in _tiles) {
            if (!_grid.ClientRectangle.IntersectsWith(tile.Bounds)) continue;
            var transform=g.Save();
            g.TranslateTransform(tile.Left+_grid.Left,tile.Top+_grid.Top);
            // Draw the selected card's final shell, but only one instance of
            // its page: the same image travels to or from the thumbnail.
            bool anchored=ReferenceEquals(tile,selected);
            tile.DrawAt(g,paintBackdrop:false,anchoredPreview:anchored,cached:MotionCard(tile,anchored));
            g.Restore(transform);
        }
        if (selected?.Entry?.Preview is { } image) {
            var card=RectangleF.Inflate(selected.Bounds,-Pi(3),-Pi(3));
            int header=Pi(31);
            RectangleF target=new(card.X,card.Y+header,card.Width,card.Height-header);
            // The source page includes the space occupied by the grid header.
            // Preserve its original origin at the handoff to the live page.
            target.Offset(0,_grid.Top);
            var (aperture,frame)=PreviewTransform(ClientSize,target,image.Size,phase);
            if (aperture.Width>1 && aperture.Height>1) {
                var transform=g.Save();
                g.SetClip(aperture,CombineMode.Intersect);
                var rounded=new RectangleF(aperture.X,aperture.Y-header*phase,aperture.Width,aperture.Height+header*phase);
                using var outline=Rounded(rounded,Math.Max(.01F,Pi(12)*phase));
                g.SetClip(outline,CombineMode.Intersect);
                if (!frame.Contains(aperture)) {
                    using var floor=new SolidBrush(Palette.Frame);
                    g.FillRectangle(floor,aperture);
                }
                if (image is not Bitmap bitmap || !Blit(g,bitmap,Rectangle.Round(frame),clipped:true)) {
                    using var attrs=new ImageAttributes();
                    attrs.SetWrapMode(WrapMode.TileFlipXY);
                    g.InterpolationMode=InterpolationMode.Bilinear;
                    g.DrawImage(image,Rectangle.Round(frame),0,0,image.Width,image.Height,GraphicsUnit.Pixel,attrs);
                }
                g.Restore(transform);
            }
        }
        MotionFrameForFixture?.Invoke(phase);
        if (_animationStart==0) _animationStart=Stopwatch.GetTimestamp();
    }

    private static (RectangleF Aperture,RectangleF Frame) PreviewTransform(Size viewport,RectangleF target,Size source,float phase)
    {
        static float Mix(float a,float b,float t)=>a+(b-a)*t;
        var aperture=new RectangleF(Mix(0,target.X,phase),Mix(0,target.Y,phase),
            Mix(viewport.Width,target.Width,phase),Mix(viewport.Height,target.Height,phase));
        float fullScale=Math.Max(viewport.Width/(float)source.Width,viewport.Height/(float)source.Height);
        float cardScale=Math.Min(target.Width/source.Width,target.Height/source.Height);
        float scale=Mix(fullScale,cardScale,phase);
        float w=source.Width*scale,h=source.Height*scale;
        return (aperture,new RectangleF(aperture.Left+(aperture.Width-w)/2,aperture.Top+(aperture.Height-h)/2,w,h));
    }

    private sealed class MotionCanvas : Control
    {
        private readonly SafariTabOverview _owner;
        internal MotionCanvas(SafariTabOverview owner) {
            _owner=owner;
            SetStyle(ControlStyles.Opaque|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|
                ControlStyles.UserPaint|ControlStyles.ResizeRedraw,true);
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            _owner.DrawMotionScene(e.Graphics);
            // A slow paint may already have used a refresh. Let the next
            // WM_PAINT run without waiting for a worker to wake on a busy
            // CPU. An earlier compositor tick wins if one is already queued.
            long painted=_owner._animationStart;
            if (_owner._motion.Enabled && _owner._refreshPeriod>0 &&
                Stopwatch.GetTimestamp()-painted>=_owner._refreshPeriod) {
                BeginInvoke((Action)(()=>{
                    if (_owner._motion.Enabled && _owner._animationStart==painted)
                        _owner.AdvanceMotion();
                }));
            }
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==WindowChrome.HitTestMessage) { m.Result=new IntPtr(-1); return; } // HTTRANSPARENT
            base.WndProc(ref m);
        }
    }

    // Packed DWM_TIMING_INFO from dwmapi.h. Only read qpcRefreshPeriod.
    [StructLayout(LayoutKind.Explicit,Pack=1,Size=CompositionTiming.ByteSize)]
    private struct CompositionTiming
    {
        internal const int ByteSize=292;
        [FieldOffset(0)] internal uint Size;
        [FieldOffset(12)] internal long RefreshPeriod;
    }
    [DllImport("dwmapi.dll",ExactSpelling=true)]
    private static extern int DwmGetCompositionTimingInfo(nint hwnd,ref CompositionTiming timing);

    // Safari 27.2 VisualTabPickerTransitionAnimator, non-interactive branch.
    // One step per display refresh. Both speed and remaining distance
    // must settle, with a tighter tolerance when the grid remains visible.
    private static bool AdvancePicker(ref float position,ref float velocity,float target)
    {
        float acceleration=.05f*(target-position)-.45f*velocity;
        velocity+=acceleration;
        position+=velocity;
        float tolerance=target==0 ? .01f : .001f;
        return Math.Abs(velocity)<=tolerance && Math.Abs(target-position)<=tolerance;
    }

    private static bool AdvancePickerElapsed(ref float position,ref float velocity,float target,double steps)
    {
        // A fractional power of the original damped spring's transition
        // matrix. At a whole step this is exactly the reference spring.
        const double r1=.8618033988749895,r2=.6381966011250105;
        double p1=Math.Pow(r1,steps),p2=Math.Pow(r2,steps);
        double a=(p1-p2)/(r1-r2),b=(r1*p2-r2*p1)/(r1-r2);
        double x=position-target,v=velocity;
        position=(float)(target+a*(.95*x+.55*v)+b*x);
        velocity=(float)(a*(-.05*x+.55*v)+b*v);
        float tolerance=target==0 ? .01f : .001f;
        return Math.Abs(velocity)<=tolerance && Math.Abs(target-position)<=tolerance;
    }

    internal static bool CheckMotionForFixture()
    {
        static bool Near(float actual,float expected)=>Math.Abs(actual-expected)<.000001f;
        float position=0,velocity=0;
        for(int i=1;i<=49;i++){
            float prior=position;
            if(AdvancePicker(ref position,ref velocity,1)!=(i==49) || position<=prior || position>1)return false;
            if(i==1 && !Near(position,.05f) || i==5 && !Near(position,.37887502f) ||
                i==15 && !Near(position,.85066569f) || i==49 && !Near(position,.99904633f))return false;
        }
        position=1;velocity=0;
        for(int i=1;i<=34;i++){
            float prior=position;
            if(AdvancePicker(ref position,ref velocity,0)!=(i==34) || position>=prior || position<0)return false;
            if(i==6){
                float p=position,v=velocity;
                AdvancePicker(ref p,ref v,1);
                if(!Near(p,.52531874f))return false;
                AdvancePicker(ref p,ref v,1);
                if(!Near(p,.53843439f))return false;
            }
        }
        if(!Near(position,.00887708f))return false;
        // Equal wall-time samples agree regardless of the monitor cadence.
        float slow=0,sv=0,fast=0,fv=0;
        for(int i=0;i<20;i++)AdvancePickerElapsed(ref slow,ref sv,1,2.4);
        for(int i=0;i<40;i++)AdvancePickerElapsed(ref fast,ref fv,1,1.2);
        return Math.Abs(slow-fast)<.00001f && Math.Abs(sv-fv)<.00001f;
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        if (_layouting || _grid is null) return;
        _layouting = true;
        _motionHeader?.Dispose();
        _motionHeader=null;
        ReleaseMotionCards();
        try {
            int padding = Pi(Width>=Pi(950)?50:24), available = Math.Max(40,Width-padding*2);
            int contentWidth = Math.Min(Pi(1560),available);
            int left = (Width-contentWidth)/2;
            int searchWidth = Math.Min(Pi(220),Math.Max(Pi(116),contentWidth/2));
            _heading.SetBounds(left,Pi(12),Math.Max(18,contentWidth-searchWidth-Pi(14)),Pi(33));
            _search.SetBounds(left+contentWidth-searchWidth,Pi(12),searchWidth,Pi(33));
            PlaceSelectionBar(_heading.Left,_heading.Top,_heading.Width,_heading.Height);
            _grid.SetBounds(0,Pi(52),Width,Math.Max(0,Height-Pi(52)));
            _motionCanvas.Bounds=ClientRectangle;
            PlaceTiles();
        } finally { _layouting = false; }
    }

    private void PlaceTiles()
    {
        int padding=Pi(_grid.Width>=Pi(950)?50:24),gap=Pi(21),top=Pi(15);
        int available=Math.Max(40,_grid.Width-padding*2);
        int content=Math.Min(Pi(1560),available);
        int capacity=content>=Pi(800)?3:content>=Pi(450)?2:1;
        int columns=Math.Clamp(_tiles.Count,1,capacity);
        int rows=(_tiles.Count+columns-1)/columns;
        var preview=_entries.Select(entry=>entry.Preview).FirstOrDefault(image=>image is not null);
        double previewRatio=preview is null?.67:Math.Clamp(preview.Height/(double)preview.Width,.58,.76);
        int cardWidth=Math.Min(Pi(498),Math.Max(40,(content-gap*(capacity-1))/capacity));
        int cardHeight=Math.Max(Pi(115),(int)Math.Round(cardWidth*previewRatio)+Pi(34));
        bool scroll=top+rows*(cardHeight+gap)+Pi(16)>_grid.Height;
        int centerWidth=_grid.Width-(scroll ? SystemInformation.VerticalScrollBarWidth : 0);
        if(scroll) {
            content=Math.Min(Pi(1560),Math.Max(40,centerWidth-padding*2));
            cardWidth=Math.Min(Pi(498),Math.Max(40,(content-gap*(capacity-1))/capacity));
            cardHeight=Math.Max(Pi(115),(int)Math.Round(cardWidth*previewRatio)+Pi(34));
        }
        var origin=_grid.AutoScrollPosition;
        _grid.AutoScrollMinSize=new Size(0,rows==0?0:top+rows*(cardHeight+gap)+Pi(16));
        for(int n=0;n<_tiles.Count;n++){
            int row=n/columns;
            int left=Math.Max(0,_heading.Left);
            _tiles[n].SetBounds(origin.X+left+(n%columns)*(cardWidth+gap),
                origin.Y+top+row*(cardHeight+gap),cardWidth,cardHeight);
        }
        _empty.SetBounds(0,Pi(72),_grid.Width,Pi(37));
    }

    private void DrawBackdrop(Graphics g)
    {
        // Fill in overview coordinates; Graphics.Clear ignores the transform of
        // a child card and can expose the black backing of an opaque Button.
        if(Width<=0 || Height<=0)return;
        if(HighContrast){g.FillRectangle(SystemBrushes.Window,ClientRectangle);return;}
        if(_appearance!=HomeAppearance.Dark) PaintBlurredWallpaper(g);
        else PaintWash(g);
    }

    private void PaintWash(Graphics g)
    {
        var top=Dark?ChromePalette.Mix(_palette.Frame,Color.FromArgb(22,39,62),.53f):
            ChromePalette.Mix(_palette.Face,Color.FromArgb(181,212,232),.38f);
        var bottom=Dark?ChromePalette.Mix(_palette.Frame,Color.FromArgb(14,23,36),.57f):
            ChromePalette.Mix(_palette.Frame,Color.FromArgb(208,229,225),.48f);
        int alpha=_appearance==HomeAppearance.Dark?255:Dark?151:92;
        using var wash=new LinearGradientBrush(ClientRectangle,Color.FromArgb(alpha,top),
            Color.FromArgb(alpha,bottom),LinearGradientMode.Vertical);
        g.FillRectangle(wash,ClientRectangle);
    }

    private Size BackdropSize=>new((Width+1)/2,(Height+1)/2);
    private bool BackdropReady=>_blurred is not null && _blurred.Size==BackdropSize &&
        _backdropPalette==_palette && _cachedAppearance==_appearance && _wallpaperRevision==StartWallpaper.Revision;

    private void PaintBlurredWallpaper(Graphics g)
    {
        if (!BackdropReady) {
            ReleaseMotionCards();
            var rasterSize=BackdropSize;
            _blurred?.Dispose();
            _blurred = null;
            _cachedAppearance = _appearance;
            _backdropPalette=_palette;
            _wallpaperRevision=StartWallpaper.Revision;
            using var small = new Bitmap(34,23,PixelFormat.Format24bppRgb);
            for (int y=0;y<small.Height;y++) for(int x=0;x<small.Width;x++) {
                float u=(x+.5F)/small.Width,v=(y+.5F)/small.Height;
                var a=StartWallpaper.At(u,v,_appearance);
                var b=StartWallpaper.At(u-.026F,v,_appearance);
                var c=StartWallpaper.At(u+.026F,v,_appearance);
                var d=StartWallpaper.At(u,v-.037F,_appearance);
                var e=StartWallpaper.At(u,v+.037F,_appearance);
                small.SetPixel(x,y,Color.FromArgb((2*a.R+b.R+c.R+d.R+e.R)/6,
                    (2*a.G+b.G+c.G+d.G+e.G)/6,(2*a.B+b.B+c.B+d.B+e.B)/6));
            }
            if ((long)Width*Height>12_000_000) {
                DrawSmooth(g,small);
                PaintWash(g);
                return;
            }
            // Composite the stationary wallpaper and wash just once. The same
            // raster is shared by the animation canvas, cards and search field.
            _blurred=new Bitmap(rasterSize.Width,rasterSize.Height,PixelFormat.Format32bppPArgb);
            using var painter=Graphics.FromImage(_blurred);
            painter.ScaleTransform((float)rasterSize.Width/Width,(float)rasterSize.Height/Height);
            DrawSmooth(painter,small);
            PaintWash(painter);
        }
        var saved=g.Save();
        g.InterpolationMode=InterpolationMode.Bilinear;
        g.PixelOffsetMode=PixelOffsetMode.Half;
        using var edges=new ImageAttributes();
        edges.SetWrapMode(WrapMode.TileFlipXY);
        var raster=_blurred!;
        g.DrawImage(raster,ClientRectangle,0,0,raster.Width,raster.Height,GraphicsUnit.Pixel,edges);
        g.Restore(saved);

        void DrawSmooth(Graphics target, Bitmap small)
        {
            var state=target.Save();
            target.InterpolationMode=InterpolationMode.HighQualityBicubic;
            using var attrs=new ImageAttributes();
            attrs.SetWrapMode(WrapMode.TileFlipXY);
            target.DrawImage(small,ClientRectangle,0,0,small.Width,small.Height,GraphicsUnit.Pixel,attrs);
            target.Restore(state);
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e) => DrawBackdrop(e.Graphics);

    protected override void Dispose(bool disposing)
    {
        if (disposing) {
            ClearEntries();
            _motion.Dispose(); _blurred?.Dispose();
            _actions.Dispose();
            _heading.Font.Dispose();
            _empty.Font.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class ScrollField(SafariTabOverview owner) : Panel
    {
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var state=e.Graphics.Save();
            e.Graphics.TranslateTransform(-Left,-Top);
            owner.DrawBackdrop(e.Graphics);
            e.Graphics.Restore(state);
        }
    }

    internal sealed class OverviewSearchInput : TextBox
    {
        [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal Func<Color>? CueInk { get; set; }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            bool printing=m.Msg is 0x0317 or 0x0318;
            if(m.Msg!=0x000F && !printing || printing && m.WParam==0)return;
            if(TextLength!=0 || !IsHandleCreated || IsDisposed || CueInk is not { } cue)return;
            using var g=printing?Graphics.FromHdc(m.WParam):Graphics.FromHwnd(Handle);
            var bounds=Rectangle.Inflate(ClientRectangle,-LogicalToDeviceUnits(3),0);
            TextRenderer.DrawText(g,"Search Tabs",Font,bounds,cue(),TextFormatFlags.NoPrefix|
                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|
                TextFormatFlags.PreserveGraphicsTranslateTransform|TextFormatFlags.PreserveGraphicsClipping);
        }
    }

    private sealed class SearchField : Panel
    {
        private readonly SafariTabOverview _owner;
        internal readonly OverviewSearchInput Input = new() {
            BorderStyle=BorderStyle.None, AccessibleName="Search Tabs",
            Font=new Font("Segoe UI",9.5F), TabIndex=0, MaxLength=256
        };
        internal SearchField(SafariTabOverview owner)
        {
            _owner=owner;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer,true);
            Controls.Add(Input);
            TabStop=false;
            MouseDown+=(_,_)=>Input.Focus();
            Input.CueInk=()=>_owner.Muted;
            Input.GotFocus+=(_,_)=>Invalidate(true);
            Input.LostFocus+=(_,_)=>Invalidate(true);
            UpdatePalette();
        }
        internal void UpdatePalette()
        {
            Input.BackColor=_owner.SearchSurface;
            Input.ForeColor=_owner.Ink;
            Invalidate(true);
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int inset=_owner.Pi(31);
            Input.SetBounds(inset,(Height-Input.PreferredHeight)/2,Math.Max(1,Width-inset-_owner.Pi(12)),Input.PreferredHeight);
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var state=e.Graphics.Save();
            e.Graphics.TranslateTransform(-Left,-Top);
            _owner.DrawBackdrop(e.Graphics);
            e.Graphics.Restore(state);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var box=RectangleF.Inflate(ClientRectangle,-1.5F,-1.5F);
            if (box.Width<4||box.Height<4) return;
            using var silhouette=Rounded(box,box.Height/2);
            SavedGlassPaint.Shadow(g,box,DeviceDpi);
            using(var fill=new SolidBrush(_owner.SearchSurface))g.FillPath(fill,silhouette);
            if(Input.Focused || _owner.HighContrast) LiquidMaterial.Rim(g,silhouette,box,_owner.Palette,focused:Input.Focused);
            else {using var border=new Pen(Color.FromArgb(_owner.Dark?38:32,_owner.Ink));g.DrawPath(border,silhouette);}
            float u=_owner.Pi(13), y=Height/2F, d=_owner.Pi(8);
            using var pen=new Pen(_owner.Muted,1.25F) { StartCap=LineCap.Round,EndCap=LineCap.Round };
            g.DrawEllipse(pen,u,y-d/2,d,d);
            g.DrawLine(pen,u+d*.82F,y+d*.30F,u+d*1.22F,y+d*.70F);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) Input.Font.Dispose();
            base.Dispose(disposing);
        }
    }

    private sealed class Tile : Button
    {
        private readonly SafariTabOverview _owner;
        private readonly Button? _close;
        private bool _mouseOver;
        private readonly Font _label = new("Segoe UI Semibold",9F), _domain = new("Segoe UI",9F);
        internal SafariOverviewEntry? Entry { get; }
        internal Tile(SafariTabOverview owner, SafariOverviewEntry? entry, Action activate, int index)
        {
            _owner=owner; Entry=entry;
            SetStyle(ControlStyles.UserPaint | ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer,true);
            AccessibleRole=AccessibleRole.PushButton;
            AccessibleName=entry is null ? "New tab" : "Activate "+entry.Title;
            FlatStyle=FlatStyle.Flat;
            FlatAppearance.BorderSize=0;
            Cursor=Cursors.Hand;
            TabIndex=index+1;
            Click+=(_,_)=>owner.ActivateCard(entry,activate,ModifierKeys);
            MouseEnter+=(_,_)=>{_mouseOver=true;Invalidate(true);};
            MouseLeave+=(_,_)=>{_mouseOver=false;Invalidate(true);};
            GotFocus+=(_,_)=>Invalidate();
            LostFocus+=(_,_)=>Invalidate();
            if (entry is not null) {
                _close=new CloseTile(owner,this) { AccessibleName="Close "+entry.Title, TabIndex=0 };
                ContextMenuStrip=owner._actions;
                _close.Click+=(_,_)=>{ if(owner._dismiss is null && !owner._closingBatch) entry.Close(); };
                Controls.Add(_close);
            }
        }
        internal void UpdateBatchState()
        {
            if(Entry is { } entry) AccessibleDescription=_owner.IsBatchSelected(entry) ? "Selected for tab actions" : entry.Selected ? "Current tab" : null;
            Invalidate(true);
        }
        internal Button? CloseControl => _close;
        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (_close is { } close) {
                int d=_owner.Pi(24);
                close.SetBounds(_owner.Pi(9),_owner.Pi(7),d,d);
            }
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            DrawAt(e.Graphics);
        }
        internal void DrawAt(Graphics g,bool paintBackdrop=true,bool anchoredPreview=false,
            bool rasterizing=false,Bitmap? cached=null)
        {
            var state=g.Save();
            if(paintBackdrop) {
                var backing=g.Save();
                g.TranslateTransform(-Left,-Top-_owner._grid.Top);
                _owner.DrawBackdrop(g);
                g.Restore(backing);
            }
            g.SmoothingMode=SmoothingMode.AntiAlias;
            float progress=anchoredPreview || rasterizing ? 1F : _owner.Progress();
            var card=RectangleF.Inflate(ClientRectangle,-_owner.Pi(3),-_owner.Pi(3));
            if (card.Width<12||card.Height<12) { g.Restore(state); return; }
            if (progress<1F) {
                // Keep card geometry and hit targets stable while the whole grid
                // settles together. The movement is bounded inside the tile.
                float cx=card.Left+card.Width/2F, cy=card.Top+card.Height/2F;
                float scale=.9F+.1F*progress;
                g.TranslateTransform(cx,cy+_owner.Pi(9)*(1F-progress));
                g.ScaleTransform(scale,scale);
                g.TranslateTransform(-cx,-cy);
            }
            if (cached is not null) {
                var bounds=new PointF[] { PointF.Empty,new PointF(Width,Height) };
                g.TransformPoints(CoordinateSpace.Device,CoordinateSpace.World,bounds);
                var dest=Rectangle.Round(RectangleF.FromLTRB(bounds[0].X,bounds[0].Y,bounds[1].X,bounds[1].Y));
                if (!Blit(g,cached,dest)) {
                    g.InterpolationMode=InterpolationMode.Bilinear;
                    g.DrawImage(cached,ClientRectangle,0,0,Width,Height,GraphicsUnit.Pixel);
                }
            }
            else if (Entry is null) PaintAdd(g,card);
            else PaintEntry(g,card,Entry,anchoredPreview);
            int veilAlpha=(int)(128*(1-progress));
            if (veilAlpha>0 && !_owner.HighContrast) {
                using var shape=Rounded(card,_owner.Pi(14));
                using var veil=new SolidBrush(Color.FromArgb(veilAlpha,_owner.Chrome));
                g.FillPath(veil,shape);
            }
            g.Restore(state);
        }
        private void PaintAdd(Graphics g,RectangleF card)
        {
            using var path=Rounded(card,_owner.Pi(14));
            var palette=_owner.Palette;
            SavedGlassPaint.Shadow(g,card,DeviceDpi,_owner.Pi(14));
            if(_owner.HighContrast)g.FillPath(SystemBrushes.Window,path);
            else {
                using var fill=new SolidBrush(Color.FromArgb(_owner.Dark?112:150,palette.Face));
                g.FillPath(fill,path);
                if(_mouseOver || Focused){using var hover=new SolidBrush(_owner.NeutralHover);g.FillPath(hover,path);}
            }
            if(_owner.HighContrast || Focused)LiquidMaterial.Rim(g,path,card,palette,focused:Focused);
            else {using var border=new Pen(Color.FromArgb(_owner.Dark?38:32,_owner.Ink));g.DrawPath(border,path);}
            float x=card.Left+card.Width/2,y=card.Top+card.Height/2,d=_owner.Pi(card.Width>=_owner.Pi(250)?22:16);
            using var pen=new Pen(_owner.Ink,Math.Max(2,_owner.Pi(2))){StartCap=LineCap.Round,EndCap=LineCap.Round};
            g.DrawLine(pen,x-d,y,x+d,y);g.DrawLine(pen,x,y-d,x,y+d);
        }
        private void PaintEntry(Graphics g,RectangleF card,SafariOverviewEntry entry,bool anchoredPreview)
        {
            int labelHeight=_owner.Pi(31);
            var header=new RectangleF(card.Left,card.Top,card.Width,labelHeight);
            RectangleF thumb=new(card.Left,header.Bottom,card.Width,card.Height-labelHeight);
            using var outer=Rounded(card,_owner.Pi(12));
            SavedGlassPaint.Shadow(g,card,DeviceDpi,_owner.Pi(12));
            var clip=g.Save();
            g.SetClip(outer,CombineMode.Intersect);
            if(_owner.HighContrast)g.FillRectangle(SystemBrushes.Window,header);
            else {
                using var titleMatte=new SolidBrush(_owner.Palette.Face);
                g.FillRectangle(titleMatte,header);
            }
            var thumbClip=g.Save();
            g.SetClip(thumb,CombineMode.Intersect);
            if (entry.Preview is { } image) {
                using var mat=new SolidBrush(_owner.HighContrast?SystemColors.Window:_owner.Palette.Frame);
                g.FillRectangle(mat,thumb);
                if(!anchoredPreview) DrawImageContained(g,image,thumb,!_owner._motionSurfaceActive);
            } else PaintPlaceholder(g,thumb,entry);
            g.Restore(thumbClip);
            bool batch=_owner.IsBatchSelected(entry);
            bool hovered=_mouseOver || (_close?.ClientRectangle.Contains(_close.PointToClient(MousePosition)) ?? false);
            if (batch || entry.Selected || Focused || hovered) {
                using var band=new SolidBrush(batch || Focused ? LiquidMaterial.Selection(!_owner.Dark) : _owner.NeutralHover);
                if (!_owner.HighContrast && (batch || hovered || Focused)) g.FillRectangle(band,header);
            }
            g.Restore(clip);
            if(batch || Focused || _owner.HighContrast)
                LiquidMaterial.Rim(g,outer,card,_owner.Palette,focused:batch||Focused,focusWidth:batch?2.2f:1.6f);
            else {using var border=new Pen(Color.FromArgb(_owner.Dark?38:32,_owner.Ink));g.DrawPath(border,outer);}
            if((entry.Selected || hovered) && !_owner.HighContrast && !Focused && !batch) {
                using var hover=new Pen(entry.Selected && !hovered ? Color.FromArgb(_owner.Dark?100:105,_owner.Ink) :
                    Color.FromArgb(178,_owner.Ink),entry.Selected?1.35F:1.2F);
                g.DrawPath(hover,outer);
            }
            if(batch) {
                var check=new RectangleF(card.Right-_owner.Pi(28),card.Top+_owner.Pi(5),_owner.Pi(21),_owner.Pi(21));
                using var fill=new SolidBrush(LiquidMaterial.SelectionSolid(!_owner.Dark));
                using var mark=new Pen(_owner.HighContrast?SystemColors.HighlightText:Color.White,1.6F){StartCap=LineCap.Round,EndCap=LineCap.Round};
                g.FillEllipse(fill,check);
                g.DrawLines(mark,[new PointF(check.X+check.Width*.25F,check.Y+check.Height*.52F),
                    new PointF(check.X+check.Width*.43F,check.Y+check.Height*.69F),new PointF(check.X+check.Width*.76F,check.Y+check.Height*.33F)]);
            }
            int inset=_owner.Pi(36);
            var label=new Rectangle((int)header.Left+inset,(int)header.Top,Math.Max(4,(int)header.Width-2*inset),labelHeight);
            var title=entry.Title.Equals("Start Page",StringComparison.OrdinalIgnoreCase) ? "☆  "+entry.Title : entry.Title;
            TextRenderer.DrawText(g,title,_label,label,_owner.Ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.PreserveGraphicsClipping |
                TextFormatFlags.PreserveGraphicsTranslateTransform);
        }
        private void PaintPlaceholder(Graphics g,RectangleF thumb,SafariOverviewEntry entry)
        {
            string? host=Uri.TryCreate(entry.Address,UriKind.Absolute,out var uri) ? uri.Host : null;
            using var background=new SolidBrush(_owner.HighContrast ? SystemColors.Window : _owner.Dark
                ? Color.FromArgb(37,44,58) : Color.FromArgb(220,231,241));
            g.FillRectangle(background,thumb);
            if (string.IsNullOrWhiteSpace(host) && entry.Title.Equals("Start Page",StringComparison.OrdinalIgnoreCase) && !_owner.HighContrast && _owner._appearance!=HomeAppearance.Dark) {
                var frame=Rectangle.Round(thumb);
                StartWallpaper.Paint(g,frame,frame,_owner._appearance);
                using var icon=new SolidBrush(Color.FromArgb(185,252,253,255));
                float size=Math.Clamp(thumb.Width/14,6,18);
                for(int i=0;i<5;i++) {
                    var tile=new RectangleF(thumb.Left+thumb.Width/2+(i-2.5F)*(size+3),thumb.Top+thumb.Height/2-size/2,size,size);
                    using var path=Rounded(tile,3F);
                    g.FillPath(icon,path);
                }
            } else {
                TextRenderer.DrawText(g,host ?? "Preview unavailable",_domain,Rectangle.Round(RectangleF.Inflate(thumb,-8,-5)),_owner.Muted,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }
        }
        private static void DrawImageContained(Graphics g,Image image,RectangleF target,bool finished)
        {
            float scale=Math.Min(target.Width/image.Width,target.Height/image.Height);
            float width=image.Width*scale,height=image.Height*scale;
            var box=new RectangleF(target.Left+(target.Width-width)/2,target.Top+(target.Height-height)/2,width,height);
            using var edges=new ImageAttributes();
            edges.SetWrapMode(WrapMode.TileFlipXY);
            g.InterpolationMode=finished ? InterpolationMode.HighQualityBicubic : InterpolationMode.Bilinear;
            g.DrawImage(image,Rectangle.Round(box),0,0,image.Width,image.Height,GraphicsUnit.Pixel,edges);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { _label.Dispose(); _domain.Dispose(); }
            base.Dispose(disposing);
        }
    }

    private sealed class CloseTile : Button
    {
        private readonly SafariTabOverview _owner;
        private readonly Tile _tile;
        private bool _hover;
        internal CloseTile(SafariTabOverview owner,Tile tile)
        {
            _owner=owner;_tile=tile;
            FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer,true);
            Cursor=Cursors.Hand;
            MouseEnter+=(_,_)=>{_hover=true;Invalidate();};
            MouseLeave+=(_,_)=>{_hover=false;Invalidate();};
            GotFocus+=(_,_)=>Invalidate();
            LostFocus+=(_,_)=>Invalidate();
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            var state=g.Save();
            g.TranslateTransform(-Left,-Top);
            _tile.DrawAt(g);
            g.Restore(state);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            float phase=_owner.Progress();
            if (phase<.22F && !Focused) return;
            var chip=Rectangle.Inflate(ClientRectangle,-2,-2);
            using var fill=new SolidBrush(_owner.HighContrast ? SystemColors.Window :
                Focused ? LiquidMaterial.Selection(!_owner.Dark) : _hover ? _owner.NeutralHover : Color.Transparent);
            var glyph=Focused || _owner.HighContrast ? _owner.Ink :
                Color.FromArgb((int)(255*Math.Clamp((phase-.22F)/.78F,0F,1F)),_owner.Ink);
            using var pen=new Pen(glyph,1.2F) { StartCap=LineCap.Round,EndCap=LineCap.Round };
            if(_hover || Focused || _owner.HighContrast)g.FillEllipse(fill,chip);
            if(Focused || _owner.HighContrast)g.DrawEllipse(pen,chip);
            float x=Width/2F,y=Height/2F,d=_owner.Pi(4);
            g.DrawLine(pen,x-d,y-d,x+d,y+d);g.DrawLine(pen,x+d,y-d,x-d,y+d);
        }
    }

    private static GraphicsPath Rounded(RectangleF rect,float radius)
    {
        var path=new GraphicsPath();
        float d=Math.Min(Math.Min(rect.Width,rect.Height),Math.Max(1,radius*2));
        path.AddArc(rect.Left,rect.Top,d,d,180,90);
        path.AddArc(rect.Right-d,rect.Top,d,d,270,90);
        path.AddArc(rect.Right-d,rect.Bottom-d,d,d,0,90);
        path.AddArc(rect.Left,rect.Bottom-d,d,d,90,90);
        path.CloseFigure();
        return path;
    }
}
