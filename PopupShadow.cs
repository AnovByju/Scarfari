using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// A popup's shadow is independent of its glass, input region and activation.
internal sealed class PopupShadow : NativeWindow, IDisposable
{
    internal const float Strength=.91f;
    internal static int Alpha(int baseline)=>(int)Math.Round(baseline*Strength);
    internal bool IsShowingForCheck => Handle!=0 && IsWindowVisible(Handle);
    private Rectangle _lastBounds;
    private int _lastDpi;
    private GraphicsPath? _lastOutline;
    private nint _owner;

    internal static int PaddingFor(int dpi)=>Math.Max(5,(int)Math.Round(8*dpi/96f));

    // Signed distance yields one continuous penumbra, not several outlined bands.
    // The glass silhouette itself is not darkened, including on a layered HWND.
    internal static Bitmap CreateRounded(Size size,int radius,int dpi,float strength=1)
    {
        int pad=PaddingFor(dpi);
        var raster=new Bitmap(size.Width+2*pad,size.Height+2*pad,PixelFormat.Format32bppPArgb);
        float scale=dpi/96f;
        float hw=size.Width/2f,hh=size.Height/2f;
        radius=Math.Min(radius,(int)Math.Min(hw,hh));
        float extent=5.0f*scale,shift=1.7f*scale;
        var data=raster.LockBits(new Rectangle(Point.Empty,raster.Size),ImageLockMode.WriteOnly,raster.PixelFormat);
        try {
            byte[] row=new byte[raster.Width*4];
            for(int y=0;y<raster.Height;y++){
                float fy=y+.5f-pad-hh;
                for (int x=0;x<raster.Width;x++){
                    float fx=x+.5f-pad-hw;
                    float edge=Distance(fx,fy);
                    float drop=Math.Clamp((Distance(fx,fy-shift)+shift*.45f)/extent,0,1);
                    float coverage=Math.Clamp(edge+.5f,0,1);
                    float falloff=1-drop*drop*(3-2*drop);
                    row[x*4+3]=(byte)Math.Round(30*strength*coverage*falloff);
                }
                Marshal.Copy(row,0,data.Scan0+y*data.Stride,row.Length);
            }
        } finally { raster.UnlockBits(data); }
        return raster;

        float Distance(float x,float y){
            float u=Math.Abs(x)-hw+radius,v=Math.Abs(y)-hh+radius;
            float a=Math.Max(0,u),b=Math.Max(0,v);
            return Math.Min(Math.Max(u,v),0)+MathF.Sqrt(a*a+b*b)-radius;
        }
    }

    internal static bool CheckRoundedFalloffForFixture()
    {
        var size=new Size(160,80);
        int pad=PaddingFor(96), bottom=pad+size.Height, mid=pad+size.Width/2;
        using var raster=CreateRounded(size,10,96,Strength);
        var alpha=Enumerable.Range(bottom,pad).Select(y=>(int)raster.GetPixel(mid,y).A).ToArray();
        return raster.GetPixel(mid,bottom-1).A==0 && alpha[1]>0 && alpha[^1]==0 &&
            alpha.Skip(1).Zip(alpha.Skip(2)).All(pair=>pair.First>=pair.Second) &&
            alpha.Distinct().Count()>=4;
    }

    internal void Show(Control popup, GraphicsPath outline,int? roundedRadius=null)
    {
        if (SystemInformation.HighContrast || !popup.Visible || !popup.IsHandleCreated ||
            popup.Width<6 || popup.Height<6) { Hide();return; }
        var anchor=popup.RectangleToScreen(popup.ClientRectangle);
        int dpi=popup.DeviceDpi;
        if (Handle!=0 && _owner==popup.Handle && anchor==_lastBounds && dpi==_lastDpi &&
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
        using var bitmap=roundedRadius is int radius?CreateRounded(anchor.Size,radius,dpi):
            new Bitmap(extent.Width,extent.Height,PixelFormat.Format32bppPArgb);
        if(roundedRadius is null) using (var canvas=Graphics.FromImage(bitmap)) {
            canvas.SmoothingMode=SmoothingMode.AntiAlias;
            canvas.TranslateTransform(pad,pad);
            int steps=Math.Max(3,(int)Math.Round(4*dpi/96f));
            using var shift=new Matrix();
            shift.Translate(0,(float)Math.Round(2*dpi/96f));
            using var cast=(GraphicsPath)outline.Clone();
            cast.Transform(shift);
            for (int i=steps;i>=1;i--) {
                using var band=new Pen(Color.FromArgb(i==1?22:11,0,0,0),i*2) { LineJoin=LineJoin.Round };
                canvas.DrawPath(band,cast);
            }
            canvas.CompositingMode=CompositingMode.SourceCopy;
            canvas.FillPath(Brushes.Transparent,outline);
        }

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
            var blend=new Blend { Opacity=(byte)Alpha(255), AlphaFormat=1 };
            drawn=UpdateLayeredWindow(Handle,0,ref position,ref extent,dc,ref source,0,ref blend,2);
            if (!drawn) return;
            _lastBounds=anchor;_lastDpi=dpi;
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