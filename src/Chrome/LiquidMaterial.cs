using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// WinForms material: no screen capture. The optional texture is a small,
 // in-memory rendering of the app's own Start Page, sampled in window coordinates.
internal sealed class GlassBackdrop : IDisposable
{
    private readonly Bitmap _blurred;
    private Bitmap? _downloadsGaussian,_downloadsBase;
    internal Rectangle Frame { get; }
    internal bool IsStartScene { get; private init; }
    private Func<bool>? _websiteValidity;
    internal bool IsWebsiteRaster { get; private init; }
    internal bool IsFreshWebsite => _websiteValidity?.Invoke()==true;
    internal bool HasOwnedPixels => IsStartScene || IsFreshWebsite;
    internal void SetPageColorValidity(Func<bool> validity) => _websiteValidity=validity;
    internal static GlassBackdrop FromOwnedWebsite(Bitmap source,Rectangle frame,Func<bool> validity,bool downloadsMotion=false) =>
        new(source,frame,startScene:false,downloadsMotion:downloadsMotion) { _websiteValidity=validity, IsWebsiteRaster=true };
    internal GlassBackdrop(Bitmap source,Rectangle frame,bool startScene=true,bool downloadsMotion=false)
    {
        Frame=frame;
        IsStartScene=startScene;
        var step=new Bitmap(Math.Clamp(source.Width/12,26,96),Math.Clamp(source.Height/12,19,64),PixelFormat.Format32bppArgb);
        try {
            using (var canvas=Graphics.FromImage(step)) {
                canvas.InterpolationMode=InterpolationMode.HighQualityBicubic;
                canvas.DrawImage(source,new Rectangle(Point.Empty,step.Size));
            }
            if (startScene) BlurPopupBackdrop(step);
            else BlurWebsiteGaussian(step);
            if(!startScene) LimitPopupHighlights(step);
            // The Downloads reveal needs two visibly different, prefiltered
            // textures. Keep no full-resolution page pixels. Ordinary website
            // popups still retain only their existing single blurred texture.
            if(startScene || downloadsMotion){
                var fine=new Bitmap(Math.Clamp(source.Width/5,26,220),Math.Clamp(source.Height/5,19,150),PixelFormat.Format32bppArgb);
                try{
                    using(var g=Graphics.FromImage(fine)){
                        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                        g.DrawImage(source,new Rectangle(Point.Empty,fine.Size));
                    }
                    BlurWebsiteGaussian(fine,.70);
                    if(!startScene)LimitPopupHighlights(fine);
                    _downloadsBase=fine;
                }catch{fine.Dispose();throw;}
            }
            _blurred=step;
        } catch {step.Dispose();throw;}
    }
    private GlassBackdrop(Bitmap bitmap,Rectangle frame,byte ownBitmap)
    {
        Frame=frame;
        _blurred=bitmap;
    }
    internal GlassBackdrop CloneAt(Rectangle frame) => new((Bitmap)_blurred.Clone(),frame,(byte)0) { IsStartScene=IsStartScene,_downloadsBase=_downloadsBase is null?null:(Bitmap)_downloadsBase.Clone() };
    internal static GlassBackdrop? FromPageSwatches(Color[] samples,Rectangle frame)
    {
        if (samples.Length!=15 || frame.Width<1 || frame.Height<1) return null;
        var bitmap=new Bitmap(5,3,PixelFormat.Format32bppArgb);
        for(int j=0;j<samples.Length;j++)bitmap.SetPixel(j%5,j/5,samples[j]);
        LimitPopupHighlights(bitmap);
        return new GlassBackdrop(bitmap,frame,(byte)0);
    }
    private static void LimitPopupHighlights(Bitmap source)
    {
        // Retain shadows and midtones, compress highlights so labels stay legible.
        for(int y=0;y<source.Height;y++) for(int x=0;x<source.Width;x++) {
            var c=source.GetPixel(x,y);
            int peak=Math.Max(c.R,Math.Max(c.G,c.B));
            if(peak<=142)continue;
            float ratio=(142+(peak-142)*.34f)/peak;
            source.SetPixel(x,y,Color.FromArgb((int)(c.R*ratio),(int)(c.G*ratio),(int)(c.B*ratio)));
        }
    }
    internal const double PopupBlurScale=.77;
    private const double WebsiteGaussianSigma=1.55;

