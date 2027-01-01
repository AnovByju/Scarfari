using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

internal static class GlassControlPaint
{
    internal static ChromePalette Palette(Control owner) =>
        ChromePalette.Window(null,false,false,(owner.FindForm()?.BackColor.GetBrightness() ?? 0)>.5f ? "Light":"Dark",69);

    internal static void Capsule(Graphics g,Rectangle rect,ChromePalette palette,bool focus,bool hot,bool active=false)
    {
        if(rect.Width<4||rect.Height<4)return;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using var path=SafariSearchPopup.Round(rect,Math.Max(2,rect.Height/2));
        SavedGlassPaint.Shadow(g,rect,96);
        using var tint=LiquidMaterial.Tint(rect,palette,floating:false);
        g.FillPath(tint,path);
        if(hot||active){
            using var hover=new SolidBrush(active?LiquidMaterial.Selection(palette.Light):LiquidMaterial.Hover(palette.Light));
            g.FillPath(hover,path);
        }
        SavedGlassPaint.Highlight(g,path,rect,palette);
        if(focus || SystemInformation.HighContrast)LiquidMaterial.Rim(g,path,rect,palette,focused:focus);
        else SavedGlassPaint.Rim(g,path,rect,palette);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PaintState
    {
        internal nint Dc;
        internal int Erase,Left,Top,Right,Bottom,Restore,Increment;
        internal long Reserved1,Reserved2,Reserved3,Reserved4;
    }
    [DllImport("user32.dll")] private static extern nint BeginPaint(nint window,out PaintState paint);
    [DllImport("user32.dll")] private static extern bool EndPaint(nint window,ref PaintState paint);

    internal static bool TryMessage(Control control,ref Message message,Action<Graphics> paint)
    {
        if(SystemInformation.HighContrast || !control.IsHandleCreated)return false;
        if(message.Msg==0x0014){message.Result=1;return true;}
        if(message.Msg==0x0318 && message.WParam!=0) {
            using var target=Graphics.FromHdc(message.WParam);
            paint(target);message.Result=0;return true;
        }
        if(message.Msg!=0x000F)return false;
        nint dc=BeginPaint(message.HWnd,out var data);
        try{if(dc!=0){using var target=Graphics.FromHdc(dc);paint(target);}}
        finally{EndPaint(message.HWnd,ref data);}
        message.Result=0;
        return true;
    }
}

internal sealed class GlassSettingsButton : Button
{
    [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Primary {get;init;}
    private bool _hot,_down;
    internal GlassSettingsButton()
    {
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
        UseVisualStyleBackColor=false;
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);_hot=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);_hot=false;_down=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);_down=e.Button==MouseButtons.Left;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);_down=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e)
    {
        if(SystemInformation.HighContrast){base.OnPaint(e);return;}
        e.Graphics.Clear(Parent?.BackColor ?? SystemColors.ControlDark);
        var palette=GlassControlPaint.Palette(this);
        var bounds=Rectangle.Inflate(ClientRectangle,-2,-2);
        if(Primary && Enabled && bounds.Width>3 && bounds.Height>3){
            var blue=LiquidMaterial.SelectionSolid(palette.Light);
            palette=palette with {Face=ChromePalette.Mix(blue,Color.White,.13f),Frame=ChromePalette.Mix(blue,Color.Black,.15f)};
        }
        GlassControlPaint.Capsule(e.Graphics,bounds,palette,Focused&&ShowFocusCues,Enabled&&_hot,Enabled&&_down);
        TextRenderer.DrawText(e.Graphics,Text,Font,Rectangle.Inflate(bounds,-4,0),!Enabled?palette.Muted:Primary?Color.White:palette.Ink,
            TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
    }
}

