using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal enum HomeAppearance { Pastel, Pink, Dark, Custom, FoldedLight, FoldedDark, FoldedRose, FoldedGold, TidalCoast, BotanicalSketch, MidnightAurora, TerrazzoStudio, NightGrid }

internal static partial class StartWallpaper
{
    private static readonly Lazy<Bitmap> Art = new(Render);
    private static readonly Lazy<string> Url = new(() => {
        using var data = new MemoryStream();
        Art.Value.Save(data, ImageFormat.Png);
        return "data:image/png;base64," + Convert.ToBase64String(data.ToArray());
    });
    private static readonly Lazy<Bitmap> Pink = new(RenderPink);
    private static readonly Lazy<string> PinkUrl = new(() => {
        using var data = new MemoryStream();
        Pink.Value.Save(data, ImageFormat.Png);
        return "data:image/png;base64," + Convert.ToBase64String(data.ToArray());
    });
    internal static string DataUrl => Url.Value;
    internal static string PinkDataUrl => PinkUrl.Value;
    private static Bitmap BitmapFor(HomeAppearance appearance) => appearance switch { HomeAppearance.Pink=>Pink.Value, HomeAppearance.FoldedLight=>FoldedLightSample.Value, HomeAppearance.FoldedDark=>FoldedDarkSample.Value, HomeAppearance.FoldedRose=>FoldedRoseSample.Value, HomeAppearance.FoldedGold=>FoldedGoldSample.Value, HomeAppearance.TidalCoast=>CoastSample.Value, HomeAppearance.BotanicalSketch=>BotanicalSample.Value, HomeAppearance.MidnightAurora=>AuroraSample.Value, HomeAppearance.TerrazzoStudio=>TerrazzoSample.Value, HomeAppearance.NightGrid=>GridSample.Value, HomeAppearance.Custom=>_custom ?? Art.Value, _=>Art.Value };

    internal static Color At(float u, float v, HomeAppearance appearance = HomeAppearance.Pastel)
    {
        var image = BitmapFor(appearance);
        return image.GetPixel(Math.Clamp((int)(u * image.Width), 0, image.Width - 1),
            Math.Clamp((int)(v * image.Height), 0, image.Height - 1));
    }

    private static Bitmap? _windowRaster;
    private static HomeAppearance _windowAppearance;
    private static Size _windowPainted, _softPainted;
    private static Bitmap? _softRaster, _softWindow;
    private static HomeAppearance _softAppearance;
    private static HomeAppearance _popupSoftAppearance;
    private static Size _popupSoftPainted;
    private static Bitmap? _popupSoftRaster,_popupSoftWindow;
    private static long _lastRasterUse;
    internal static void TrimInactiveRasters()
    {
        // Shared across windows. Give fast tab switches a grace period and
        // retain the small artwork so the next Start Page can rebuild lazily.
        if (Environment.TickCount64-_lastRasterUse < 8000) return;
        _windowRaster?.Dispose();
        _softWindow?.Dispose();
        _popupSoftWindow?.Dispose();
        _windowRaster=_softWindow=_popupSoftWindow=null;
        _windowPainted=_softPainted=_popupSoftPainted=Size.Empty;
    }
    internal static void PaintSoftWindow(Graphics g,Rectangle frame,Rectangle clip,HomeAppearance appearance,bool forPopup=false)
    {
        ref var raster=ref (forPopup?ref _popupSoftRaster:ref _softRaster);
        ref var window=ref (forPopup?ref _popupSoftWindow:ref _softWindow);
        ref var cachedAppearance=ref (forPopup?ref _popupSoftAppearance:ref _softAppearance);
        ref var painted=ref (forPopup?ref _popupSoftPainted:ref _softPainted);
        if (frame.Width<1 || frame.Height<1) return;
        if (raster is null || cachedAppearance!=appearance) {
            raster?.Dispose();
            painted=Size.Empty;
            raster=new Bitmap(42,28,PixelFormat.Format32bppArgb);
            cachedAppearance=appearance;
            var low=new Rectangle(Point.Empty,raster.Size);
            using (var target=Graphics.FromImage(raster)) Paint(target,low,low,appearance);
            if(forPopup)GlassBackdrop.BlurPopupBackdrop(raster);
            else GlassBackdrop.BlurOwnedBackdrop(raster,radius:1);
        }
        var state=g.Save();
        g.SetClip(clip,CombineMode.Intersect);
        if ((long)frame.Width*frame.Height<=12_000_000) {
            bool allocated=EnsureRaster(ref window,frame.Size);
            if (allocated || painted!=frame.Size) {
                using var canvas=Graphics.FromImage(window!);
                DrawSoft(canvas,new Rectangle(Point.Empty,frame.Size),raster);
                painted=frame.Size;
            }
            DrawRasterSlice(g,window!,frame,clip);
        } else DrawSoft(g,frame,raster);
        g.Restore(state);
        static void DrawSoft(Graphics target,Rectangle destination,Bitmap? raster) {
            target.InterpolationMode=InterpolationMode.HighQualityBicubic;
            using var attrs=new ImageAttributes();
            attrs.SetWrapMode(WrapMode.TileFlipXY);
            if (raster is { } soft) target.DrawImage(soft,destination,0,0,soft.Width,soft.Height,GraphicsUnit.Pixel,attrs);
        }
    }