    internal static void BlurPopupBackdrop(Bitmap small,double scale=PopupBlurScale)
    {
        // Each former three-tap box pass had variance 2/3. Variances add across
        // passes; scale the radius (standard deviation), not tint or opacity.
        int neighbor=(int)Math.Round(10000*scale*scale/3);
        BlurOwnedBackdrop(small,radius:1,neighborWeight:neighbor,centerWeight:10000-2*neighbor);
    }

    private static void BlurWebsiteGaussian(Bitmap small,double sigma=WebsiteGaussianSigma)
    {
        // True separable Gaussian on the backdrop texture only. Clamp borders
        // so blur never introduces a dark seam at the viewport's edges.
        int radius=Math.Max(1,(int)Math.Ceiling(3*sigma));
        const int scale=16384;
        Span<double> kernel=stackalloc double[radius+1];
        double total=0;
        for(int i=0;i<=radius;i++){
            kernel[i]=Math.Exp(-(i*i)/(2*sigma*sigma));
            total+=i==0?kernel[i]:2*kernel[i];
        }
        Span<int> weight=stackalloc int[radius+1];
        int sides=0;
        for(int i=1;i<=radius;i++){
            weight[i]=(int)Math.Round(scale*kernel[i]/total);
            sides+=weight[i];
        }
        weight[0]=scale-2*sides;

        int w=small.Width,h=small.Height;
        var src=new int[w*h];
        var dst=new int[w*h];
        var bits=small.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
        try {
            for(int y=0;y<h;y++)Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),src,y*w,w);
            for(int axis=0;axis<2;axis++) {
                for(int y=0;y<h;y++) for(int x=0;x<w;x++) {
                    int red=0,green=0,blue=0;
                    for(int i=-radius;i<=radius;i++) {
                        int xx=axis==0?Math.Clamp(x+i,0,w-1):x, yy=axis==1?Math.Clamp(y+i,0,h-1):y;
                        int p=src[yy*w+xx], k=weight[Math.Abs(i)];
                        red+=((p>>16)&255)*k;
                        green+=((p>>8)&255)*k;
                        blue+=(p&255)*k;
                    }
                    dst[y*w+x]=unchecked((int)0xff000000)|((red+scale/2)/scale)<<16|
                        ((green+scale/2)/scale)<<8|((blue+scale/2)/scale);
                }
                (src,dst)=(dst,src);
            }
            for(int y=0;y<h;y++)Marshal.Copy(src,y*w,IntPtr.Add(bits.Scan0,y*bits.Stride),w);
        } finally {small.UnlockBits(bits);}
    }
    internal static void BlurOwnedBackdrop(Bitmap small,int radius=2,int neighborWeight=1,int centerWeight=1)
    {
        // Blur the already downscaled, app-owned background twice in each axis.
        // Flat edges are clamped, not filled with a black or transparent outside.
        int w=small.Width,h=small.Height,n=2*radius*neighborWeight+centerWeight;
        var src=new int[w*h];var dst=new int[w*h];
        var bits=small.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
        try {
            for(int y=0;y<h;y++)Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),src,y*w,w);
            for(int pass=0;pass<4;pass++) {
                bool horizontal=(pass&1)==0;
                for(int y=0;y<h;y++) for(int x=0;x<w;x++) {
                    int red=0,green=0,blue=0;
                    for(int i=-radius;i<=radius;i++) {
                        int xx=horizontal?Math.Clamp(x+i,0,w-1):x, yy=horizontal?y:Math.Clamp(y+i,0,h-1);
                                                int p=src[yy*w+xx],weight=i==0?centerWeight:neighborWeight;
                        red+=((p>>16)&255)*weight;green+=((p>>8)&255)*weight;blue+=(p&255)*weight;
                    }
                    dst[y*w+x]=unchecked((int)0xff000000)|(red/n)<<16|(green/n)<<8|blue/n;
                }
                (src,dst)=(dst,src);
            }
            for(int y=0;y<h;y++)Marshal.Copy(src,y*w,IntPtr.Add(bits.Scan0,y*bits.Stride),w);
        } finally {small.UnlockBits(bits);}
    }
    internal static bool CheckPopupBlurScaleForFixture()
    {
        using var original=new Bitmap(49,49,PixelFormat.Format32bppArgb);
        for(int y=0;y<original.Height;y++)original.SetPixel(24,y,Color.White);
        using var reduced=(Bitmap)original.Clone();
        BlurOwnedBackdrop(original,radius:1);
        BlurPopupBackdrop(reduced);
        static double Width(Bitmap b){
            double weight=0,variance=0;
            for(int x=0;x<b.Width;x++){
                int n=b.GetPixel(x,24).R;
                weight+=n;variance+=n*(x-24)*(x-24);
            }
            return Math.Sqrt(variance/weight);
        }
        using var website=new Bitmap(49,49,PixelFormat.Format32bppArgb);
        for(int y=0;y<website.Height;y++)website.SetPixel(24,y,Color.White);
        BlurWebsiteGaussian(website);
        return Math.Abs(Width(reduced)/Width(original)-PopupBlurScale)<.02 &&
               Math.Abs(Width(website)-WebsiteGaussianSigma)<.075 &&
               website.GetPixel(21,24).R>0 &&
               website.GetPixel(21,24).R==website.GetPixel(27,24).R &&
               website.GetPixel(24,24).R>website.GetPixel(23,24).R &&
               website.GetPixel(23,24).R>website.GetPixel(22,24).R;
    }

    internal void Paint(Graphics g,Point panelInOwner) { if(_websiteValidity is null || IsFreshWebsite)PaintAt(g,panelInOwner,Frame); }
    // Downloads opts into additional Gaussian frost. Cache only a blurred
    // derivative of the small, already privacy-safe owned backdrop.
    internal bool HasDownloadsBase=>_downloadsBase is not null && HasOwnedPixels;
    internal void PaintDownloadsBase(Graphics g,Point panelInOwner)
    {
        if(HasOwnedPixels)PaintTexture(g,panelInOwner,Frame,_downloadsBase??_blurred);
    }
    internal void PaintDownloadsFrost(Graphics g,Point panelInOwner)
    {
        if(!HasOwnedPixels)return;
        if(_downloadsGaussian is null){
            var candidate=(Bitmap)_blurred.Clone();
            try{BlurWebsiteGaussian(candidate,3.10);_downloadsGaussian=candidate;}
            catch{candidate.Dispose();throw;}
        }
        PaintTexture(g,panelInOwner,Frame,_downloadsGaussian);
    }
    internal void PaintAt(Graphics g,Point panelInOwner,Rectangle frame)=>
        PaintTexture(g,panelInOwner,frame,_blurred);
    private static void PaintTexture(Graphics g,Point panelInOwner,Rectangle frame,Bitmap texture)
    {
        var r=frame;r.Offset(-panelInOwner.X,-panelInOwner.Y);
        if(r.Width<1||r.Height<1)return;
        using var attrs=new ImageAttributes();
        attrs.SetWrapMode(WrapMode.TileFlipXY);
        var state=g.Save();
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.DrawImage(texture,r,0,0,texture.Width,texture.Height,GraphicsUnit.Pixel,attrs);
        g.Restore(state);
    }
    internal static bool CheckDownloadsFrostForFixture()
    {
        using var original=new Bitmap(588,588,PixelFormat.Format32bppArgb);
        using(var canvas=Graphics.FromImage(original)){
            canvas.Clear(Color.Black);
            canvas.FillRectangle(Brushes.White,270,0,48,original.Height);
        }
        using var glass=new GlassBackdrop(original,new Rectangle(Point.Empty,original.Size));
        using var less=new Bitmap(original.Width,original.Height);
        using var more=new Bitmap(original.Width,original.Height);
        using(var canvas=Graphics.FromImage(less))glass.PaintDownloadsBase(canvas,Point.Empty);
        using(var canvas=Graphics.FromImage(more))glass.PaintDownloadsFrost(canvas,Point.Empty);
        int center=original.Width/2,y=original.Height/2;
        // Additional Gaussian convolution broadens the visible light stripe
        // and lowers its peak; pixel validity is not affected.
        return less.GetPixel(center,y).R-more.GetPixel(center,y).R > 45 &&
               more.GetPixel(center-55,y).R > less.GetPixel(center-55,y).R &&
               glass._downloadsGaussian is not null && glass.HasDownloadsBase;
    }
    public void Dispose(){_downloadsBase?.Dispose();_downloadsBase=null;_downloadsGaussian?.Dispose();_downloadsGaussian=null;_blurred.Dispose();}
}

