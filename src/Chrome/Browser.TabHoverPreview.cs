using System.Drawing.Drawing2D;

internal sealed partial class Browser
{
    // Meridian: 600 ms dwell, then a 115 ms top-anchored reveal.
    private const int TabPreviewDwell=600, TabPreviewRevealMs=115;
    private readonly System.Windows.Forms.Timer _tabHoverTimer=new() {Interval=TabPreviewDwell};
    private Tab? _hoverPreviewTab;
    private TabHoverCard? _tabHoverCard;
    private long _previewBlockUntil;
    private bool _hoverPreviewHooked;

    private void WireTabHoverPreview(Tab tab)
    {
        if(!_hoverPreviewHooked){
            _hoverPreviewHooked=true;
            _tabHoverTimer.Tick+=(_,_)=>{_tabHoverTimer.Stop();ShowTabHoverPreview();};
            _tabs.VisibleChanged+=(_,_)=>{if(!_tabs.Visible)DismissTabHoverPreview(reset:true);};
            _tabs.MouseLeave+=(_,_)=>{if(!_tabs.ClientRectangle.Contains(_tabs.PointToClient(Cursor.Position)))DismissTabHoverPreview(reset:true);};
            _tabs.LocationChanged+=(_,_)=>DismissTabHoverPreview(reset:true);
            _tabs.SizeChanged+=(_,_)=>DismissTabHoverPreview(reset:true);
            Deactivate+=(_,_)=>DismissTabHoverPreview(reset:true);
            LocationChanged+=(_,_)=>DismissTabHoverPreview(reset:true);
            FormClosed+=(_,_)=>{DismissTabHoverPreview(reset:true);_tabHoverTimer.Dispose();};
        }
        tab.Strip.PreviewHoverChanged+=over=>{
            if(over)QueueTabHoverPreview(tab);
            else if(_hoverPreviewTab==tab)DismissTabHoverPreview(reset:!_tabs.ClientRectangle.Contains(_tabs.PointToClient(Cursor.Position)));
        };
        tab.Strip.PreviewPressed+=()=>{
            _previewBlockUntil=Environment.TickCount64+450;
            DismissTabHoverPreview(reset:false);
        };
        tab.Strip.Disposed+=(_,_)=>{if(_hoverPreviewTab==tab)DismissTabHoverPreview(reset:true);};
    }

    private void QueueTabHoverPreview(Tab tab)
    {
        if(_hoverPreviewTab==tab || Environment.TickCount64<_previewBlockUntil)return;
        DismissTabHoverPreview(reset:false);
        if(!_tabs.Visible || _showOverview || _overviewClosing || !_items.Contains(tab) || HasPrivateTab(tab))return;
        _hoverPreviewTab=tab;
        _tabHoverTimer.Interval=TabPreviewDwell;
        _tabHoverTimer.Start();
    }

    private void ShowTabHoverPreview()
    {
        if(_showOverview || _overviewClosing || _sidebarMotion.Enabled || _inNativeSizeMove ||
           _suggestions.Visible || _home.Editing || _addressMenu?.Visible==true ||
           !_tabs.Visible || _hoverPreviewTab is not {} tab || !_items.Contains(tab) ||
           tab.Strip.IsDisposed || !tab.Strip.Label.ClientRectangle.Contains(tab.Strip.Label.PointToClient(Cursor.Position)) ||
           MouseButtons!=MouseButtons.None || HasPrivateTab(tab) || tab.RendererStopped) return;
        Bitmap? image=null;
        if(tab.ShowsSharedStart) {
            if(_overviewHomePreview is {} start) image=(Bitmap)start.Clone();
            else if(_home.Visible && _home.Width>30 && _home.Height>30 && (long)_home.Width*_home.Height<=4_500_000){
                using var view=new Bitmap(_home.Width,_home.Height);
                _home.DrawToBitmap(view,_home.ClientRectangle);
                image=Thumbnail(view);
            }
        } else image=CopyCachedOverviewWebsite(tab);
        var bounds=tab.Strip.RectangleToScreen(tab.Strip.ClientRectangle);
        var card=new TabHoverCard(image,tab.ShowsSharedStart ? "Start Page" : tab.Label.Text,bounds,DeviceDpi,_toolbar.Palette,
            Cursor.Position,RectangleToScreen(ClientRectangle),image is null && tab!=DisplayedTab ?
                "Open this tab to refresh its preview" : "Waiting for the page to render");
        _tabHoverCard=card;
        card.Show(this);
        card.BeginReveal();
        if(image is null && tab==DisplayedTab && GetPreviewIdentity(tab) is {} identity)BeginInvoke((Action)(() => {
            if(_tabHoverCard!=card || _hoverPreviewTab!=tab || !CanCaptureTabPreview(identity) ||
                (long)tab.Host.Width*tab.Host.Height>4_500_000)return;
            using var frame=tab.CaptureResizeFrame();
            if(frame is null || !HasPaintedViewport(frame) || !CanCaptureTabPreview(identity))return;
            SaveWebsitePreview(identity,frame);
            // SaveWebsitePreview refreshes the open card.
        }));
    }