    // Unobstructed window background in 26-Tahoe-Safari-Start-Page.png.
    internal static Color PlainLight => SystemInformation.HighContrast?SystemColors.Window:Color.FromArgb(226,228,229);
    internal static Color SolidStartColor => SystemInformation.HighContrast ? SystemColors.Window : Color.FromArgb(54,54,54);
    internal static Color SolidStartChrome => SystemInformation.HighContrast ? SystemColors.Window : Color.FromArgb(30,30,30);
    internal static Color ChromeColor(ChromePalette palette) => SystemInformation.HighContrast ? SystemColors.Window :
        ChromePalette.Mix(palette.Frame, palette.Light ? Color.FromArgb(249,250,252) : Color.FromArgb(24,26,29),.45f);
    internal static void PaintToolbar(Graphics g,Rectangle image,Rectangle bounds,HomeAppearance art,ChromePalette palette,bool bottomEdge=false,bool safariGlass=false)
    {
        if(bounds.Width<1 || bounds.Height<1)return;
        if(SystemInformation.HighContrast){PaintChrome(g,bounds,palette,bottomEdge);return;}
        PaintWindow(g,image,bounds,art);
        if(safariGlass) {
            if(art==HomeAppearance.Pink) {
                // Pale rose glass measured from the provided reference. Keep drawing
                // the same wallpaper from the window origin under both bars.
                using var pearl=new SolidBrush(Color.FromArgb(54,219,224,233));
                g.FillRectangle(pearl,bounds);
            }
            // Dark Safari glass uses the actual continuous wallpaper here.
            // Keep the individual glass capsules; do not tint the entire row.
            return;
        }
        using var veil=new SolidBrush(Color.FromArgb(palette.Light?113:170,ChromeColor(palette)));
        g.FillRectangle(veil,bounds);
        if(bottomEdge) PaintChrome(g,new Rectangle(bounds.Left,bounds.Bottom-1,bounds.Width,1),palette,true);
    }
    internal static void PaintChrome(Graphics g,Rectangle bounds,ChromePalette palette,bool bottomEdge=false)
    {
        if(bounds.Width<1 || bounds.Height<1)return;
        // The tabs use an opaque backing so the toolbar and page read as distinct layers.
        var previous=g.SmoothingMode;
        g.SmoothingMode=SmoothingMode.None;
        using var matte=new SolidBrush(ChromeColor(palette));
        g.FillRectangle(matte,bounds);
        if(bottomEdge){
            using var seam=new SolidBrush(ChromePalette.Mix(ChromeColor(palette),palette.Ink,palette.Light?.18f:.25f));
            g.FillRectangle(seam,bounds.Left,bounds.Bottom-1,bounds.Width,1);
        }
        g.SmoothingMode=previous;
    }

