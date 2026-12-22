using System.Drawing.Drawing2D;

internal static class SavedGlassPaint
{
    private static readonly ToolbarShadowRenderer _shadow=new();
    internal static bool Enabled=>!SystemInformation.HighContrast;
    static SavedGlassPaint()=>_shadow.Set(ToolbarShadowValues.Default);
    internal static void Shadow(Graphics g,RectangleF box,int dpi,int radius=-1)
    {
        if(Enabled)_shadow.Paint(g,box,dpi,radius);
    }
    internal static void Highlight(Graphics g,GraphicsPath shape,RectangleF box,ChromePalette palette)
    {
        if(!Enabled || box.Width<4 || box.Height<4)return;
        int alpha=palette.Light?25:20;
        using var sheen=new LinearGradientBrush(box,Color.FromArgb(alpha,Color.White),Color.FromArgb(alpha,Color.White),LinearGradientMode.Vertical);
        sheen.InterpolationColors=new ColorBlend {Colors=[Color.FromArgb(alpha,Color.White),Color.FromArgb(0,Color.White),Color.FromArgb(0,Color.White),Color.FromArgb(alpha,Color.White)],Positions=[0f,.23f,.77f,1f]};
        g.FillPath(sheen,shape);
    }
    internal static void Rim(Graphics g,GraphicsPath shape,RectangleF box,ChromePalette palette,bool focused=false)
    {
        if(!Enabled || box.Width<4 || box.Height<4)return;
        LiquidMaterial.Rim(g,shape,box,palette,focused:focused,neutral:true,mirrorLower:true);
        if(focused)return;
        // Rounded cards can be taller than the pill controls, so the dark
        // side is a directional path stroke rather than a stretched capsule.
        int alpha=palette.Light?60:145;
        float f=Math.Clamp(10f/box.Width,.025f,.25f);
        using var sides=new LinearGradientBrush(box,Color.FromArgb(alpha,Color.Black),Color.FromArgb(alpha,Color.Black),LinearGradientMode.Horizontal);
        sides.InterpolationColors=new ColorBlend{Colors=[Color.FromArgb(alpha,Color.Black),Color.FromArgb(0,Color.Black),Color.FromArgb(0,Color.Black),Color.FromArgb(alpha,Color.Black)],Positions=[0f,f,1-f,1f]};
        using var edge=new Pen(sides,palette.Light?.85f:1.15f);
        g.DrawPath(edge,shape);
    }
}