internal static class LiquidMaterial
{
    internal const int PopupRadius = 16;

    // A compact capsule should read as one piece, not a second panel on top of a panel.
    // The flat middle of the focused field matches the native edit control exactly.
    internal static Color FieldFace(ChromePalette colors) => SystemInformation.HighContrast ? SystemColors.Window :
        ChromePalette.Mix(colors.Face,colors.Frame,colors.Light?.16f:.24f);

    internal static LinearGradientBrush CompactTint(RectangleF bounds,ChromePalette colors,bool editing)
    {
        var face = editing ? FieldFace(colors) : ChromePalette.Mix(colors.Face,colors.Frame,colors.Light?.37f:.49f);
        if(SystemInformation.HighContrast) face=SystemColors.Window;
        var top=SystemInformation.HighContrast ? face : ChromePalette.Mix(face,Color.White,colors.Light?.13f:.07f);
        var bottom=SystemInformation.HighContrast ? face : ChromePalette.Mix(face,colors.Frame,colors.Light?.15f:.24f);
        var brush=new LinearGradientBrush(bounds,top,bottom,LinearGradientMode.Vertical);
        brush.InterpolationColors=editing
            ? new ColorBlend {Colors=[top,face,face,bottom],Positions=[0,.19f,.81f,1]}
            : new ColorBlend {Colors=[top,face,bottom],Positions=[0,.54f,1]};
        return brush;
    }

