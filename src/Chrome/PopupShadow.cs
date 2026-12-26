using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// A popup's shadow is independent of its glass, input region and activation.
internal sealed class PopupShadow : NativeWindow, IDisposable
{
    internal static ToolbarShadowValues Values=>ToolbarShadowValues.Default;
    internal bool IsShowingForCheck => Handle!=0 && IsWindowVisible(Handle);
    private Rectangle _lastBounds;
    private int _lastDpi;
    private byte _lastAlpha;
    private GraphicsPath? _lastOutline;
    private nint _owner;

    internal static int PaddingFor(int dpi)=>ToolbarShadowRenderer.Pad(Values,dpi);

    // Same SDF and opacity mask as every toolbar capsule. Larger popovers
    // keep their actual corner radius; no extra opacity multiplier.
    internal static Bitmap CreateRounded(Size size,int radius,int dpi)=>
        ToolbarShadowRenderer.Create(size,dpi,Values,radius);

    // The Downloads beak is not a rounded rectangle. Draw the same directional
    // smoothstep penumbra around the path, overwriting rather than stacking alpha.
    internal static Bitmap CreateOutline(Size size,GraphicsPath outline,int dpi)
    {
        var values=Values;
        int pad=PaddingFor(dpi);
        var raster=new Bitmap(size.Width+2*pad,size.Height+2*pad,PixelFormat.Format32bppPArgb);
        using var g=Graphics.FromImage(raster);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.CompositingMode=CompositingMode.SourceCopy;
        g.TranslateTransform(pad,pad);
        float extent=values.Spread*dpi/96f;
        float peak=255*values.Opacity/100f;
        double angle=values.Direction*Math.PI/180;
        using var shift=new Matrix();
        shift.Translate((float)Math.Cos(angle)*extent*.62f,(float)Math.Sin(angle)*extent*.62f);
        using var cast=(GraphicsPath)outline.Clone();
        cast.Transform(shift);
        int steps=Math.Max(1,(int)Math.Ceiling(extent*2));
        for(int i=steps;i>=1;i--){
            float t=(i-.5f)/steps;
            int opacity=(int)Math.Round(peak*(1-t*t*(3-2*t)));
            using var band=new Pen(Color.FromArgb(opacity,0,0,0),extent*2*i/steps){LineJoin=LineJoin.Round};
            g.DrawPath(band,cast);
        }
        using(var fill=new SolidBrush(Color.FromArgb((int)Math.Round(peak),0,0,0)))g.FillPath(fill,cast);
        // Do not darken the translucent popup face.
        g.FillPath(Brushes.Transparent,outline);
        return raster;
    }

