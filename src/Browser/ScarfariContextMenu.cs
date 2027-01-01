using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

internal sealed class ScarfariContextMenu : ContextMenuStrip
{
    private readonly Func<ChromePalette> _palette;
    private readonly GlassMenuRenderer _glass;
    private readonly PopupShadow _shadow=new();
    private readonly Dictionary<ToolStripDropDown,PopupShadow> _submenuShadows=[];
    [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool PageStyle {get;init;}
    private readonly bool _websiteStyle;
    internal bool WebsiteStyleForCheck=>_websiteStyle;
    private readonly Func<(GlassBackdrop Image,Point Origin)?>? _popupScene;
    private (GlassBackdrop Image,Point Origin)? _sceneGlass;
    internal bool HasWebsiteRasterForFixture => _sceneGlass?.Image is { IsWebsiteRaster:true, IsFreshWebsite:true };
    internal bool HasStartSceneForFixture=>_sceneGlass?.Image.IsStartScene==true;
    private int _sceneEpoch;
    private AnimationPulse? _addressMotion;
    private long _motionStart;
    private PageMenuReveal? _pageReveal, _closingPageReveal;
    private bool _captureWeak;
    [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Point? PageMenuAnchor { get; set; }
    internal bool PageMenuAnimationForFixture => _pageReveal is { IsDisposed:false, CompactForFixture:true };
    internal void FinishPageAnimationForFixture()=>FinishPageReveal();
    private byte _targetOpacity=255;
    private byte ResolveOpacity() => PopupMaterial.ContextMenuOpacity(
        SourceControl?.FindForm() is Browser { WebsitePopupOverLivePage:true },_palette().Light);
    internal bool AddressAnimationForFixture=>_addressMotion?.Enabled==true;

    internal ScarfariContextMenu(Func<ChromePalette> palette,Action<Graphics,Point>? backdrop=null,bool addressStyle=false,Func<(GlassBackdrop Image,Point Origin)?>? popupScene=null,bool websiteStyle=false)
    {
        Font=ChromeText.Menu;
        _palette=palette;
        _websiteStyle=websiteStyle;
        _popupScene=popupScene;
        _glass=new GlassMenuRenderer(_palette,(canvas,screen)=> {
            if(backdrop is not null) backdrop(canvas,screen);
            else if(SourceControl?.FindForm() is Browser browser) browser.PaintContextBackdrop(canvas,screen);
            if(_sceneGlass is {} scene)
            {
                var origin=new Point(screen.X-scene.Origin.X,screen.Y-scene.Origin.Y);
                if(_captureWeak)scene.Image.PaintDownloadsBase(canvas,origin);
                else scene.Image.Paint(canvas,origin);
            }
        },()=>_sceneGlass?.Image.HasOwnedPixels==true,()=>_sceneGlass?.Image.IsStartScene==true,websiteStyle);
        ShowImageMargin=true;
        ShowCheckMargin=false;
        Padding=addressStyle?new Padding(4,4,4,4):new Padding(3,4,3,4);
        DropShadowEnabled=SystemInformation.HighContrast;
        AllowTransparency=false;
        ShowItemToolTips=!websiteStyle;
    }

    protected override void OnOpening(System.ComponentModel.CancelEventArgs e)
    {
        var high=SystemInformation.HighContrast;
        _targetOpacity=ResolveOpacity();
        if(PageStyle && !high && GlassMotion.Enabled)SetMenuOpacity(1);
        else if(!high && GlassMotion.Enabled) {
            if(_addressMotion is null){
                _addressMotion=new();
                _addressMotion.Tick+=(_,_)=>AdvanceAddressMotion();
            }
            SetMenuOpacity(165);
        }
        if(high || !GlassMotion.Enabled)SetMenuOpacity(_targetOpacity);
        DropShadowEnabled=high;
        Renderer=high ? new ToolStripSystemRenderer() : _glass;
        SetShape(this);
        if((_websiteStyle || PageStyle) && !high) SizeWebsiteRows(this);
        PrepareItems(Items);
        base.OnOpening(e);
        ReleaseScene();
        if(!e.Cancel && !high && PopupMaterial.AllowsTransparency)
            _sceneGlass=_popupScene is not null ? _popupScene() : (SourceControl?.FindForm() as Browser)?.CaptureStartPopupScene();
    }

    protected override void OnOpened(EventArgs e)
    {
        SetShape(this);
        _targetOpacity=ResolveOpacity();
        if(PageStyle && GlassMotion.Enabled && !SystemInformation.HighContrast) {
            if(!StartPageReveal())FinishPageReveal();
        } else {
            ShowShadow(this,_shadow);
            SetMenuOpacity(_targetOpacity);
        }
        if(!PageStyle && _addressMotion is {} timer && GlassMotion.Enabled && SetMenuOpacity(165)){
            _motionStart=GlassMotion.Now;
            timer.Start();
        }
        base.OnOpened(e);
        if(_sceneGlass is null && SourceControl?.FindForm() is Browser browser) {
            int epoch=++_sceneEpoch;
            browser.RequestWebsitePopupScene(image=>{
                if(!Visible || IsDisposed || epoch!=_sceneEpoch){image.Dispose();return;}
                if(_sceneGlass?.Image.IsWebsiteRaster==true && !image.IsWebsiteRaster){image.Dispose();return;}
                _sceneGlass?.Image.Dispose();
                _sceneGlass=(image,browser.PointToScreen(Point.Empty));
                Invalidate(true);
            },()=>Visible && !IsDisposed && epoch==_sceneEpoch,downloadsMotion:PageStyle);
        }
    }
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if(Visible){SetShape(this);if(_pageReveal is null)ShowShadow(this,_shadow);}
    }

    internal bool HasShadowForCheck => _shadow.IsShowingForCheck;
    internal bool HasGlassShapeForCheck() => SystemInformation.HighContrast
        ? Renderer is ToolStripSystemRenderer && Region is null
        : Renderer is GlassMenuRenderer && Region is { } region &&
            !region.IsVisible(0,0) && region.IsVisible(Width/2,Height/2);

    private void PrepareItems(ToolStripItemCollection items)
    {
        foreach(var item in items.OfType<ToolStripMenuItem>()) {
            if (!item.HasDropDownItems) continue;
            var menu=item.DropDown;
            menu.Font=ChromeText.Menu;
            menu.Renderer=Renderer;
            menu.DropShadowEnabled=SystemInformation.HighContrast;
            menu.Closed-=OnSubmenuClosed;
            menu.Closed+=OnSubmenuClosed;
            menu.Padding=new Padding(3,4,3,4);
            if (menu is ToolStripDropDownMenu list){list.ShowImageMargin=true;list.ShowCheckMargin=false;}
            if(_websiteStyle && !SystemInformation.HighContrast) SizeWebsiteRows(menu);
            menu.Opened-=OnSubmenuOpened;
            menu.Opened+=OnSubmenuOpened;
            PrepareItems(menu.Items);
        }
    }

    private static int ScaleMenu(ToolStrip menu,int value)=>Math.Max(1,(int)Math.Round(value*menu.DeviceDpi/96.0));

    private static void SizeWebsiteRows(ToolStrip menu)
    {
        bool page=menu is ScarfariContextMenu {PageStyle:true};
        int width=ScaleMenu(menu,page?238:147);
        if(page)menu.MinimumSize=new Size(ScaleMenu(menu,248),0);
        foreach(ToolStripItem item in menu.Items)
            if(item is ToolStripMenuItem)
                width=Math.Max(width,item.GetPreferredSize(Size.Empty).Width+ScaleMenu(menu,4));
        menu.SuspendLayout();
        try {
            int inset=ScaleMenu(menu,page?7:4);
            menu.Padding=page?new Padding(ScaleMenu(menu,5),inset,ScaleMenu(menu,5),inset):new Padding(inset);
            if(page)width=menu.MinimumSize.Width-menu.Padding.Horizontal;
            foreach(ToolStripItem item in menu.Items) {
                int height=item is ToolStripSeparator ? ScaleMenu(menu,page?8:10)
                    : Math.Max(ScaleMenu(menu,page?(item==menu.Items[0]?31:26):25),item.GetPreferredSize(Size.Empty).Height);
                item.AutoSize=false;
                item.Margin=Padding.Empty;
                item.Size=new Size(width,height);
            }
        } finally {menu.ResumeLayout();}
    }

    private void OnSubmenuOpened(object? sender,EventArgs e)
    {
        if (sender is not ToolStripDropDown menu) return;
        SetShape(menu);
        if(!_submenuShadows.TryGetValue(menu,out var shadow)) _submenuShadows[menu]=shadow=new();
        ShowShadow(menu,shadow);
        PopupMaterial.SetNativeOpacity(menu.Handle,_targetOpacity);
    }

    private void OnSubmenuClosed(object? sender,ToolStripDropDownClosedEventArgs e)
    {
        if(sender is ToolStripDropDown menu && _submenuShadows.Remove(menu,out var shadow)) shadow.Dispose();
    }
    protected override void OnClosing(ToolStripDropDownClosingEventArgs e)
    {
        base.OnClosing(e);
        if(e.Cancel || !PageStyle || !GlassMotion.Enabled || _pageReveal is not null ||
            e.CloseReason is ToolStripDropDownCloseReason.ItemClicked or ToolStripDropDownCloseReason.AppFocusChange ||
            SourceControl?.FindForm() is not Form owner || !owner.Visible)return;
        _closingPageReveal?.Dispose();
        _closingPageReveal=CapturePageReveal(owner,opening:false);
    }
    protected override void OnClosed(ToolStripDropDownClosedEventArgs e)
    {
        FinishPageReveal(restore:false);
        StopAddressMotion();
        ReleaseScene();
        ClearShadows();
        var closing=_closingPageReveal;_closingPageReveal=null;
        var owner=SourceControl?.FindForm();
        base.OnClosed(e);
        if(closing is not null){
            if(owner is {IsDisposed:false,IsHandleCreated:true}){
                try{owner.BeginInvoke((Action)(()=>{
                    try{if(owner.IsDisposed || !owner.Visible)closing.Dispose();else closing.Begin();}
                    catch(InvalidOperationException){closing.Dispose();}
                }));}
                catch(InvalidOperationException){closing.Dispose();}
            } else closing.Dispose();
        }
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing){_closingPageReveal?.Dispose();_closingPageReveal=null;FinishPageReveal(restore:false);ReleaseScene();_addressMotion?.Dispose();ClearShadows();}
        base.Dispose(disposing);
    }
    private bool StartPageReveal()
    {
        if(SourceControl?.FindForm() is not Form owner || !owner.Visible || Width<6 || Height<6)return false;
        _pageReveal=CapturePageReveal(owner,opening:true);
        if(_pageReveal is null)return false;
        _shadow.Dispose();
        if(!SetMenuOpacity(1)){FinishPageReveal(restore:false);return false;}
        try{_pageReveal.Begin();}
        catch(InvalidOperationException){FinishPageReveal(restore:false);return false;}
        return Visible && _pageReveal is { IsDisposed:false };
    }
    private PageMenuReveal? CapturePageReveal(Form owner,bool opening)
    {
        Bitmap? full=null,weak=null;
        try {
            full=new Bitmap(Width,Height);
            DrawToBitmap(full,ClientRectangle);
            if(_sceneGlass?.Image.HasOwnedPixels==true) {
                weak=new Bitmap(Width,Height);
                _captureWeak=true;
                try{DrawToBitmap(weak,ClientRectangle);}finally{_captureWeak=false;}
            }
            var rect=RectangleToScreen(ClientRectangle);
            var pivot=PageMenuAnchor??new Point(rect.Left+rect.Width/2,rect.Top);
            pivot=new Point(Math.Clamp(pivot.X,rect.Left,rect.Right),rect.Top);
            var reveal=new PageMenuReveal(owner,rect,pivot,MenuRadius(this),full,weak,_targetOpacity,
                opening?()=>FinishPageReveal():null,opening);
            full=null;weak=null;
            return reveal;
        } catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or ExternalException or OutOfMemoryException) {
            return null;
        } finally {full?.Dispose();weak?.Dispose();}
    }
    private void FinishPageReveal(bool restore=true)
    {
        var reveal=_pageReveal;_pageReveal=null;
        if(restore && Visible && !IsDisposed && IsHandleCreated) {
            SetMenuOpacity(_targetOpacity);
            ShowShadow(this,_shadow);
            Invalidate(true);
        }
        reveal?.Dispose();
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if(_pageReveal is not null)FinishPageReveal();
        base.OnMouseDown(e);
    }
    protected override bool ProcessDialogKey(Keys keyData)
    {
        if(_pageReveal is not null)FinishPageReveal();
        return base.ProcessDialogKey(keyData);
    }
    private bool SetMenuOpacity(byte opacity)
    {
        int style=GetWindowLongW(Handle,-20);
        if((style&0x80000)==0) SetWindowLongW(Handle,-20,style|0x80000);
        return SetLayeredWindowAttributes(Handle,0,opacity,2);
    }

    private void AdvanceAddressMotion()
    {
        if(!Visible) {StopAddressMotion();return;}
        float t=GlassMotion.Progress(_motionStart,GlassMotion.HoverMs);
        SetMenuOpacity((byte)Math.Clamp(165+(_targetOpacity-165)*GlassMotion.EaseOut(t),165,_targetOpacity));
        if(t>=1) StopAddressMotion();
    }

    private void StopAddressMotion()
    {
        if(_addressMotion is null)return;
        bool wasAnimated=_addressMotion.Enabled;
        _addressMotion.Stop();
        if(wasAnimated && IsHandleCreated) SetMenuOpacity(_targetOpacity);
    }

    [DllImport("user32.dll",ExactSpelling=true)] private static extern int GetWindowLongW(nint window,int slot);
    [DllImport("user32.dll",ExactSpelling=true)] private static extern int SetWindowLongW(nint window,int slot,int value);
    [DllImport("user32.dll",ExactSpelling=true)] private static extern bool SetLayeredWindowAttributes(nint window,uint key,byte opacity,uint flags);

    private void ReleaseScene(){_sceneEpoch++;_sceneGlass?.Image.Dispose();_sceneGlass=null;}

    private void ClearShadows()
    {
        _shadow?.Dispose();
        if(_submenuShadows is null) return;
        foreach(var shadow in _submenuShadows.Values) shadow.Dispose();
        _submenuShadows.Clear();
    }
    private static void ShowShadow(ToolStrip menu,PopupShadow? shadow)
    {
        if(shadow is null || menu.Width<6 || menu.Height<6) return;
        int radius=MenuRadius(menu);
        using var frame=SafariSearchPopup.Round(menu.ClientRectangle,radius);
        shadow.Show(menu,frame,radius);
    }

    private static int MenuRadius(ToolStrip menu)=>menu is ScarfariContextMenu {PageStyle:true}?ScaleMenu(menu,16):Math.Clamp(menu.DeviceDpi*9/96,8,18);

    private static void SetShape(ToolStrip menu)
    {
        var old=menu.Region;
        if (SystemInformation.HighContrast || menu.Width<6 || menu.Height<6) menu.Region=null;
        else {
            int radius=MenuRadius(menu);
            using var frame=SafariSearchPopup.Round(menu.ClientRectangle,radius);
            menu.Region=new Region(frame);
        }
        old?.Dispose();
    }

    private sealed class GlassMenuRenderer(Func<ChromePalette> palette,Action<Graphics,Point> backdrop,Func<bool> scene,Func<bool> startScene,bool website) : ToolStripProfessionalRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            var bounds=e.ToolStrip.ClientRectangle;
            if(bounds.Width<3 || bounds.Height<3)return;
            var colors=PopupMaterial.GlassPalette(palette());
            e.Graphics.Clear(colors.Frame);
            using var shape=SafariSearchPopup.Round(bounds,MenuRadius(e.ToolStrip));
            bool owns=scene();
            Action<Graphics>? paintScene=owns ? canvas=>backdrop(canvas,e.ToolStrip.PointToScreen(Point.Empty)) : null;
            if(!website || !colors.Light) PopupMaterial.PaintWebMenuFrost(e.Graphics,shape,bounds,colors,paintScene,startScene:owns,websiteFrost:owns && !startScene(),strongerMenuVeil:true);
            else {
                var g=e.Graphics;
                // A single near-neutral tint with modest backdrop bleed, plus the one rim visible in Safari.
                var face=Color.FromArgb(colors.Light?246:22,colors.Light?246:22,colors.Light?247:22);
                g.Clear(face);
                paintScene?.Invoke(g);
                if(owns) {
                    using var veil=new SolidBrush(Color.FromArgb(PopupMaterial.ContextMenuAlpha(colors.Light?230:238),face));
                    g.FillRectangle(veil,bounds);
                }
                PopupMaterial.PaintPopupRim(g,shape,bounds,colors);
            }
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            if(e.Item?.Owner is not ScarfariContextMenu {PageStyle:true}){
                e.ArrowColor=e.Item?.Selected==true?Color.White:PopupMaterial.GlassPalette(palette()).Muted;
                base.OnRenderArrow(e);return;
            }
            int x=e.Item.Width-ScaleMenu(e.Item.Owner,13),y=e.Item.Height/2;
            using var pen=new Pen(e.Item.Selected?Color.White:palette().Ink,1.3f);
            e.Graphics.DrawLines(pen,new Point[]{new(x-2,y-3),new(x+1,y),new(x-2,y+3)});
        }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        private static bool Primary(ToolStripItem item)=>item.Owner is ScarfariContextMenu {PageStyle:true} page && item==page.Items[0];
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Enabled || (!e.Item.Selected && !e.Item.Pressed)) return;
            int x=website?1:2;
            bool page=e.Item.Owner is ScarfariContextMenu {PageStyle:true};
            if(page)x=ScaleMenu(e.Item.Owner!,5);
            var bounds=new Rectangle(x,1,Math.Max(2,e.Item.Width-2*x),Math.Max(2,e.Item.Height-2));
            var colors=PopupMaterial.GlassPalette(palette());
            var state=e.Graphics.Save();
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using var path=SafariSearchPopup.Round(bounds,6);
            using var fill=new SolidBrush(website?Color.FromArgb(0,85,199):e.Item.Pressed?Color.FromArgb(0,88,197):LiquidMaterial.SelectionSolid(colors.Light));
            e.Graphics.FillPath(fill,path);
            e.Graphics.Restore(state);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            var colors=PopupMaterial.GlassPalette(palette());
            e.TextColor=!e.Item.Enabled ? colors.Muted : e.Item.Selected || e.Item.Pressed ? Color.White : colors.Ink;
            if(e.Item.Owner is ScarfariContextMenu {PageStyle:true} page) {
                int P(int n)=>ScaleMenu(page,n);
                const TextFormatFlags flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis;
                int width=e.Item.Width;
                var cell=new Rectangle(P(29),0,width-P(49),e.Item.Height);
                var label=e.Item.Text??"";
                if(Primary(e.Item)){
                    int textWidth=TextRenderer.MeasureText(label,e.TextFont).Width;
                    cell.X=(width-textWidth+P(17))/2;
                } else if(label.StartsWith("Zoom    ",StringComparison.Ordinal)){
                    TextRenderer.DrawText(e.Graphics,label[8..],e.TextFont,cell,e.TextColor,flags|TextFormatFlags.Right);
                    label="Zoom";
                }
                TextRenderer.DrawText(e.Graphics,label,e.TextFont,cell,e.TextColor,flags);
                DrawSymbol(e.Graphics,label,new PointF(cell.X-P(9),cell.Height/2f),e.TextColor,page.DeviceDpi/96f,false);
                return;
            }
            base.OnRenderItemText(e);
            if(e.Item.Image is not null || e.Item is ToolStripMenuItem { Checked:true } ||
                e.TextRectangle.Left<18 || e.Text!=e.Item.Text) return;
            float scale=(e.ToolStrip?.DeviceDpi ?? 96)/96f;
            DrawSymbol(e.Graphics,e.Item.Text,new PointF(e.TextRectangle.Left-11*scale,e.Item.Height/2f),e.TextColor,scale,website);
        }

        private static void DrawSymbol(Graphics graphics,string? label,PointF center,Color color,float scale,bool website)
        {
            int kind=label switch{
                "New Tab" or "New Tab Group..." or "New Tab Group." or "New Group."=>1,"Reload Tab"=>2,"Copy Link"=>3,"Close Tab" or "Close Selected Tabs" or "Remove Group" or "Remove"=>4,
                "Reader" or "Show Reader" or "Hide Reader"=>12,"Zoom" or "Find on Page…" or "Find on Page..."=>13,"Add Bookmark" or "Save Page"=>14,"Add to Reading List"=>15,
                "Website Settings..."=>16,"Add to Favorites"=>17,
                "Open Link"=>5,"Open Link in New Tab" or "Duplicate Tab"=>6,"Customize Start Page..."=>7,_=>0
            };
            if(website) kind=label?.Replace("&","").TrimEnd('.','…') switch {
                "Go Back" or "Back"=>8,"Go Forward" or "Forward"=>9,
                "Reload" or "Reload Page"=>2,"Save Page As"=>10,"Print Page" or "Print"=>11,_=>kind
            };
            if(kind==0)return;
            var state=graphics.Save();
            graphics.TranslateTransform(center.X,center.Y);
            graphics.ScaleTransform(scale,scale);
            graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using var pen=new Pen(color,1.25f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
            switch(kind){
                case 12:
                    for(int y=-4;y<5;y+=3)graphics.DrawLine(pen,-5,y,5,y);
                    graphics.DrawLine(pen,-5,5,1,5);break;
                case 13:
                    graphics.DrawEllipse(pen,-5,-5,7,7);graphics.DrawLine(pen,1,1,5,5);break;
                case 14:
                    graphics.DrawPolygon(pen,new Point[]{new(-4,-5),new(4,-5),new(4,5),new(0,2),new(-4,5)});break;
                case 16:
                    for(int row=-4;row<=4;row+=4){graphics.DrawLine(pen,-5,row,5,row);int k=row==0?2:-2;graphics.DrawEllipse(pen,k-1.5f,row-1.5f,3,3);}break;
                case 17:
                    var star=Enumerable.Range(0,10).Select(i=>{double a=i*Math.PI/5-Math.PI/2;float r=i%2==0?6:2.8f;return new PointF((float)Math.Cos(a)*r,(float)Math.Sin(a)*r);}).ToArray();graphics.DrawPolygon(pen,star);break;
                case 15:
                    graphics.DrawEllipse(pen,-6,-2,5,5);graphics.DrawEllipse(pen,1,-2,5,5);graphics.DrawLine(pen,-1,0,1,0);break;
                case 1:
                    graphics.DrawLine(pen,-4,0,4,0);graphics.DrawLine(pen,0,-4,0,4);break;
                case 2:
                    graphics.DrawArc(pen,-4,-4,8,8,20,300);
                    graphics.DrawLines(pen,[new PointF(0.5f,-1.5f),new PointF(4,-1.5f),new PointF(4,-4.8f)]);break;
                case 3:
                    graphics.RotateTransform(-42);
                    graphics.DrawArc(pen,-6,-2,8,4,38,286);
                    graphics.DrawArc(pen,-2,-2,8,4,218,286);
                    graphics.DrawLine(pen,-1.8f,0,1.8f,0);break;
                case 4:
                    graphics.DrawLine(pen,-3,-3,3,3);graphics.DrawLine(pen,-3,3,3,-3);break;
                case 5:
                    graphics.DrawLine(pen,-3.8f,3.8f,3.8f,-3.8f);
                    graphics.DrawLines(pen,[new PointF(-1,-3.8f),new PointF(3.8f,-3.8f),new PointF(3.8f,1)]);break;
                case 6:
                    graphics.DrawRectangle(pen,-4,-3,7,7);
                    graphics.DrawLines(pen,[new PointF(-1,-5),new PointF(5,-5),new PointF(5,1)]);break;
                case 7:
                    graphics.DrawLine(pen,-4,-3,4,-3);graphics.DrawLine(pen,-4,0,4,0);graphics.DrawLine(pen,-4,3,4,3);break;
                case 8:
                case 9:
                    int direction=kind==8?1:-1;
                    graphics.DrawLines(pen,[new PointF(2*direction,-3.6f),new PointF(-2*direction,0),new PointF(2*direction,3.6f)]);break;
                case 10:
                    graphics.DrawLines(pen,[new PointF(-3,0),new PointF(-5,0),new PointF(-5,4),new PointF(5,4),new PointF(5,0),new PointF(3,0)]);
                    graphics.DrawLine(pen,0,-5,0,1);
                    graphics.DrawLines(pen,[new PointF(-2,-1),new PointF(0,1),new PointF(2,-1)]);break;
                case 11:
                    graphics.DrawRectangle(pen,-5,-1,10,4);
                    graphics.DrawLines(pen,[new PointF(-3,-1),new PointF(-3,-5),new PointF(3,-5),new PointF(3,-1)]);
                    graphics.DrawRectangle(pen,-3,1,6,4);break;
            }
            graphics.Restore(state);
        }


        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            var colors=PopupMaterial.GlassPalette(palette());
            PopupMaterial.Separator(e.Graphics,colors,10,e.Item.Width-9,e.Item.Height/2);
        }
    }
}