    // One cool-blue family across glass, with lighter ink on dark surfaces.
    internal static Color Hover(bool light,float amount=1) => SystemInformation.HighContrast
        ? SystemColors.Highlight : Color.FromArgb((int)((light?31:49)*Math.Clamp(amount,0,1)),Accent(light));
    internal static Color Selection(bool light) => SystemInformation.HighContrast
        ? SystemColors.Highlight : Color.FromArgb(light?54:75,Accent(light));
    internal static Color SelectionSolid(bool light) => SystemInformation.HighContrast
        ? SystemColors.Highlight : light ? Color.FromArgb(0,91,205) : Color.FromArgb(0,81,186);
    internal static Color Accent(bool light) => SystemInformation.HighContrast
        ? SystemColors.Highlight : light ? Color.FromArgb(0,105,241) : Color.FromArgb(71,157,255);
    internal static Color AccentInk(bool light) => SystemInformation.HighContrast
        ? SystemColors.HighlightText : light ? Color.FromArgb(0,57,133) : Color.FromArgb(172,213,255);

    internal static bool CheckMaterial()
    {
        if(SystemInformation.HighContrast) return true;
        using var source=new Bitmap(180,100);
        using(var g=Graphics.FromImage(source)) {
            g.FillRectangle(Brushes.Red,0,0,90,100);
            g.FillRectangle(Brushes.Blue,90,0,90,100);
        }
        var box=new Rectangle(0,0,180,100);
        using var preview=new GlassBackdrop(source,box);
        using var rendered=new Bitmap(180,100);
        using(var g=Graphics.FromImage(rendered)){
            g.Clear(Color.Black);
            using var mask=SafariSearchPopup.Round(new Rectangle(6,6,168,88),14);
            g.SetClip(mask);
            preview.Paint(g,Point.Empty);
            g.ResetClip();
            Paint(g,mask,new RectangleF(6,6,168,88),dark:true,colorful:true);
        }
        var l=rendered.GetPixel(38,51);var r=rendered.GetPixel(142,51);
        return rendered.GetPixel(0,0).ToArgb()==Color.Black.ToArgb() &&
            l.R>r.R+15 && r.B>l.B+15 && Accent(true).B>Accent(true).G && Accent(false).B>Accent(false).G &&
            Selection(true).A>Hover(true).A && Selection(false).A>Hover(false).A &&
            Math.Max(l.R,Math.Max(r.G,r.B))<157;
    }
    internal static LinearGradientBrush Tint(RectangleF bounds,ChromePalette colors,bool floating=false)
    {
        Color top=ChromePalette.Mix(colors.Face,Color.White,colors.Light?.30f:.115f);
        Color mid=colors.Face;
        Color bottom=ChromePalette.Mix(colors.Face,colors.Frame,.29f);
        if(floating) {
            top=Color.FromArgb(colors.Light?138:172,top);
            mid=Color.FromArgb(colors.Light?161:201,mid);
            bottom=Color.FromArgb(colors.Light?185:222,bottom);
        }
        var blend=new LinearGradientBrush(bounds,top,bottom,LinearGradientMode.Vertical);
        blend.InterpolationColors=new ColorBlend { Colors=[top,mid,bottom],Positions=[0,.36f,1] };
        return blend;
    }

