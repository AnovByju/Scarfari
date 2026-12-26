using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal sealed partial class StartSurface
{
    // The Edit panel keeps its full-size native controls and layout. Only a
    // short-lived, clipped rendering of that panel moves, using the same
    // spring and Gaussian timeline as the Downloads popover.
    private readonly AnimationPulse _editorPulse=new();
    private EditorMotionView? _editorMotionView;
    private bool _editorOpen,_editorSnapForFixture,_editorMotionPlacing;
    private bool _editorPulseBound,_editorDisposing,_editorPreparing;
    private Rectangle _editorFinalBounds,_editorLayoutBounds;
    private Point EditorLayoutLocation=>_editorLayoutBounds.Location;
    private Point _editorPivot;
    private Size _editorOwnerSize;
    private long _editorStarted;
    private double _editorPhase,_editorVelocity,_editorFrom,_editorVelocityFrom,_editorFrost,_editorFrostFrom;

    private bool EditorAnimating=>_editorMotionView is {HasFrames:true};
    private bool CanAnimateEditor=>!_editorSnapForFixture && !_editorDisposing && Visible &&
        GlassMotion.Enabled && PopupMaterial.AllowsTransparency;

    private void OpenEditor(bool animate)
    {
        if(_editorOpen)return;
        _editorOpen=true;
        if(EditorAnimating && animate && CanAnimateEditor && BeginEditorMotion(true))return;
        RevealSelectedSwatch();
        if(animate && CanAnimateEditor){
            // Lay out and print the real controls beyond the client edge. The
            // live HWND must never expose a full-size frame before the spring.
            _editorPreparing=true;
            try{
                PerformLayout();
                _options.Visible=true;
                _options.BringToFront();
                if(BeginEditorMotion(true))return;
            }finally{_editorPreparing=false;}
        }
        SnapEditor(true);
    }

    private bool BeginEditorMotion(bool opening)
    {
        if(!CanAnimateEditor)return false;
        if(!EditorAnimating){
            Bitmap? weak=null,strong=null;
            try{
                _editorFinalBounds=_editorPreparing?_editorLayoutBounds:_options.Bounds;
                _editorOwnerSize=ClientSize;
                if(_editorFinalBounds.Width<4 || _editorFinalBounds.Height<4 || (_editorPreparing && _options.Bounds.IntersectsWith(ClientRectangle)))return false;
                _editorPivot=new Point(Math.Clamp(_edit.Left+_edit.Width/2,_editorFinalBounds.Left,_editorFinalBounds.Right),_editorFinalBounds.Bottom-1);
                weak=_options.CaptureMotionFrame(true);
                strong=_options.CaptureMotionFrame(false);
                if(_editorPreparing && Environment.GetEnvironmentVariable("SCARFARI_QA_EDIT_FRAMES") is {Length:>0} capture){ weak.Save(Path.Combine(capture,"edit-weak.png"));strong.Save(Path.Combine(capture,"edit-strong.png")); }
                if(_editorMotionView is null){
                    _editorMotionView=new EditorMotionView(){Visible=false};
                    Controls.Add(_editorMotionView);
                }
                _editorMotionView.SetFrames(weak,strong,DeviceDpi,Px(10));
                weak=null;strong=null;
                _editorPhase=opening?0:1;_editorVelocity=0;_editorFrost=opening?0:1;
                _options.Visible=false;
                if(_editorPreparing)_options.Bounds=_editorFinalBounds;
                _editorMotionView.BringToFront();
            }catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException){
                weak?.Dispose();strong?.Dispose();_editorMotionView?.ClearFrames();return false;
            }
        }
        _editorOpen=opening;
        _editorFrom=_editorPhase;_editorVelocityFrom=_editorVelocity;_editorFrostFrom=_editorFrost;
        _editorStarted=GlassMotion.Now;
        PresentEditorFrame();
        if(!_editorPulseBound){_editorPulse.Tick+=(_,_)=>TickEditorMotion();_editorPulseBound=true;}
        _editorPulse.Start();
        return true;
    }

    private void TickEditorMotion()
    {
        if(!EditorAnimating || _editorDisposing){_editorPulse.Stop();return;}
        if(!Visible || ClientSize!=_editorOwnerSize || !GlassMotion.Enabled){SnapEditor(Visible && _editorOpen);return;}
        double seconds=GlassMotion.Elapsed(_editorStarted)/1000;
        (_editorPhase,_editorVelocity)=DownloadsRevealMotion.Sample(_editorFrom,_editorVelocityFrom,_editorOpen,seconds);
        _editorFrost=DownloadsRevealMotion.FrostTime(_editorFrostFrom,_editorOpen,seconds);
        if(seconds>=DownloadsRevealMotion.Duration){SnapEditor(_editorOpen);return;}
        PresentEditorFrame();
    }

    private void PresentEditorFrame()
    {
        if(_editorMotionView is not {HasFrames:true} view)return;
        _editorMotionPlacing=true;
        try{
            Rectangle before=view.Visible?view.Bounds:Rectangle.Empty;
            Rectangle next=DownloadsRevealMotion.Bounds(_editorFinalBounds,_editorPivot,_editorPhase);
            view.Present(next,DownloadsRevealMotion.Frost(_editorFrost),(float)DownloadsRevealMotion.SubtleFade(_editorPhase));
            if(!view.Visible)view.Visible=true;
            Rectangle damage=before.IsEmpty?next:Rectangle.Union(before,next);
            damage.Inflate(Px(12),Px(12));
            Invalidate(damage);
        }finally{_editorMotionPlacing=false;}
    }

    private void SnapEditor(bool open)
    {
        _editorPulse.Stop();
        _editorOpen=open;
        _editorMotionPlacing=true;
        try{
            if(_editorMotionView is {} view){view.Visible=false;view.ClearFrames();}
            _options.Visible=open;
        }finally{_editorMotionPlacing=false;}
        if(open){
            _options.BringToFront();PerformLayout();
            _favorites.Focus();
        }else{
            _options.ResetPopupScene();
            if(Visible)_edit.Focus();
        }
        Invalidate(true);
    }

    private void DisposeEditorMotion()
    {
        _editorDisposing=true;
        _editorPulse.Dispose();
        _editorMotionView?.ClearFrames();
    }

    private bool CheckEditorAnimationForFixture()
    {
        if(!CanAnimateEditor)return true;
        OpenEditor(true);_editorPulse.Stop();
        if(_editorMotionView is not {HasFrames:true} view || !Editing || _options.Visible)return false;
        var full=_editorFinalBounds;
        if(view.Bounds.Width!=DownloadsRevealMotion.Bounds(full,_editorPivot,0).Width ||
           view.Bounds.Bottom>_edit.Top || !view.HasGaussianLayers || !view.HasOpaqueThumbnail(_papers.OfType<WallpaperSwatch>().FirstOrDefault(tile=>tile.Mode==HomeAppearance.Pink)?.Bounds ?? Rectangle.Empty))return false;
        _editorPhase=.55;_editorFrost=.5;PresentEditorFrame();
        if(view.Bounds.Width>=full.Width || Math.Abs(view.Frost-.5f)>.001)return false;
        CloseEditor(true);_editorPulse.Stop();
        if(Editing || !EditorAnimating)return false;
        _editorPhase=DownloadsRevealMotion.CloseTarget+.02;_editorFrost=.04;PresentEditorFrame();
        if(view.Bounds.Width>full.Width*.14 || view.Bounds.Bottom>_edit.Top)return false;
        OpenEditor(true);_editorPulse.Stop();
        if(!Editing || Math.Abs(_editorFrom-(DownloadsRevealMotion.CloseTarget+.02))>.00001)return false;
        SnapEditor(true);
        if(!_options.Visible || _options.Bounds!=full || EditorAnimating)return false;
        SnapEditor(false);
        return !Editing && !_options.Visible && !EditorAnimating;
    }

    private sealed class EditorMotionView : Control
    {
        private Bitmap? _weak,_strong,_composite,_shadow;
        private int _pad,_radius;
        private float _frost,_alpha;
        internal bool HasFrames=>_weak is not null && _strong is not null;
        internal bool HasGaussianLayers=>_weak is not null && _strong is not null;
        internal float Frost=>_frost;
        internal bool HasOpaqueThumbnail(Rectangle r)
        {
            if(r.Width<10 || r.Height<10 || _weak is null || _strong is null)return true;
            r=Rectangle.Intersect(r,new Rectangle(Point.Empty,_weak.Size));
            if(r.Width<10 || r.Height<10)return false;
            var p=new Point(r.Left+r.Width/2,r.Top+r.Height/2);
            var a=_weak.GetPixel(p.X,p.Y);var b=_strong.GetPixel(p.X,p.Y);
            // The same opaque thumbnail must survive both Gaussian endpoints.
            return a.A==255 && b.A==255 && Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B)<8;
        }
        internal EditorMotionView()
        {
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|
                ControlStyles.OptimizedDoubleBuffer|ControlStyles.SupportsTransparentBackColor,true);
            SetStyle(ControlStyles.Selectable,false);
            BackColor=Color.Transparent;TabStop=false;
        }
        internal void SetFrames(Bitmap weak,Bitmap strong,int dpi,int radius)
        {
            ClearFrames();
            _weak=weak;_strong=strong;_radius=radius;
            _pad=PopupShadow.PaddingFor(dpi);
            _composite=new Bitmap(strong.Width,strong.Height);
            _shadow=PopupShadow.CreateRounded(strong.Size,radius,dpi);
        }
        internal void Present(Rectangle frame,float frost,float alpha)
        {
            _frost=frost;_alpha=alpha;
            Bounds=frame;
            using var shape=SafariSearchPopup.Round(ClientRectangle,
                Math.Max(1,(int)Math.Round(_radius*(double)Width/Math.Max(1,_strong?.Width??Width))));
            var prior=Region;Region=new Region(shape);prior?.Dispose();
            Invalidate();
        }
        internal void PaintShadow(Graphics g)
        {
            if(_shadow is null || _strong is null)return;
            float scale=Width/(float)_strong.Width;
            g.DrawImage(_shadow,new RectangleF(Left-_pad*scale,Top-_pad*scale,Width+2*_pad*scale,Height+2*_pad*scale));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if(_weak is null || _strong is null || _composite is null)return;
            using(var g=Graphics.FromImage(_composite)){
                g.CompositingMode=CompositingMode.SourceCopy;
                g.DrawImageUnscaled(_weak,0,0);
                g.CompositingMode=CompositingMode.SourceOver;
                using var frost=new ImageAttributes();
                frost.SetColorMatrix(new ColorMatrix{Matrix33=_frost});
                g.DrawImage(_strong,new Rectangle(Point.Empty,_strong.Size),0,0,_strong.Width,_strong.Height,GraphicsUnit.Pixel,frost);
            }
            using var alpha=new ImageAttributes();
            alpha.SetColorMatrix(new ColorMatrix{Matrix33=_alpha});
            alpha.SetWrapMode(WrapMode.TileFlipXY);
            e.Graphics.InterpolationMode=InterpolationMode.HighQualityBilinear;
            e.Graphics.DrawImage(_composite,ClientRectangle,0,0,_composite.Width,_composite.Height,GraphicsUnit.Pixel,alpha);
        }
        internal void ClearFrames()
        {
            _weak?.Dispose();_strong?.Dispose();_composite?.Dispose();_shadow?.Dispose();
            _weak=_strong=_composite=_shadow=null;
        }
        protected override void Dispose(bool disposing){if(disposing)ClearFrames();base.Dispose(disposing);}
    }
}
