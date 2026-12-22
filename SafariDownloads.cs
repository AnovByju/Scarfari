using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal sealed partial class SafariDownloads : IDisposable
{
    private readonly Form _owner;
    private readonly Func<GlassBackdrop?>? _backdrop;
    private readonly Func<ChromePalette>? _palette;
    private readonly List<DownloadRow> _rows = new();
    private DownloadsPopup? _popup;
    private bool _disposed,_hadRows;
    internal bool HasRows => _rows.Count!=0;
    internal event Action? AvailabilityChanged;

    private sealed class DownloadRow
    {
        internal string Name = "Download";
        internal string? Target, Staging;
        internal long Bytes, Expected;
        internal string? Result;
        internal bool Saved, Overwrite, WasApproved;
    }

    internal SafariDownloads(Form owner, IntPtr context, Func<GlassBackdrop?>? backdrop=null, Func<ChromePalette>? palette=null)
    {
        _owner = owner;
        _backdrop=backdrop;
        _palette=palette;
        Bind(context);
    }

    internal bool HasWebsiteRasterForFixture => _popup?.HasWebsiteRasterForFixture==true;
    internal bool HadGaussianEndpointsForFixture => _popup?.HadGaussianEndpointsForFixture==true;
    internal bool HasNativeWebsiteOpacityForFixture =>
        _popup is { Visible:true } popup && PopupMaterial.HasNativeOpacity(popup.Handle,PopupMaterial.WebsiteAlpha);

    internal void Toggle(Control anchor) => Toggle(anchor.RectangleToScreen(anchor.ClientRectangle));

    internal void Toggle(Rectangle anchor, bool animate=true)
    {
        if (_disposed) return;
        if (_popup is { Visible: true }) { _popup.ToggleMotion(); return; }
        var popup = new DownloadsPopup(this, anchor, animate);
        _popup = popup;
        popup.FormClosed += (_, _) => { if (_popup == popup) _popup = null; };
        popup.Show(_owner);
        popup.ShowShadow();
        popup.RequestWebsiteBackdrop();
    }

    internal string? CheckShadowForFixture(Rectangle anchor)
    {
        if (_popup is { Visible:true }) return "already open";
        Toggle(anchor, animate:false);
        var popup=_popup;
        string? failure=popup is null ? "closed while showing" : !popup.Visible ? "not visible" : popup.HasShadowForCheck==SystemInformation.HighContrast ? "shadow did not match contrast" : PopupMaterial.AllowsTransparency && !popup.HasStartSceneForCheck ? "missing the actual Start Page scene" : null;
        popup?.Close();
        return failure ?? (popup!.HasShadowForCheck ? "shadow left after close" : null);
    }

    internal bool CheckEmptyForFixture(Rectangle anchor)
    {
        if (HasRows) return false;
        using var popup = new DownloadsPopup(this, anchor, false);
        if(!popup.CheckEmptyForFixture() || !DownloadsRevealMotion.Check() || !GlassBackdrop.CheckDownloadsFrostForFixture())return false;
        var transfer=new DownloadRow{Name="Progress check",Bytes=12,Expected=120};
        _rows.Add(transfer);
        try{return popup.CheckProgressForFixture(transfer);}
        finally{_rows.Remove(transfer);}
    }

    internal string? CheckSpringForFixture(Rectangle anchor,string imagePath)
    {
        if(!GlassMotion.Enabled || !PopupMaterial.AllowsTransparency)return null;
        using var popup=new DownloadsPopup(this,anchor,true);
        popup.Show(_owner);
        return popup.ProbeMotion(imagePath);
    }

    private void Changed()
    {
        _popup?.RefreshRows();
        var hasRows=HasRows;
        if (_hadRows==hasRows) return;
        _hadRows=hasRows;
        AvailabilityChanged?.Invoke();
    }

    private void ClearCompleted()
    {
        _rows.RemoveAll(x => x.Result is not null);
        Changed();
    }

    private static void Reveal(DownloadRow row)
    {
        if (!row.Saved || row.Target is null || !File.Exists(row.Target)) return;
        var info = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
        {
            UseShellExecute = false
        };
        // Only reveal the approved local file; do not open or execute it.
        info.ArgumentList.Add("/select," + row.Target);
        try { Process.Start(info)?.Dispose(); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    private sealed class DownloadsPopup : Form
    {
        private readonly SafariDownloads _model;
        private readonly Rectangle _anchor;
        private GlassBackdrop? _glass;
        private readonly PopupShadow _shadow=new();
        private readonly ChromePalette _palette;
        private bool Light=>_palette.Light;
        private Color _text => SystemInformation.HighContrast?SystemColors.WindowText:_palette.Ink;
        private Color _muted => SystemInformation.HighContrast?SystemColors.GrayText:_palette.Muted;
        private readonly FlowLayoutPanel _list;
        private readonly Button _clear;
        private readonly int _width, _arrowHeight, _rowHeight;
        private readonly Font _nameFont=new("Segoe UI",9.8f,FontStyle.Bold),_detailFont=new("Segoe UI",8.7f),
            _titleFont=new("Segoe UI Semibold",10),_revealFont=new("Segoe MDL2 Assets",10.5f),_bodyFont=new("Segoe UI",10);
        private readonly AnimationPulse _motionPulse=new();
        private readonly double _targetOpacity;
        private readonly bool _animate;
        private Bitmap? _motionImage,_motionBaseFrost;
        private bool _captureBaseFrost,_hadGaussianEndpoints;
        private readonly System.Windows.Forms.Timer _openingWait=new(){Interval=85};
        internal bool HadGaussianEndpointsForFixture=>_hadGaussianEndpoints;
        private GraphicsPath? _motionOutline;
        private Rectangle _finalBounds;
        private Point _pivot;
        private long _motionStart;
        private double _phase,_velocity,_initialPhase,_initialVelocity,_frostProgress,_frostFrom;
        private bool _wantsOpen=true,_refreshAfterMotion,_tearingDown;
        private int _tip;
        private bool _opensAbove;
        private int ContentTop=>_opensAbove?0:_arrowHeight;

        internal bool HasShadowForCheck => _shadow.IsShowingForCheck;
        internal bool HasWebsiteRasterForFixture => _glass is { IsWebsiteRaster:true, IsFreshWebsite:true };
        internal bool HasStartSceneForCheck => _glass?.IsStartScene==true;
        internal void RequestWebsiteBackdrop()
        {
            if(_glass is not null || _model._owner is not Browser browser)return;
            browser.RequestWebsitePopupScene(image=>{
                if(_tearingDown || IsDisposed || !Visible){image.Dispose();return;}
                if(_glass?.IsWebsiteRaster==true && !image.IsWebsiteRaster){image.Dispose();return;}
                _glass?.Dispose();
                _glass=image;Invalidate(true);
                if(_openingWait.Enabled && image.HasDownloadsBase && _wantsOpen && _motionImage is null)
                    BeginMotion(true);
            },()=>Visible && !IsDisposed,downloadsMotion:true);
        }
        internal bool CheckProgressForFixture(DownloadRow row)
        {
            RefreshRows();
            var first=_list.Controls[0];
            for(int i=0;i<100;i++){
                row.Bytes++;
                RefreshRows();
                if(first!=_list.Controls[0] || _clear.Enabled)return false;
            }
            row.Result="Canceled";
            RefreshRows();
            return _clear.Enabled && first==_list.Controls[0];
        }
        internal bool CheckEmptyForFixture() => AccessibleName == "Downloads" && _clear.Text == "Clear" &&
            !_clear.Enabled && _list.Controls.OfType<Label>().Any(label => label.Text == "No downloads");

        private int P(double n) => (int)Math.Round(n * _model._owner.DeviceDpi / 96d);

        internal DownloadsPopup(SafariDownloads model, Rectangle anchor, bool animate)
        {
            _model = model;
            _anchor = anchor;
            _glass=PopupMaterial.AllowsTransparency ? model._backdrop?.Invoke() : null;
            _palette=PopupMaterial.GlassPalette(model._palette?.Invoke()??ChromePalette.Default);
            _width = Math.Max(P(150),Math.Min(P(320),Screen.FromRectangle(anchor).WorkingArea.Width-P(16)));
            _arrowHeight = P(9);
            _rowHeight = P(54);
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode=AutoScaleMode.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            KeyPreview = true;
            AccessibleName = "Downloads";
            BackColor = _palette.Frame;
            ForeColor = _text;
            Font = _bodyFont;
            _targetOpacity=PopupMaterial.WebsiteOpacity(
                model._owner is Browser { WebsitePopupOverLivePage:true },Light)/255d;
            _animate=animate && GlassMotion.Enabled && PopupMaterial.AllowsTransparency;
            _motionPulse.Tick+=(_,_)=>AdvanceMotion();
            _openingWait.Tick+=(_,_)=>{
                _openingWait.Stop();
                if(!_tearingDown && !IsDisposed && _wantsOpen && _motionImage is null)BeginMotion(true);
            };
            Opacity=_animate?0:_targetOpacity;
            if(_animate)Shown+=(_,_)=>BeginInvoke((Action)(()=>{
                if(_tearingDown || IsDisposed || !_wantsOpen || _motionImage is not null)return;
                if(_glass?.HasDownloadsBase==true || _model._owner is not Browser { WebsitePopupOverLivePage:true })
                    BeginMotion(true);
                else _openingWait.Start();
            }));
            _list = new FlowLayoutPanel {
                FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
                BorderStyle = BorderStyle.None, BackColor = Color.Transparent
            };
            _clear = new GlassActionButton(()=>_palette,PaintButtonUnderlay) {
                Text = "Clear", FlatStyle = FlatStyle.Flat, ForeColor = _text,
                Size = new Size(P(51), P(23)),
                Location = new Point(_width - P(60), _arrowHeight + P(6)), AccessibleDescription = "Clear completed downloads from the list without deleting files"
            };
            _clear.FlatAppearance.BorderSize = 0;
            _clear.Click += (_, _) => _model.ClearCompleted();
            Controls.Add(_list);
            Controls.Add(_clear);
            Deactivate += (_, _) => {
                // The toolbar click itself toggles the popover. Do not
                // treat the same click as both dismissal and reopening.
                if(!_tearingDown && Visible && !_anchor.Contains(Cursor.Position))DismissMotion();
            };
            KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { e.Handled = true; DismissMotion(); } };
            RefreshRows();
        }
        protected override CreateParams CreateParams
        {
            get { var style = base.CreateParams; if(SystemInformation.HighContrast) style.ClassStyle |= 0x00020000; style.ExStyle |= 0x80; return style; }
        }

        internal void RefreshRows()
        {
            if (IsDisposed) return;
            if(_motionImage is not null){_refreshAfterMotion=true;return;}
            // Progress callbacks keep the current controls, scroll position and keyboard focus.
            var source=_model._rows;
            if(source.Count>0 && source.Count==_list.Controls.Count) {
                bool same=true,clearable=false;
                for(int i=0;i<source.Count;i++) {
                    var row=source[source.Count-i-1];
                    if(_list.Controls[i] is not DownloadItem item || !item.UpdateProgress(row)){same=false;break;}
                    clearable|=row.Result is not null;
                }
                if(same){_clear.Enabled=clearable;return;}
            }
            _list.SuspendLayout();
            foreach (var child in _list.Controls.Cast<Control>().ToArray()) child.Dispose();
            var rows = _model._rows.AsEnumerable().Reverse().ToArray();
            var count = Math.Clamp(rows.Length, 1, 7);
            var screen = Screen.FromRectangle(_anchor).WorkingArea;
            int gap=P(3), margin=P(8), chrome=_arrowHeight+P(41);
            int want=chrome+(rows.Length==0?P(39):count*_rowHeight);
            int below=screen.Bottom-margin-(_anchor.Bottom+gap);
            int above=(_anchor.Top-gap)-(screen.Top+margin);
            _opensAbove=below<want && above>below;
            int height=Math.Clamp(_opensAbove?above:below,Math.Min(want,chrome+P(30)),want);
            ClientSize = new Size(_width,height);
            int anchorCenter=_anchor.Left+_anchor.Width/2;
            int x=Math.Clamp(anchorCenter-_width+P(36),screen.Left+margin,Math.Max(screen.Left+margin,screen.Right-_width-margin));
            int y=_opensAbove?_anchor.Top-gap-height:_anchor.Bottom+gap;
            Location=new Point(x,Math.Clamp(y,screen.Top,Math.Max(screen.Top,screen.Bottom-height)));
            _tip=Math.Clamp(anchorCenter-x,P(PopupMaterial.Radius+10),_width-P(PopupMaterial.Radius+10));
            SetMask();
            ShowShadow();
            _clear.Location = new Point(_width-P(60),ContentTop+P(5));
            _list.Bounds = new Rectangle(P(8),ContentTop+P(34),_width-P(16),Math.Max(P(22),height-chrome));
            _clear.Enabled = rows.Any(r => r.Result is not null);
            if (rows.Length == 0) {
                _list.Controls.Add(new Label {
                    Text = "No downloads", ForeColor = _muted, Margin = Padding.Empty,
                    Size = new Size(_list.Width, _list.Height), TextAlign = ContentAlignment.MiddleCenter
                });
            } else {
                foreach (var row in rows) {
                    var item = new DownloadItem(row, this) { Margin = Padding.Empty };
                    item.Size = new Size(_list.Width - (rows.Length*_rowHeight > _list.Height ? P(19) : 0), _rowHeight);
                    _list.Controls.Add(item);
                }
            }
            _list.ResumeLayout();
            Invalidate();
        }

        internal void ShowShadow()
        {
            if(_tearingDown || IsDisposed || !Visible || Width<4 || Height<4) return;
            if(_animate && Opacity<=0){_shadow.Dispose();return;}
            using var shape=Shape();
            _shadow.Show(this,shape);
        }

        private void SetMask()
        {
            using var shape=Shape();
            var region=new Region(shape);
            var prior=Region;
            Region=region;
            prior?.Dispose();
        }

        private void PaintButtonUnderlay(Graphics g,Point origin)
        {
            var state=g.Save();
            g.TranslateTransform(-origin.X,-origin.Y);
            PaintBackdrop(g);
            g.Restore(state);
        }

        // Use a single rendered panel during motion, including its contents
        // and frost. Real controls keep their normal layout at rest.
        internal void ToggleMotion() {
            if(_wantsOpen)DismissMotion();
            else BeginMotion(true);
        }
        private void DismissMotion() {
            if(_tearingDown || !_wantsOpen)return;
            if(_motionImage is null && Opacity==0){_openingWait.Stop();Close();return;}
            if(!_animate || !GlassMotion.Enabled){Close();return;}
            BeginMotion(false);
        }
        private void BeginMotion(bool opening) {
            if(_tearingDown || Disposing || IsDisposed)return;
            _openingWait.Stop();
            if(!_animate || !GlassMotion.Enabled){
                if(opening){Opacity=_targetOpacity;ShowShadow();}
                else Close();
                return;
            }
            if(_motionImage is null){
                Bitmap? capture=null,baseFrost=null;
                try{
                    _finalBounds=Bounds;
                    _pivot=new Point(_finalBounds.X+_tip,
                        _opensAbove?_finalBounds.Bottom-1:_finalBounds.Top);
                    capture=new Bitmap(Width,Height);
                    DrawToBitmap(capture,ClientRectangle);
                    if(_glass?.HasOwnedPixels==true){
                        // Both images have the same content, glyphs and rims.
                        // Only the already blurred underlying scene differs.
                        baseFrost=new Bitmap(Width,Height);
                        _captureBaseFrost=true;
                        try{DrawToBitmap(baseFrost,ClientRectangle);}
                        finally{_captureBaseFrost=false;}
                    }
                    _motionOutline=Shape();
                    _motionImage=capture;capture=null;
                    _motionBaseFrost=baseFrost;baseFrost=null;_hadGaussianEndpoints|=_motionBaseFrost is not null && _glass?.HasDownloadsBase==true;
                }catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or System.Runtime.InteropServices.ExternalException or OutOfMemoryException){
                    capture?.Dispose();baseFrost?.Dispose();_motionOutline?.Dispose();_motionOutline=null;
                    if(opening){Opacity=_targetOpacity;ShowShadow();}
                    else Close();
                    return;
                }
                _phase=opening?0:1;_velocity=0;_frostProgress=opening?0:1;
                SuspendLayout();
                _clear.Visible=false;_list.Visible=false;
            }
            // Preserve the last displayed position and signed velocity when
            // the user quickly reverses the animation.
            _wantsOpen=opening;
            _initialPhase=_phase;_initialVelocity=_velocity;_frostFrom=_frostProgress;
            _motionStart=GlassMotion.Now;
            RenderMotionFrame();
            _motionPulse.Start();
        }
        internal string? ProbeMotion(string imagePath){
            if(_motionImage is null)BeginMotion(true);
            _motionPulse.Stop();
            if(_motionImage is null || _motionOutline is null)return "rendered snapshot missing";
            if(_glass?.HasOwnedPixels==true && _motionBaseFrost is null)return "Gaussian fade layers missing";
            var full=_finalBounds;
            if(Bounds.Width!=DownloadsRevealMotion.Bounds(full,_pivot,0).Width || Bounds.Width>full.Width*.41)
                return "first frame did not start compact at the button";
            _phase=.45;_frostProgress=.45;RenderMotionFrame();
            if(Bounds.Width>=full.Width || _list.Visible || _clear.Visible ||
               Math.Abs(Opacity-_targetOpacity*DownloadsRevealMotion.SubtleFade(_phase))>.01 ||
               Math.Abs(Bounds.Top-full.Top)>1)return "scaled opening frame or foreground opacity changed";
            using(var image=new Bitmap(_motionImage))image.Save(imagePath,System.Drawing.Imaging.ImageFormat.Png);
            _phase=1.03;_frostProgress=1;RenderMotionFrame();
            if(Bounds.Width<=full.Width)return "spring did not overshoot";
            FinishMotion();
            if(Bounds!=full || !_clear.Visible || !_list.Visible || !HasShadowForCheck ||
               Math.Abs(Opacity-_targetOpacity)>.01)return "final live popup not restored";
            BeginMotion(false);_motionPulse.Stop();
            if(_motionImage is null)return "close snapshot missing";
            _phase=DownloadsRevealMotion.CloseTarget+.02;_frostProgress=.04;RenderMotionFrame();
            if(Bounds.Width>full.Width*.14 || Math.Abs(Opacity-_targetOpacity*DownloadsRevealMotion.SubtleFade(_phase))>.01)return "closing frame did not collapse to button or subtle opacity changed";
            ToggleMotion();_motionPulse.Stop();
            if(!_wantsOpen || Math.Abs(_initialPhase-(DownloadsRevealMotion.CloseTarget+.02))>.00001 || Math.Abs(_frostFrom-.04)>.00001)return "rapid reversal did not retain phase";
            FinishMotion();
            if(Bounds!=full || !_clear.Visible)return "reopened popup not restored";
            Close();
            return HasShadowForCheck?"shadow left after close":null;
        }
        private void AdvanceMotion(){
            if(_tearingDown || IsDisposed || _motionImage is null){_motionPulse.Stop();return;}
            double elapsed=GlassMotion.Elapsed(_motionStart)/1000;
            (_phase,_velocity)=DownloadsRevealMotion.Sample(_initialPhase,_initialVelocity,_wantsOpen,elapsed);
            _frostProgress=DownloadsRevealMotion.FrostTime(_frostFrom,_wantsOpen,elapsed);
            bool frostDone=_wantsOpen?_frostProgress>=1:_frostProgress<=0;
            if(!GlassMotion.Enabled || (frostDone && DownloadsRevealMotion.Settled(_phase,_velocity,_wantsOpen,elapsed))){
                FinishMotion();
                return;
            }
            RenderMotionFrame();
        }
        private void RenderMotionFrame(){
            var frame=DownloadsRevealMotion.Bounds(_finalBounds,_pivot,_phase);
            if(Bounds!=frame)Bounds=frame;
            SetMask();
            // A slight eight-percent foreground fade, independent of the
            // more pronounced and longer Gaussian glass transition.
            double alpha=_targetOpacity*DownloadsRevealMotion.SubtleFade(_phase);
            // Paint the compact, clipped first frame while still hidden.
            // Never expose an old full-sized surface on the first present.
            if(Opacity==0){Invalidate();Update();}
            if(Math.Abs(Opacity-alpha)>.002)Opacity=alpha;
            Invalidate();
            ShowShadow();
        }
        private void FinishMotion(){
            _motionPulse.Stop();
            if(!_wantsOpen){Close();return;}
            Bounds=_finalBounds;
            _motionImage?.Dispose();_motionImage=null;
            _motionBaseFrost?.Dispose();_motionBaseFrost=null;
            _motionOutline?.Dispose();_motionOutline=null;
            _phase=1;_velocity=0;_frostProgress=1;
            SetMask();
            _list.Visible=true;_clear.Visible=true;
            ResumeLayout(false);
            if(_refreshAfterMotion){_refreshAfterMotion=false;RefreshRows();}
            Opacity=_targetOpacity;
            Invalidate(true);
            ShowShadow();
        }
        private GraphicsPath Shape(){
            if(_motionOutline is null || _motionImage is null)return StaticShape();
            var outline=(GraphicsPath)_motionOutline.Clone();
            using var matrix=new Matrix();
            matrix.Scale((float)Width/_motionImage.Width,(float)Height/_motionImage.Height);
            outline.Transform(matrix);
            return outline;
        }
        private GraphicsPath StaticShape()
        {
            var r = Math.Max(1,Math.Min(P(11),(Height-_arrowHeight-1)/2));
            var top = _arrowHeight;
            var p = new GraphicsPath();
            p.AddArc(0, top, r * 2, r * 2, 180, 90);
            p.AddLine(r, top, _tip - P(9), top);
            p.AddBezier(_tip - P(9), top, _tip - P(6), top, _tip - P(2), P(1), _tip, 0);
            p.AddBezier(_tip, 0, _tip + P(2), P(1), _tip + P(6), top, _tip + P(9), top);
            p.AddLine(_tip + P(9), top, Width - r, top);
            p.AddArc(Width - r * 2 - 1, top, r * 2, r * 2, 270, 90);
            p.AddArc(Width - r * 2 - 1, Height - r * 2 - 1, r * 2, r * 2, 0, 90);
            p.AddArc(0, Height - r * 2 - 1, r * 2, r * 2, 90, 90);
            p.CloseFigure();
            if(_opensAbove) {
                using var mirror=new Matrix(1,0,0,-1,0,Height-1);
                p.Transform(mirror);
            }
            return p;
        }

        protected override void OnPaintBackground(PaintEventArgs e) {
            if(_motionImage is null){PaintBackdrop(e.Graphics);return;}
            e.Graphics.InterpolationMode=InterpolationMode.HighQualityBilinear;
            e.Graphics.PixelOffsetMode=PixelOffsetMode.HighQuality;
            if(_motionBaseFrost is null || DownloadsRevealMotion.Frost(_frostProgress)>=1){
                e.Graphics.DrawImage(_motionImage,ClientRectangle);
                return;
            }
            e.Graphics.DrawImage(_motionBaseFrost,ClientRectangle);
            using var attrs=new ImageAttributes();
            attrs.SetColorMatrix(new ColorMatrix {Matrix33=DownloadsRevealMotion.Frost(_frostProgress)});
            attrs.SetWrapMode(WrapMode.TileFlipXY);
            // Only the Gaussian backdrop changes between the two renders;
            // the foreground text, rim and controls keep their native detail.
            e.Graphics.DrawImage(_motionImage,ClientRectangle,0,0,_motionImage.Width,_motionImage.Height,GraphicsUnit.Pixel,attrs);
        }
        private void PaintBackdrop(Graphics g)
        {
            if(_tearingDown || Width<4 || Height<4) return;
            using var shape=Shape();
            bool scene=_glass?.HasOwnedPixels==true;
            PopupMaterial.PaintWebMenuFrost(g,shape,ClientRectangle,_palette,drawUnderlay: scene ? canvas=>{
                Point origin=_model._owner.PointToClient(Location);
                if(_captureBaseFrost)_glass?.PaintDownloadsBase(canvas,origin);
                else _glass?.PaintDownloadsFrost(canvas,origin);
            } : null,startScene:scene,websiteFrost:_glass?.IsFreshWebsite==true);
        }
        protected override void OnFormClosing(FormClosingEventArgs e){
            _tearingDown=true;
            _openingWait.Stop();
            _motionPulse.Stop();
            base.OnFormClosing(e);
            if(e.Cancel)_tearingDown=false;
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing){
                _tearingDown=true;
                _openingWait.Stop();_openingWait.Dispose();_motionPulse.Dispose();
                var image=_motionImage;_motionImage=null;image?.Dispose();
                var baseFrost=_motionBaseFrost;_motionBaseFrost=null;baseFrost?.Dispose();
                var outline=_motionOutline;_motionOutline=null;outline?.Dispose();
                var glass=_glass;_glass=null;glass?.Dispose();
                _shadow?.Dispose();
                _nameFont.Dispose();_detailFont.Dispose();_titleFont.Dispose();_revealFont.Dispose();_bodyFont.Dispose();
            }
            base.Dispose(disposing);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if(_tearingDown || _motionImage is not null)return;
            var title = _titleFont;
            bool centered=Width>=P(216);
            var titleBounds=centered ? new Rectangle(P(62),ContentTop+P(3),Width-P(124),P(27)) :
                new Rectangle(P(10),ContentTop+P(3),Width-P(72),P(27));
            TextRenderer.DrawText(e.Graphics,"Downloads",title,titleBounds,_text,
                (centered?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left)|
                TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis);
            PopupMaterial.Separator(e.Graphics,_palette,P(9),Width-P(9),ContentTop+P(31));
        }

        private void PaintRowSeparator(Graphics g,int left,int right,int y)=>PopupMaterial.Separator(g,_palette,left,right,y);

        private sealed class DownloadItem : Panel
        {
            private readonly DownloadRow _row;
            private readonly DownloadsPopup _pop;
            private Button? _reveal;
            private readonly bool _saved;
            private long _bytes,_expected;
            private string? _result;
            internal bool UpdateProgress(DownloadRow row)
            {
                if(_row!=row || row.Saved!=_saved)return false;
                if(_bytes!=row.Bytes || _expected!=row.Expected || _result!=row.Result || AccessibleName!=row.Name) {
                    _bytes=row.Bytes;_expected=row.Expected;_result=row.Result;
                    AccessibleName=row.Name;
                    Invalidate();
                }
                return true;
            }

            internal DownloadItem(DownloadRow row, DownloadsPopup popup)
            {
                _row = row;
                _saved=row.Saved;
                _bytes=row.Bytes;_expected=row.Expected;_result=row.Result;
                _pop = popup;
                DoubleBuffered = true;
                BackColor = Color.Transparent;
                AccessibleName = row.Name;
                if(row.Saved && row.Target is not null) {
                    var actions=new ScarfariContextMenu(()=>_pop._palette){AccessibleName="Download actions"};
                    actions.Items.Add("Show in File Explorer",null,(_,_)=>Reveal(row));
                    actions.Items.Add("Copy File Name",null,(_,_)=>{
                        try{Clipboard.SetText(row.Name);}
                        catch(System.Runtime.InteropServices.ExternalException){System.Media.SystemSounds.Beep.Play();}
                    });
                    actions.Items.Add(new ToolStripSeparator());
                    actions.Items.Add("Remove from List",null,(_,_)=>{
                        if(!_pop.IsDisposed)_pop.BeginInvoke(()=>{
                            if(_pop.IsDisposed || !_pop._model._rows.Remove(row))return;
                            _pop._model.Changed();
                        });
                    });
                    ContextMenuStrip=actions;
                    Disposed+=(_,_)=>actions.Dispose();
                }
                if (row.Saved && row.Target is not null && File.Exists(row.Target)) {
                    _reveal = new GlassActionButton(()=>_pop._palette,(g,point)=>{
                        Point origin=_pop.PointToClient(PointToScreen(point));
                        _pop.PaintButtonUnderlay(g,origin);
                    }) {
                        Text = "\uE721", Font = _pop._revealFont, AccessibleName = "Show " + row.Name + " in File Explorer",
                        TabStop = true, ForeColor = _pop._text,
                        Size = new Size(_pop.P(27), _pop.P(26)), Anchor = AnchorStyles.Top | AnchorStyles.Right
                    };
                    _reveal.FlatAppearance.BorderSize = 0;
                    _reveal.Click += (_, _) => Reveal(row);
                    Controls.Add(_reveal);
                }
            }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                if (_reveal is not null) _reveal.Location = new Point(Width - _pop.P(33), _pop.P(8));
            }

            private static string FileSize(long size) => size switch {
                >= 1073741824 => $"{size / 1073741824d:0.#} GB",
                >= 1048576 => $"{size / 1048576d:0.#} MB",
                >= 1024 => $"{size / 1024d:0.#} KB",
                _ => $"{size} bytes"
            };

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int x = _pop.P(11), y = _pop.P(8), w = _pop.P(22), h = _pop.P(29), fold = _pop.P(7);
                var sheet = new[] {
                    new Point(x,y), new Point(x + w - fold,y), new Point(x + w,y + fold),
                    new Point(x + w,y + h),new Point(x,y + h)
                };
                using var file = new SolidBrush(Color.FromArgb(220, 232, 250));
                using var crease = new Pen(Color.FromArgb(111, 149, 196));
                g.FillPolygon(file, sheet);
                g.DrawLines(crease, new[] { new Point(x+w-fold,y), new Point(x+w-fold,y+fold),new Point(x+w,y+fold) });
                var mode = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
                var name = _pop._nameFont;
                var detail = _pop._detailFont;
                int left = _pop.P(43), width = Math.Max(1, Width - left - _pop.P(40));
                TextRenderer.DrawText(g, _row.Name, name, new Rectangle(left, _pop.P(7), width, _pop.P(21)), _pop._text, mode);
                var label = _row.Saved ? FileSize(_row.Bytes) : _row.Result ??
                    (_row.Expected > 0 ? $"{FileSize(_row.Bytes)} of {FileSize(_row.Expected)}" : $"{FileSize(_row.Bytes)} downloaded");
                TextRenderer.DrawText(g, label, detail, new Rectangle(left, _pop.P(26), width, _pop.P(18)), _pop._muted, mode);
                if(_row.Result is null && _row.Expected>0) {
                    var track=new Rectangle(left,_pop.P(44),width,_pop.P(3));
                    using var baseColor=new SolidBrush(Color.FromArgb(55,_pop._text));
                    using var progress=new SolidBrush(SystemInformation.HighContrast?SystemColors.Highlight:LiquidMaterial.SelectionSolid(_pop.Light));
                    g.FillRectangle(baseColor,track);
                    track.Width=(int)Math.Round(width*Math.Clamp((double)_row.Bytes/_row.Expected,0,1));
                    if(track.Width>0)g.FillRectangle(progress,track);
                }
                _pop.PaintRowSeparator(g,left,Width-_pop.P(6),Height-1);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _popup?.Close();
        _popup = null;
        Unbind();
    }
}