    internal static void PaintStart(Graphics g,Rectangle image,Rectangle visible,HomeAppearance appearance,bool light=false)
    {
        if (appearance!=HomeAppearance.Dark && !SystemInformation.HighContrast) PaintWindow(g,image,visible,appearance);
        else {
            using var fill=new SolidBrush(light?PlainLight:SolidStartColor);
            g.FillRectangle(fill,visible);
        }
    }

    // Warm each raster once per capacity band instead of allocating an entire
    // window-sized bitmap again for every pixel the user drags.
    private static bool EnsureRaster(ref Bitmap? raster,Size size)
    {
        _lastRasterUse=Environment.TickCount64;
        if (raster is not null && raster.Width>=size.Width && raster.Height>=size.Height) return false;
        int width=Math.Max(raster?.Width ?? 0,(size.Width+127)&~127);
        int height=Math.Max(raster?.Height ?? 0,(size.Height+127)&~127);
        if ((long)width*height>12_000_000) { width=size.Width; height=size.Height; }
        var next=new Bitmap(width,height,PixelFormat.Format24bppRgb);
        raster?.Dispose();
        raster=next;
        return true;
    }

    internal static void PaintWindow(Graphics g,Rectangle image,Rectangle visible,HomeAppearance appearance)
    {
        if(image.Width<1 || image.Height<1) return;
        if((long)image.Width*image.Height>12_000_000) { Paint(g,image,visible,appearance); return; }
        bool allocated=EnsureRaster(ref _windowRaster,image.Size);
        if(allocated || _windowPainted!=image.Size || _windowAppearance!=appearance) {
            using var canvas=Graphics.FromImage(_windowRaster!);
            var dimensions=new Rectangle(Point.Empty,image.Size);
            Paint(canvas,dimensions,dimensions,appearance);
            _windowPainted=image.Size;
            _windowAppearance=appearance;
        }
        DrawRasterSlice(g,_windowRaster!,image,visible);
    }

    // Every Start Page child HWND composites its own wallpaper. Give GDI+
    // only that dirty rectangle, not a window-sized bitmap request per child.
    internal static readonly bool FullRasterTimingBaseline=Environment.GetEnvironmentVariable("SCARFARI_QA_SIDEBAR_FULL_RASTER")=="1";
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct DibHeader
    {
        internal uint size;
        internal int width,height;
        internal ushort planes,bits;
        internal uint compression,imageSize;
        internal int xPels,yPels;
        internal uint used,important;
    }
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern int SaveDC(nint dc);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool RestoreDC(nint dc,int saved);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern int ExtSelectClipRgn(nint dc,nint region,int mode);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern int SetDIBitsToDevice(
        nint dc,int xDest,int yDest,uint dwWidth,uint dwHeight,int xSrc,int ySrc,
        uint startScan,uint cLines,nint lpvBits,ref DibHeader lpbmi,uint colorUse);