    private void DismissTabHoverPreview(bool reset)
    {
        _tabHoverTimer.Stop();
        _hoverPreviewTab=null;
        if(_tabHoverCard is {} card){
            _tabHoverCard=null;
            card.Dispose();
        }
        if(reset)_previewBlockUntil=0;
    }

    private sealed class TabHoverCard : Form
    {
        private Bitmap? _image;
        private readonly string _title,_emptyText;
        private readonly ChromePalette _palette;
        private readonly AnimationPulse _animation=new();
        private readonly PopupShadow _shadow=new();
        private int _revealedHeight;
        private readonly Rectangle _target;
        private readonly int _dpi,_footer,_radius;
        private readonly bool _animate;
        private long _start;
        protected override bool ShowWithoutActivation=>true;
        protected override CreateParams CreateParams {
            get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80;return p;}
        }
        internal TabHoverCard(Bitmap? image,string title,Rectangle tab,int dpi,ChromePalette palette,
            Point? pointer=null,Rectangle? viewport=null,string? emptyText=null)
        {
            _image=image;_title=title;_dpi=dpi;_palette=palette;_emptyText=emptyText??"Preview unavailable";
            _animate=GlassMotion.Enabled;
            _footer=P(36); _radius=P(12);
            FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;DoubleBuffered=true;
            StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;
            Text="Tab preview: "+title;AccessibleName=Text;
            var work=Screen.FromRectangle(tab).WorkingArea;
            if(viewport is {} browser) {
                var intersect=Rectangle.Intersect(work,browser);
                if(intersect.Width>=P(156) && intersect.Height>=P(136))work=intersect;
            }
            int w=Math.Min(P(292),work.Width-2*P(8));
            // Match the cached view's aspect instead of letterboxing it.
            int body=PreviewBodyHeight(w,work.Height-P(62),P(88),image?.Size);
            int h=body+_footer;
            Point anchor=pointer ?? new Point(tab.Left+tab.Width/2,tab.Top+tab.Height/2);
            int x=Math.Clamp(anchor.X-w/2,work.Left+P(7),work.Right-w-P(7));
            int y=Math.Max(tab.Bottom+P(4),anchor.Y+P(8));
            if(y+h+P(7)>work.Bottom && tab.Top-h-P(5)>=work.Top)y=tab.Top-h-P(5);
            y=Math.Clamp(y,work.Top+P(7),Math.Max(work.Top+P(7),work.Bottom-h-P(7)));
            _target=new(x,y,w,h);
            Bounds=_target;
            ApplyReveal(_animate?0:1);
            _animation.Tick+=(_,_)=>{
                float t=GlassMotion.Progress(_start,TabPreviewRevealMs);
                ApplyReveal(t);
                if(t>=1)_animation.Stop();
            };
        }
        internal void BeginReveal(){if(_animate){_start=GlassMotion.Now;_animation.Start();}}
        private int P(int px)=>(int)Math.Round(px*_dpi/96.0);
        internal void SetImage(Bitmap? image)
        {
            if(image is null)return;
            _image?.Dispose();_image=image;Invalidate();
        }
        internal static float RevealInset(float t,int height,int first)
        {
            // Same 0%, 72%, 100% bottom-inset keyframes and cubic-bezier
            // (.18,.73,.31,1) as Meridian's ChromeEase. No opacity or position shift.
            static double Bezier(double a,double b,double s) {
                double u=1-s;
                return 3*u*u*s*a+3*u*s*s*b+s*s*s;
            }
            static float Ease(float x) {
                if(x<=0 || x>=1)return x;
                double lo=0,hi=1;
                for(int i=0;i<15;i++) {
                    double mid=(lo+hi)*.5;
                    if(Bezier(.18,.31,mid)<x)lo=mid;else hi=mid;
                }
                return (float)Bezier(.73,1,(lo+hi)*.5);
            }
            float start=Math.Max(0,height-first);
            if(t<.72f)return start+(.35f-start)*Ease(Math.Clamp(t/.72f,0,1));
            return .35f*(1-Ease(Math.Clamp((t-.72f)/.28f,0,1)));
        }
        private void ApplyReveal(float t)
        {
            int shown=Math.Clamp(Height-(int)Math.Round(RevealInset(t,Height,P(14))),1,Height);
            using var shape=SafariSearchPopup.Round(ClientRectangle,_radius);
            var clip=new Region(shape);
            clip.Intersect(new Rectangle(0,0,Width,shown));
            var prior=Region;Region=clip;prior?.Dispose();_revealedHeight=shown;UpdateShadow();
        }
        private void UpdateShadow()
        {
            if(!Visible || !IsHandleCreated || _revealedHeight<6){_shadow.Dispose();return;}
            var visible=new Rectangle(0,0,Width,_revealedHeight);
            using var shape=SafariSearchPopup.Round(visible,_radius);
            _shadow.Show(this,shape,_radius,visibleBounds:visible);
        }
        protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(_shadow is not null)UpdateShadow();}
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x84){m.Result=-1;return;} // HTTRANSPARENT: this is a passive preview.
            if(m.Msg==0x21){m.Result=3;return;} // MA_NOACTIVATE
            base.WndProc(ref m);
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g=e.Graphics;
            var pixels=new Rectangle(0,0,Width,Height-_footer);
            bool contrast=SystemInformation.HighContrast;
            Color titleBg=contrast?SystemColors.Window:_palette.Light?Color.FromArgb(243,245,249):Color.FromArgb(19,23,31);
            Color titleInk=contrast?SystemColors.WindowText:_palette.Light?Color.FromArgb(27,33,43):Color.WhiteSmoke;
            g.Clear(titleBg);
            if(_image is {} page) {
                // Late-arriving or unusually tall/wide images fill the same
                // body, with a small aspect-preserving crop and no blank rim.
                var source=PreviewSource(page.Size,pixels.Size);
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                using var edges=new System.Drawing.Imaging.ImageAttributes();
                edges.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(page,pixels,source.X,source.Y,source.Width,source.Height,GraphicsUnit.Pixel,edges);
            } else {
                TextRenderer.DrawText(g,_emptyText,Font,pixels,titleInk,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
            }
            using var text=new Font("Segoe UI",10,FontStyle.Bold);
            TextRenderer.DrawText(g,_title,text,new Rectangle(P(12),pixels.Bottom,Width-2*P(12),_footer),titleInk,
                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            using var pen=new Pen(contrast?SystemColors.WindowText:Color.FromArgb(_palette.Light?35:68,titleInk)){Alignment=PenAlignment.Inset};
            using var shape=SafariSearchPopup.Round(ClientRectangle,_radius);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.DrawPath(pen,shape);
        }
        internal static int PreviewBodyHeight(int width,int maxHeight,int minHeight,Size? image)
        {
            double height=image is {Width:>0,Height:>0} size ? width*(double)size.Height/size.Width : width*.66;
            return Math.Max(1,Math.Min(maxHeight,Math.Max(minHeight,(int)Math.Round(height))));
        }
        internal static RectangleF PreviewSource(Size image,Size target)
        {
            float scale=Math.Max(target.Width/(float)image.Width,target.Height/(float)image.Height);
            float w=Math.Min(image.Width,target.Width/scale),h=Math.Min(image.Height,target.Height/scale);
            // Center horizontally, preserve the top of the webpage vertically.
            return new RectangleF((image.Width-w)/2,0,w,h);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){_shadow.Dispose();_animation.Dispose();_image?.Dispose();}
            base.Dispose(disposing);
        }
    }

    private bool CheckHoverPreviewFixture()
    {
        if(TabPreviewDwell!=600 || TabPreviewRevealMs!=115 ||
           TabHoverCard.RevealInset(0,228,14)!=214 || TabHoverCard.RevealInset(1,228,14)!=0 ||
           Math.Abs(TabHoverCard.RevealInset(.72f,228,14)-.35f)>.01f ||
           TabHoverCard.RevealInset(.5f,228,14)>34 ||
           TabHoverCard.PreviewBodyHeight(300,300,88,new Size(1440,900))!=188 ||
           TabHoverCard.PreviewBodyHeight(300,220,88,new Size(400,800))!=220)return false;
        var wide=TabHoverCard.PreviewSource(new Size(1440,900),new Size(300,165));
        var tall=TabHoverCard.PreviewSource(new Size(400,800),new Size(300,165));
        if(Math.Abs(wide.Height-792)>1 || wide.Y!=0 || Math.Abs(tall.Height-220)>1 || tall.Y!=0)return false;
        using var source=new Bitmap(400,250);
        using(var canvas=Graphics.FromImage(source))canvas.Clear(Color.CornflowerBlue);
        using var card=new TabHoverCard(new Bitmap(source),"Start Page",new Rectangle(200,40,210,32),96,ChromePalette.Default);
        using var output=new Bitmap(card.Width,card.Height);
        card.DrawToBitmap(output,card.ClientRectangle);
        var atPage=output.GetPixel(card.Width/2,card.Height/3);
        var atTop=output.GetPixel(card.Width/2,4);
        var atSide=output.GetPixel(4,card.Height/3);
        var footer=output.GetPixel(card.Width-14,card.Height-11);
        // A delayed wider frame must also paint to the top and side edges.
        var late=new Bitmap(800,250);
        using(var canvas=Graphics.FromImage(late))canvas.Clear(Color.CornflowerBlue);
        card.SetImage(late);
        card.DrawToBitmap(output,card.ClientRectangle);
        var lateTop=output.GetPixel(card.Width/2,4);
        var before=Form.ActiveForm;
        card.Show(this);
        bool passive=card.Visible && (before is null || Form.ActiveForm==before);
        card.Close();
        return passive && card.AccessibleName=="Tab preview: Start Page" && atPage.B>atPage.R+80 &&
            atTop.B>atTop.R+80 && atSide.B>atSide.R+80 && lateTop.B>lateTop.R+80 &&
            (SystemInformation.HighContrast || footer.B<80);
    }
}