    internal static bool CheckRoundedFalloffForFixture()
    {
        var size=new Size(160,80);int dpi=96;
        int pad=PaddingFor(dpi),bottom=pad+size.Height,mid=pad+size.Width/2;
        using var raster=CreateRounded(size,10,dpi);
        using var toolbar=ToolbarShadowRenderer.Create(size,dpi,ToolbarShadowValues.Default,10);
        var alpha=Enumerable.Range(bottom,pad).Select(y=>(int)raster.GetPixel(mid,y).A).ToArray();
        if(Values!=new ToolbarShadowValues(6,3,90) || raster.Size!=toolbar.Size ||
            raster.GetPixel(mid,bottom-1).A!=0 || alpha.Max()>8 || alpha[1]==0 || alpha[^1]!=0 ||
            !alpha.Zip(alpha.Skip(1)).All(pair=>pair.First>=pair.Second) ||
            alpha.Distinct().Count()<4 ||
            alpha[1]<=raster.GetPixel(mid,pad-2).A)return false;
        for(int y=0;y<raster.Height;y+=3)for(int x=0;x<raster.Width;x+=3)
            if(raster.GetPixel(x,y)!=toolbar.GetPixel(x,y))return false;
        using var outline=SafariSearchPopup.Round(new Rectangle(Point.Empty,size),10);
        using var shaped=CreateOutline(size,outline,dpi);
        return shaped.GetPixel(mid,pad+size.Height/2).A==0 &&
            shaped.GetPixel(mid,bottom+1).A>shaped.GetPixel(mid,pad-2).A &&
            shaped.GetPixel(mid,bottom+1).A<=8;
    }
    internal void Show(Control popup, GraphicsPath outline,int? roundedRadius=null,double visibility=1,Rectangle? visibleBounds=null)
    {
        if (visibility<=0 || SystemInformation.HighContrast || !popup.Visible || !popup.IsHandleCreated ||
            popup.Width<6 || popup.Height<6) { Hide();return; }
        var anchor=popup.RectangleToScreen(visibleBounds??popup.ClientRectangle);
        int dpi=popup.DeviceDpi;
        byte alpha=(byte)Math.Clamp((int)Math.Round(255*visibility),0,255);
        if (Handle!=0 && _owner==popup.Handle && anchor==_lastBounds && dpi==_lastDpi && alpha==_lastAlpha &&
            _lastOutline is {} prior && prior.PathPoints.SequenceEqual(outline.PathPoints) &&
            prior.PathTypes.SequenceEqual(outline.PathTypes)) return;
        if (Handle!=0 && _owner!=popup.Handle) Hide();
        _owner=popup.Handle;
        if (Handle==0) CreateHandle(new CreateParams {
            Parent=_owner, Style=unchecked((int)0x80000000),
            ExStyle=0x08000000 | 0x00080000 | 0x00000080 | 0x00000020 // no activate, layered, tool, click-through
        });

        int pad=PaddingFor(dpi);
        Size extent=new(anchor.Width+2*pad,anchor.Height+2*pad);
        using var bitmap=roundedRadius is int radius?CreateRounded(anchor.Size,radius,dpi):CreateOutline(anchor.Size,outline,dpi);

        nint dc=CreateCompatibleDC(0);
        if (dc==0) {Hide();return;}
        nint dib=0,old=0;
        bool drawn=false;
        try {
            var header=new BitmapInfo { Size=40, Width=extent.Width, Height=-extent.Height, Planes=1, Bits=32 };
            dib=CreateDIBSection(dc,ref header,0,out nint pixels,0,0);
            if (dib==0 || pixels==0) return;
            old=SelectObject(dc,dib);
            if (old==0 || old==-1) return;
            var data=bitmap.LockBits(new Rectangle(Point.Empty,extent),ImageLockMode.ReadOnly,bitmap.PixelFormat);
            try {
                var row=new byte[extent.Width*4];
                for (int y=0;y<extent.Height;y++) {
                    Marshal.Copy(data.Scan0+y*data.Stride,row,0,row.Length);
                    Marshal.Copy(row,0,pixels+y*row.Length,row.Length);
                }
            } finally { bitmap.UnlockBits(data); }
            Point position=new(anchor.Left-pad,anchor.Top-pad), source=Point.Empty;
            var blend=new Blend { Opacity=alpha, AlphaFormat=1 };
            drawn=UpdateLayeredWindow(Handle,0,ref position,ref extent,dc,ref source,0,ref blend,2);
            if (!drawn) return;
            _lastBounds=anchor;_lastDpi=dpi;_lastAlpha=alpha;
            _lastOutline?.Dispose();_lastOutline=(GraphicsPath)outline.Clone();
            ShowWindow(Handle,4); // SW_SHOWNOACTIVATE
        } finally {
            if (old!=0 && old!=-1) SelectObject(dc,old);
            if (dib!=0) DeleteObject(dib);
            DeleteDC(dc);
            if (!drawn) Hide();
        }
    }

    private void Hide()
    {
        if (Handle!=0) DestroyHandle();
        _owner=0;
        _lastOutline?.Dispose();_lastOutline=null;
    }
    public void Dispose()=>Hide();

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        internal int Size,Width,Height;
        internal ushort Planes,Bits;
        internal int Compression,ImageSize,XRate,YRate,Colors,ImportantColors;
    }
    [StructLayout(LayoutKind.Sequential,Pack=1)]
    private struct Blend { internal byte Operation,Flags,Opacity,AlphaFormat; }

    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateDIBSection(nint dc,ref BitmapInfo info,uint use,out nint pixels,nint section,uint offset);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc,nint handle);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd,int command);
    [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(nint hwnd,nint screen,ref Point position,ref Size size,
        nint sourceDc,ref Point source,int key,ref Blend blend,uint flags);
}