internal sealed class GlassSettingsChoice : ComboBox
{
    [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool Compact {get;init;}
    private bool _hot;
    internal GlassSettingsChoice()
    {
        FlatStyle=FlatStyle.Flat;
        DrawMode=DrawMode.OwnerDrawFixed;
        DropDownStyle=ComboBoxStyle.DropDownList;
        SelectedIndexChanged+=(_,_)=>Invalidate();
        DropDown+=(_,_)=>Invalidate();
        DropDownClosed+=(_,_)=>Invalidate();
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);_hot=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);_hot=false;Invalidate();}
    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if(e.Index<0 || e.Index>=Items.Count)return;
        var palette=GlassControlPaint.Palette(this);
        bool selected=(e.State&DrawItemState.Selected)!=0;
        var fill=SystemInformation.HighContrast ?
            selected?SystemColors.Highlight:SystemColors.Window : palette.Frame;
        using(var brush=new SolidBrush(fill))e.Graphics.FillRectangle(brush,e.Bounds);
        if(selected && !SystemInformation.HighContrast){
            using var brush=new SolidBrush(LiquidMaterial.Selection(palette.Light));
            e.Graphics.FillRectangle(brush,e.Bounds);
        }
        TextRenderer.DrawText(e.Graphics,GetItemText(Items[e.Index]),Font,Rectangle.Inflate(e.Bounds,-7,0),
            SystemInformation.HighContrast ? selected?SystemColors.HighlightText:SystemColors.WindowText : palette.Ink,
            TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
        if(SystemInformation.HighContrast)e.DrawFocusRectangle();
    }
    protected override void WndProc(ref Message m)
    {
        if(!GlassControlPaint.TryMessage(this,ref m,DrawClosed))base.WndProc(ref m);
    }
    private void DrawClosed(Graphics g)
    {
        if(Compact){
            bool light=(FindForm()?.BackColor.GetBrightness()??0)>.5f;
            g.Clear(Parent?.BackColor ?? SystemColors.Window);
            if(Width<8 || Height<8)return;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var bounds=Rectangle.Inflate(ClientRectangle,-1,-1);
            using var path=SafariSearchPopup.Round(bounds,LogicalToDeviceUnits(5));
            using var fill=new SolidBrush(light?Color.FromArgb(226,226,226):Color.FromArgb(48,48,48));
            var ink=light?(Enabled?Color.FromArgb(25,25,25):Color.FromArgb(87,87,87)):
                Enabled?Color.FromArgb(242,242,242):Color.FromArgb(172,172,172);
            g.FillPath(fill,path);
            if(Focused || DroppedDown){
                using var focus=new Pen(light?Color.FromArgb(0,102,211):Color.FromArgb(32,150,220),1.4f);
                g.DrawPath(focus,path);
            }
            TextRenderer.DrawText(g,Text,Font,new Rectangle(LogicalToDeviceUnits(11),0,Width-LogicalToDeviceUnits(33),Height),ink,
                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
            if(Enabled){
                float arrowX=Width-LogicalToDeviceUnits(13),arrowY=Height*.5f,arrowSize=LogicalToDeviceUnits(3);
                using var chevron=new Pen(ink,1f);
                g.DrawLines(chevron,[new PointF(arrowX-arrowSize,arrowY-2),new PointF(arrowX,arrowY-4),new PointF(arrowX+arrowSize,arrowY-2)]);
                g.DrawLines(chevron,[new PointF(arrowX-arrowSize,arrowY+2),new PointF(arrowX,arrowY+4),new PointF(arrowX+arrowSize,arrowY+2)]);
            }
            return;
        }
        var palette=GlassControlPaint.Palette(this);
        g.Clear(Parent?.BackColor ?? palette.Frame);
        GlassControlPaint.Capsule(g,Rectangle.Inflate(ClientRectangle,-1,-1),palette,Focused||DroppedDown,Enabled&&_hot,DroppedDown);
        int inset=LogicalToDeviceUnits(9), arrow=LogicalToDeviceUnits(21);
        var rect=new Rectangle(inset,0,Math.Max(1,Width-arrow-inset),Height);
        TextRenderer.DrawText(g,Text,Font,rect,Enabled?palette.Ink:palette.Muted,
            TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
        float x=Width-LogicalToDeviceUnits(12),y=Height*.5f,d=LogicalToDeviceUnits(3);
        using var pen=new Pen(Enabled?palette.Ink:palette.Muted,1.3f){StartCap=LineCap.Round,EndCap=LineCap.Round};
        g.DrawLines(pen,[new PointF(x-d,y-d/2),new PointF(x,y+d/2),new PointF(x+d,y-d/2)]);
    }
}

internal sealed class GlassSettingsSlider : TrackBar
{
    private bool _hot;
    internal GlassSettingsSlider()
    {
        ValueChanged+=(_,_)=>Invalidate();
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);_hot=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);_hot=false;Invalidate();}
    protected override void WndProc(ref Message m)
    {
        if(!GlassControlPaint.TryMessage(this,ref m,DrawGlass))base.WndProc(ref m);
    }
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect{internal int L,T,R,B;}
    [DllImport("user32.dll")] private static extern nint SendMessageW(nint window,int message,nint wParam,ref NativeRect rect);
    private void DrawGlass(Graphics g)
    {
        var palette=GlassControlPaint.Palette(this);
        g.Clear(Parent?.BackColor ?? palette.Frame);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        var channel=new NativeRect();var thumb=new NativeRect();
        SendMessageW(Handle,0x0419,0,ref thumb); // TBM_GETTHUMBRECT
        SendMessageW(Handle,0x041A,0,ref channel); // TBM_GETCHANNELRECT
        if(channel.R<=channel.L || thumb.R<=thumb.L)return;
        float x=(thumb.L+thumb.R)*.5f,y=Height*.5f;
        int left=Math.Min(channel.L,(int)x),right=Math.Max(channel.R,(int)x);
        float radius=LogicalToDeviceUnits(8);
        var track=new Rectangle(left,(int)y-2,Math.Max(0,right-left),4);
        if(track.Width>3){
            using var shape=SafariSearchPopup.Round(track,2);
            using var fill=new SolidBrush(ChromePalette.Mix(palette.Frame,palette.Muted,.43f));
            g.FillPath(fill,shape);
            if(x>left){
                using var value=new SolidBrush(Enabled?LiquidMaterial.Accent(palette.Light):palette.Muted);
                var clip=g.Save();g.SetClip(shape);g.FillRectangle(value,left,track.Top,x-left,track.Height);g.Restore(clip);
            }
        }
        var knob=Rectangle.FromLTRB((int)(x-radius),(int)(y-radius),(int)(x+radius),(int)(y+radius));
        var touch=palette with {Face=ChromePalette.Mix(palette.Face,Color.White,palette.Light?.67f:.23f)};
        GlassControlPaint.Capsule(g,knob,touch,Focused&&ShowFocusCues,Enabled&&_hot);
    }
}