    internal static ChromePalette NeutralStartPalette(ChromePalette colors)
    {
        if(SystemInformation.HighContrast)return colors;
        static Color Neutral(Color c)
        {
            int gray=(c.R*213+c.G*715+c.B*72+500)/1000;
            return Color.FromArgb(gray,gray,gray);
        }
        return colors with {Frame=Neutral(colors.Frame),Face=Neutral(colors.Face),Ink=Neutral(colors.Ink),Muted=Neutral(colors.Muted)};
    }

    // Controls borrow a little of the light wallpaper, with no fixed blue dye.
    // The dark reference uses graphite chrome with a tonal selected tab.
    internal static LinearGradientBrush StartGlassFace(RectangleF bounds,ChromePalette colors,bool selected=false,bool hovered=false,bool mirrorLower=false)
    {
        if(colors.Light) {
            var start=Color.FromArgb(selected?183:hovered?192:163,253,252,251);
            var end=Color.FromArgb(selected?142:hovered?168:133,245,244,243);
            return GlassVertical(bounds,start,end,mirrorLower,mirrorUpper:mirrorLower);
        }
        int top=selected?90:hovered?57:52, bottom=selected?66:hovered?42:35;
        return GlassVertical(bounds,Color.FromArgb(selected?141:143,top,top,top),
            Color.FromArgb(selected?150:154,bottom,bottom,bottom),mirrorLower);
    }

    private static LinearGradientBrush GlassVertical(RectangleF bounds,Color top,Color bottom,bool mirrorLower,bool mirrorUpper=false)
    {
        Color pole=mirrorUpper?top:bottom;
        var brush=new LinearGradientBrush(bounds,mirrorLower?pole:top,mirrorLower?pole:bottom,LinearGradientMode.Vertical);
        if(mirrorLower){
            static int Avg(int a,int b)=>(a+b+1)/2;
            var middle=Color.FromArgb(Avg(top.A,bottom.A),Avg(top.R,bottom.R),Avg(top.G,bottom.G),Avg(top.B,bottom.B));
            brush.InterpolationColors=new ColorBlend {Colors=[pole,middle,pole],Positions=[0f,.5f,1f]};
        }
        return brush;
    }

    internal static void StartGlassHighlight(Graphics g,GraphicsPath path,RectangleF bounds,ChromePalette colors)
    {
        if(colors.Light || SystemInformation.HighContrast || bounds.Width<4 || bounds.Height<4)return;
        var state=g.Save();
        g.SetClip(path,CombineMode.Intersect);
        var shine=new RectangleF(bounds.Left,bounds.Top,bounds.Width,Math.Max(2,bounds.Height*.18f));
        using var light=new LinearGradientBrush(shine,Color.FromArgb(34,255,255,255),Color.FromArgb(0,255,255,255),LinearGradientMode.Vertical);
        g.FillRectangle(light,shine);
        g.Restore(state);
    }

    internal static bool CheckDarkGlassPixel(Color face,Color backdrop,Color ink)
    {
        static double Sample(byte channel)
        {
            double n=channel/255d;
            return n<=.04045?n/12.92:Math.Pow((n+.055)/1.055,2.4);
        }
        static double Luminance(Color c)=>.2126*Sample(c.R)+.7152*Sample(c.G)+.0722*Sample(c.B);
        int separation=Math.Abs(face.R-backdrop.R)+Math.Abs(face.G-backdrop.G)+Math.Abs(face.B-backdrop.B);
        double text=Luminance(ink)+.05, fill=Luminance(face)+.05; return separation>=18 && Math.Max(text,fill)/Math.Min(text,fill)>=4.5;
    }