    private static bool TryBlit1To1(Graphics g,Bitmap bitmap,Rectangle slice,Rectangle frame,bool opaque)
    {
        var format=bitmap.PixelFormat;
        if(format!=PixelFormat.Format24bppRgb &&
           !(opaque && format is PixelFormat.Format32bppArgb or PixelFormat.Format32bppPArgb))
            return false;
        int sx=slice.X-frame.X, sy=slice.Y-frame.Y;
        if(sx<0 || sy<0 || sx+slice.Width>bitmap.Width || sy+slice.Height>bitmap.Height)
            return false;
        var pts=new PointF[]{ slice.Location, new(slice.Right,slice.Bottom) };
        g.TransformPoints(CoordinateSpace.Device,CoordinateSpace.World,pts);
        int dx=(int)MathF.Round(pts[0].X), dy=(int)MathF.Round(pts[0].Y);
        int dw=(int)MathF.Round(pts[1].X)-dx, dh=(int)MathF.Round(pts[1].Y)-dy;
        // Skip fast path if rotated, scaled, or negative-sized.
        if(dw!=slice.Width || dh!=slice.Height || dw<=0 || dh<=0) return false;
        int depth=Image.GetPixelFormatSize(format);
        var data=bitmap.LockBits(new Rectangle(0,0,bitmap.Width,bitmap.Height),ImageLockMode.ReadOnly,format);
        try {
            int expectedStride=((bitmap.Width*depth/8+3)&~3);
            if(data.Stride!=expectedStride) return false;
            // Top-down sub-DIB of exactly dh rows so ySrc=0 starts at row sy.
            var header=new DibHeader {
                size=40, width=bitmap.Width, height=-dh,
                planes=1, bits=(ushort)depth
            };
            using var clip=g.Clip;
            nint region=clip.GetHrgn(g);
            try {
                nint dc=g.GetHdc();
                int saved=SaveDC(dc);
                try {
                    if(saved==0) return false;
                    if(region!=0 && ExtSelectClipRgn(dc,region,1)==0) return false;
                    int copied=SetDIBitsToDevice(dc,dx,dy,(uint)dw,(uint)dh,sx,0,
                        0,(uint)dh,data.Scan0+sy*data.Stride,ref header,0);
                    return copied==dh;
                } finally {
                    if(saved!=0) RestoreDC(dc,saved);
                    g.ReleaseHdc(dc);
                }
            } finally {
                if(region!=0) clip.ReleaseHrgn(region);
            }
        } finally {
            bitmap.UnlockBits(data);
        }
    }

    internal static void DrawRasterSlice(Graphics g,Bitmap bitmap,Rectangle frame,Rectangle visible,bool opaque=false)
    {
        var slice=Rectangle.Intersect(visible,frame);
        if (FullRasterTimingBaseline) {
            var state=g.Save();
            g.SetClip(slice,CombineMode.Intersect);
            g.DrawImageUnscaled(bitmap,frame.Location);
            g.Restore(state);
            return;
        }
        slice=Rectangle.Intersect(slice,Rectangle.Ceiling(g.VisibleClipBounds));
        if (slice.Width<=0 || slice.Height<=0) return;
        if (TryBlit1To1(g,bitmap,slice,frame,opaque)) return;
        var saved=g.Save();
        g.InterpolationMode=InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode=PixelOffsetMode.Half;
        g.DrawImage(bitmap,slice,slice.X-frame.X,slice.Y-frame.Y,slice.Width,slice.Height,GraphicsUnit.Pixel);
        g.Restore(saved);
    }

    internal static void Paint(Graphics g, Rectangle image, Rectangle visible, HomeAppearance appearance = HomeAppearance.Pastel)
    {
        if (image.Width < 1 || image.Height < 1) return;
        if (image.Left > visible.Left) {
            using var edge = new SolidBrush(At(0, Math.Clamp((visible.Top-image.Top)/(float)image.Height,0,1),appearance));
            g.FillRectangle(edge, visible.Left, visible.Top, image.Left-visible.Left, visible.Height);
        }
        var prior = g.Save();
        g.SetClip(visible, CombineMode.Intersect);
        if (HasVectorArt(appearance)) {
            DrawIllustration(g,image,appearance);
            g.Restore(prior);
            return;
        }
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        var source=BitmapFor(appearance);
        using var attrs=new ImageAttributes();
        attrs.SetWrapMode(WrapMode.TileFlipXY); // Bilinear edge samples must not blend with unpainted backing.
        var crop=appearance==HomeAppearance.Custom ? Cover(source.Size,image.Size) : new Rectangle(Point.Empty,source.Size);
        g.DrawImage(source,image,crop.X,crop.Y,crop.Width,crop.Height,GraphicsUnit.Pixel,attrs);
        g.Restore(prior);
    }

