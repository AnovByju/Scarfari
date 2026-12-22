using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal readonly record struct ToolbarShadowValues(int Spread,int Opacity,int Direction)
{
    internal static ToolbarShadowValues Default => new(6,3,90);
    internal string CopyText => $"spread={Spread} px; opacity={Opacity}%; direction={Direction} degrees (0=right, 90=down)";
}

// A small reusable alpha mask per capsule size, DPI and current slider values.
// The real shadow is on the wallpaper/page backdrop, not in the glass face.
internal sealed class ToolbarShadowRenderer : IDisposable
{
    private ToolbarShadowValues _settings=ToolbarShadowValues.Default;
    private readonly Dictionary<(Size Size,int Dpi,int Radius),Bitmap> _cache=new();
    internal ToolbarShadowValues Values=>_settings;
    internal void Set(ToolbarShadowValues values)
    {
        values=new(Math.Clamp(values.Spread,0,24),Math.Clamp(values.Opacity,0,100),Math.Clamp(values.Direction,0,359));
        if(_settings==values)return;
        Dispose();
        _settings=values;
    }
    internal bool Enabled=>_settings.Spread>0 && _settings.Opacity>0 && !SystemInformation.HighContrast;
    internal static int Pad(ToolbarShadowValues v,int dpi)=>Math.Max(2,(int)Math.Ceiling(v.Spread*dpi/96f*1.8f)+2);
    internal void Paint(Graphics g,RectangleF capsule,int dpi,int radiusPixels=-1)
    {
        if(!Enabled || capsule.Width<4 || capsule.Height<4)return;
        var box=Rectangle.Round(capsule);
        int pad=Pad(_settings,dpi);
        if(!g.VisibleClipBounds.IntersectsWith(Rectangle.Inflate(box,pad,pad)))return;
        var key=(box.Size,dpi,radiusPixels);
        if(!_cache.TryGetValue(key,out var mask)){
            if(_cache.Count>=16)Dispose();
            mask=Create(box.Size,dpi,_settings,radiusPixels);
            _cache[key]=mask;
        }
        g.DrawImageUnscaled(mask,box.Left-pad,box.Top-pad);
    }
    internal static Bitmap Create(Size size,int dpi,ToolbarShadowValues v,int radiusPixels=-1)
    {
        int pad=Pad(v,dpi),w=size.Width+2*pad,h=size.Height+2*pad;
        var image=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
        if(v.Spread<=0 || v.Opacity<=0)return image;
        float extent=v.Spread*dpi/96f;
        float radius=radiusPixels<0?Math.Min(size.Width,size.Height)/2f:Math.Clamp(radiusPixels,1,Math.Min(size.Width,size.Height)/2f);
        float hw=size.Width/2f,hh=size.Height/2f;
        double angle=v.Direction*Math.PI/180;
        float dx=(float)Math.Cos(angle)*extent*.62f,dy=(float)Math.Sin(angle)*extent*.62f;
        float Distance(float x,float y){
            float a=Math.Abs(x)-hw+radius,b=Math.Abs(y)-hh+radius;
            return Math.Min(Math.Max(a,b),0)+MathF.Sqrt(Math.Max(a,0)*Math.Max(a,0)+Math.Max(b,0)*Math.Max(b,0))-radius;
        }
        var bits=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,image.PixelFormat);
        try{
            byte[] row=new byte[w*4];
            for(int y=0;y<h;y++){
                float fy=y+.5f-pad-hh;
                for(int x=0;x<w;x++){
                    float fx=x+.5f-pad-hw;
                    float outside=Distance(fx,fy);
                    float shifted=Distance(fx-dx,fy-dy);
                    float t=Math.Clamp(Math.Max(0,shifted)/extent,0,1);
                    float fade=1-t*t*(3-2*t);
                    float clip=Math.Clamp(outside+.5f,0,1);
                    row[x*4+3]=(byte)Math.Clamp((int)Math.Round(255*v.Opacity/100f*fade*clip),0,255);
                }
                Marshal.Copy(row,0,IntPtr.Add(bits.Scan0,y*bits.Stride),row.Length);
            }
        }finally{image.UnlockBits(bits);}
        return image;
    }
    internal static bool Check()
    {
        var size=new Size(120,30);
        var down=new ToolbarShadowValues(10,60,90);
        using var d=Create(size,96,down);
        using var u=Create(size,96,down with {Direction=270});
        using var low=Create(size,96,down with {Opacity=20});
        int pad=Pad(down,96),x=pad+size.Width/2,lowY=pad+size.Height+4,highY=pad-5;
        return d.GetPixel(x,lowY).A>u.GetPixel(x,lowY).A &&
               u.GetPixel(x,highY).A>d.GetPixel(x,highY).A &&
               d.GetPixel(x,lowY).A>low.GetPixel(x,lowY).A &&
               d.GetPixel(x,pad+size.Height/2).A==0 &&
               down.CopyText.Contains("direction=90 degrees");
    }
    public void Dispose(){foreach(var value in _cache.Values)value.Dispose();_cache.Clear();}
}