    internal static int OutlineStrength {get;set;}=50;
    internal static int ChromaticStrength {get;set;}=AppearanceLook.DefaultChromatic;
    internal static int OutlineAlpha(int original) => Math.Clamp((int)Math.Round(original*.91f*OutlineStrength/50),0,255);
    internal static void Rim(Graphics g,GraphicsPath shape,RectangleF bounds,ChromePalette palette,bool focused=false,float phase=1,float focusWidth=2f,bool neutral=false,bool mirrorLower=false)
    {
        if(bounds.Width<3 || bounds.Height<3)return;
        bool hc=SystemInformation.HighContrast;
        using var falloff=GlassVertical(bounds,
            palette.Light ? Color.FromArgb(OutlineAlpha(neutral?123:208),255,255,255) : neutral?Color.FromArgb(OutlineAlpha(43),255,255,255):Color.FromArgb(OutlineAlpha(118),203,217,230),
            palette.Light ? Color.FromArgb(OutlineAlpha(48),neutral?80:68,neutral?80:83,neutral?80:102) : neutral?Color.FromArgb(OutlineAlpha(32),255,255,255):Color.FromArgb(OutlineAlpha(101),48,56,70),mirrorLower,mirrorUpper:mirrorLower&&palette.Light);
        using var pen=hc||focused
            ? new Pen(hc?SystemColors.WindowText:Accent(palette.Light),focused?focusWidth:1f)
            : new Pen(falloff,1.05f);
        g.DrawPath(pen,shape);
        if(!hc && !focused && !neutral) DrawPrismaticEdge(g,shape,bounds,palette.Light);
        if (!hc && phase<1) {
            float pulse=MathF.Sin(MathF.PI*Math.Clamp(phase,0,1));
            var state=g.Save();g.SetClip(shape,CombineMode.Intersect);
            float band=Math.Max(5,bounds.Width*.32f);
            var shine=new RectangleF(bounds.Left+(bounds.Width+band)*phase-band,bounds.Top,band,bounds.Height);
            using var gleam=new LinearGradientBrush(shine,Color.Transparent,Color.Transparent,LinearGradientMode.Horizontal);
            gleam.InterpolationColors=new ColorBlend {
                Colors=[Color.FromArgb(0,251,254,255),Color.FromArgb(OutlineAlpha((int)(33*pulse)),248,252,255),Color.FromArgb(0,251,254,255)],
                Positions=[0,.47f,1]
            };
            g.FillRectangle(gleam,shine);
            g.Restore(state);
        }
    }

    private static void DrawPrismaticEdge(Graphics g,GraphicsPath shape,RectangleF bounds,bool light)
    {
        // Keep the color on the contour, away from icons, labels and focus rings.
        int alpha=(int)((light?72:95)*Math.Clamp(ChromaticStrength,0,100)/100f);
        if(alpha==0)return;
        var warm=Color.FromArgb(255,134,115);
        var cool=Color.FromArgb(108,172,255);
        using var prism=new LinearGradientBrush(bounds,warm,cool,28f);
        prism.InterpolationColors=new ColorBlend{
            Colors=[Color.FromArgb(alpha,warm),Color.FromArgb(0,warm),Color.FromArgb(0,cool),Color.FromArgb(alpha,cool)],
            Positions=[0,.33f,.67f,1]
        };
        using var line=new Pen(prism,1.4f);
        g.DrawPath(line,shape);
    }

    internal static void Paint(Graphics g,GraphicsPath shape,RectangleF bounds,bool dark,bool colorful=false,
        ChromePalette? palette=null,float phase=1,bool focused=false)
    {
        if(bounds.Width<3 || bounds.Height<3)return;
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        var colors=palette ?? (dark ? ChromePalette.Default : ChromePalette.Home);
        if(SystemInformation.HighContrast) g.FillPath(SystemBrushes.Window,shape);
        else {
            using var tint=Tint(bounds,colors,floating:true);
            g.FillPath(tint,shape);
            // One material fill, one contour. No inset panel or hard highlight band.
        }
        Rim(g,shape,bounds,colors,focused,phase);
        g.Restore(state);
    }
}