    private static Bitmap RenderPink()
    {
        var bitmap = new Bitmap(1000,650,PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0,0,1000,650);
        using var sky = new LinearGradientBrush(rect,Color.FromArgb(252,236,231),Color.FromArgb(245,199,223),100f);
        g.FillRectangle(sky,rect);
        void Layer(Color top, Color bottom, PointF start,PointF c1, PointF c2,PointF knot,PointF c3,PointF c4,PointF end)
        {
            using var path = new GraphicsPath();
            path.AddBezier(start,c1,c2,knot);
            path.AddBezier(knot,c3,c4,end);
            path.AddLine(end,new PointF(1001,651));
            path.AddLine(1001,651,-1,651);
            path.CloseFigure();
            using var fill = new LinearGradientBrush(rect,top,bottom,60f);
            g.FillPath(fill,path);
            using var rim = new Pen(Color.FromArgb(42,255,249,248),1);
            g.DrawPath(rim,path);
        }
        Layer(Color.FromArgb(250,222,226),Color.FromArgb(252,184,211),new(-1,184),new(199,105),new(432,170),new(601,120),new(740,66),new(850,36),new(1001,135));
        Layer(Color.FromArgb(251,210,226),Color.FromArgb(238,176,216),new(-1,226),new(153,240),new(262,178),new(421,220),new(625,269),new(750,254),new(1001,219));
        Layer(Color.FromArgb(190,179,224),Color.FromArgb(248,172,211),new(-1,363),new(146,414),new(217,295),new(355,320),new(476,325),new(190,757),new(1001,420));
        return bitmap;
    }

    private static Bitmap Render()
    {
        var bitmap = new Bitmap(1000, 650, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle all = new(0,0,1000,650);
        using var background = new LinearGradientBrush(all, Color.FromArgb(180,205,225), Color.FromArgb(236,242,193), 24f);
        g.FillRectangle(background, all);
        void Ribbon(Color light, Color dark, Action<GraphicsPath> build)
        {
            using var path = new GraphicsPath();
            build(path);
            path.CloseFigure();
            using var fill = new LinearGradientBrush(all, light, dark, 52f);
            using var rim = new Pen(Color.FromArgb(118,255,255,248),1.5f);
            g.FillPath(fill,path);
            g.DrawPath(rim,path);
        }
        Ribbon(Color.FromArgb(217,232,213),Color.FromArgb(176,201,208), p => {
            p.AddBezier(38,-24,-7,90,-20,151,49,290);
            p.AddBezier(49,290,134,475,290,569,199,684);
            p.AddLine(199,684,-34,684);
            p.AddLine(-34,684,-34,-24);
        });
        Ribbon(Color.FromArgb(147,166,216),Color.FromArgb(218,233,234), p => {
            p.AddBezier(97,-33,101,31,109,131,169,161);
            p.AddBezier(169,161,266,228,326,119,374,41);
            p.AddBezier(374,41,394,10,407,-10,413,-33);
        });
        Ribbon(Color.FromArgb(190,211,226),Color.FromArgb(225,234,208), p => {
            p.AddBezier(426,-40,400,73,318,236,282,395);
            p.AddBezier(282,395,261,494,307,594,356,691);
            p.AddLine(356,691,498,691);
            p.AddBezier(498,691,398,582,384,498,411,368);
            p.AddBezier(411,368,441,227,473,57,530,-40);
        });
        Ribbon(Color.FromArgb(218,233,212),Color.FromArgb(182,203,218), p => {
            p.AddBezier(520,681,500,516,464,316,503,144);
            p.AddBezier(503,144,548,-29,665,-61,752,58);
            p.AddBezier(752,58,856,194,830,464,880,681);
            p.AddLine(880,681,790,681);
            p.AddBezier(790,681,741,485,767,248,704,138);
            p.AddBezier(704,138,650,38,569,73,551,199);
            p.AddBezier(551,199,529,348,571,561,610,681);
        });
        Ribbon(Color.FromArgb(216,231,204),Color.FromArgb(248,246,183), p => {
            p.AddBezier(1020,-26,905,-31,817,79,816,211);
            p.AddBezier(816,211,810,418,974,520,1000,665);
            p.AddLine(1000,665,1040,665);
        });
        Ribbon(Color.FromArgb(231,238,199),Color.FromArgb(249,246,177), p => {
            p.AddBezier(1020,25,927,46,887,132,911,251);
            p.AddBezier(911,251,933,360,1006,402,1040,478);
        });
        return bitmap;
    }
}
