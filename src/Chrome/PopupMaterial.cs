using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

// Shared popup materials: stable contrast, a single quiet rim and optional owned backdrops.
internal static class PopupMaterial
{
    internal const int Radius=16;
    internal const byte WebsiteAlpha=229;
    internal static byte WebsiteOpacity(bool website,bool light) =>
        website && !light && AllowsTransparency ? WebsiteAlpha : (byte)255;
    // Reduce transmission (255-alpha), not opacity itself, by 30%.
    internal static byte ContextMenuAlpha(int alpha)=>(byte)(255-Math.Round((255-Math.Clamp(alpha,0,255))*.70));
    internal static byte ContextMenuOpacity(bool website,bool light)=>ContextMenuAlpha(WebsiteOpacity(website,light));
    private const int TintIncrease=20;
    internal static int FrostVeilAlpha(bool backdrop,bool light,bool scene,bool website,bool strongerMenu,bool extraTint=true)
    {
        int alpha=backdrop?(light?(scene?135:143):(website?112:174)):255;
        if(extraTint && backdrop)alpha=Math.Min(255,alpha+TintIncrease);
        return strongerMenu?ContextMenuAlpha(alpha):alpha;
    }
    internal static int TintGradientAlpha(int alpha,bool extraTint)=>extraTint?Math.Min(255,alpha+TintIncrease):alpha;

    // Actual Windows composition, not a color applied to an opaque window.
    // The optional blurred site paint remains underneath the labels.
    internal static bool SetNativeOpacity(nint handle,byte alpha)
    {
        const int extendedStyle=-20, layered=0x80000;
        if(handle==0)return false;
        int style=GetWindowLongW(handle,extendedStyle);
        if(alpha==255 && (style&layered)==0)return true;
        if((style&layered)==0) SetWindowLongW(handle,extendedStyle,style|layered);
        return SetLayeredWindowAttributes(handle,0,alpha,2);
    }

    internal static bool HasNativeOpacity(nint handle,byte alpha) =>
        handle!=0 && GetLayeredWindowAttributes(handle,out _,out byte actual,out uint flags) &&
        (flags&2)!=0 && actual==alpha;

    [DllImport("user32.dll",ExactSpelling=true)] private static extern int GetWindowLongW(nint window,int index);
    [DllImport("user32.dll",ExactSpelling=true)] private static extern int SetWindowLongW(nint window,int index,int style);
    [DllImport("user32.dll",ExactSpelling=true)] private static extern bool SetLayeredWindowAttributes(nint window,uint key,byte alpha,uint flags);
    [DllImport("user32.dll",ExactSpelling=true)] private static extern bool GetLayeredWindowAttributes(nint window,out uint key,out byte alpha,out uint flags);

    internal static ChromePalette TahoePalette(ChromePalette source)
    {
        if(SystemInformation.HighContrast)
            return new(SystemColors.Window,SystemColors.Window,SystemColors.WindowText,SystemColors.GrayText,false);
        return source.Light
            ? new(Color.FromArgb(225,227,230),ChromePalette.Mix(Color.FromArgb(246,247,249),source.Face,.12f),
                Color.FromArgb(27,28,31),Color.FromArgb(85,89,95),true)
            : new(Color.FromArgb(30,31,35),ChromePalette.Mix(Color.FromArgb(43,44,48),source.Face,.15f),
                Color.FromArgb(246,246,248),Color.FromArgb(182,184,190),false);
    }

    private static long _transparencyCheckedAt = long.MinValue;
    private static bool _desktopTransparency = true;

    // Windows' Transparency effects preference is the reduced-transparency override.
    // Cache the setting so animation and mousemove never hit the registry every paint.
    internal static bool AllowsTransparency
    {
        get {
            if (SystemInformation.HighContrast) return false;
            long now=Environment.TickCount64;
            if (_transparencyCheckedAt==long.MinValue || now-_transparencyCheckedAt>=2000) {
                _transparencyCheckedAt=now;
                try {
                    _desktopTransparency=Microsoft.Win32.Registry.GetValue(
                        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                        "EnableTransparency",1) is not 0;
                } catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) {
                    _desktopTransparency=false;
                }
            }
            return _desktopTransparency;
        }
    }

    internal static ChromePalette GlassPalette(ChromePalette source)
    {
        var neutral=TahoePalette(source);
        if (SystemInformation.HighContrast) return neutral;
        if(!source.Light) return new(Color.FromArgb(27,27,27),Color.FromArgb(33,33,33),
            Color.FromArgb(247,247,248),Color.FromArgb(232,232,234),false);
        // Use the toolbar's previously resolved palette, not a synchronous capture of WebKit.
        // Theme-neutral luminance plus sampled hue keeps muted labels readable on white/black sites.
        return neutral with {
            Frame=ChromePalette.Mix(neutral.Frame,source.Frame,source.Light?.52f:.55f),
            Face=ChromePalette.Mix(neutral.Face,source.Face,source.Light?.52f:.52f),
            Muted=source.Light?Color.FromArgb(43,46,54):Color.FromArgb(235,238,245)
        };
    }

    internal static void PaintGlass(Graphics g,GraphicsPath shape,Rectangle bounds,ChromePalette colors,Action<Graphics>? drawUnderlay,bool seamlessFrost=false,bool sceneFrost=false,bool websiteFrost=false,bool strongerMenuVeil=false,bool extraTint=true)
    {
        if(bounds.Width<3 || bounds.Height<3)return;
        var state=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        if (SystemInformation.HighContrast) {
            g.FillPath(SystemBrushes.Window,shape);
            g.DrawPath(SystemPens.WindowText,shape);
        } else {
            bool backdrop=AllowsTransparency && drawUnderlay is not null;
            if (seamlessFrost) {
                // The menu and editor bounds are already rounded by their HWND region.
                // Paint one flat, unoutlined veil. Do not rasterize another contour inside it.
                g.SmoothingMode=SmoothingMode.None;
                g.SetClip(bounds,CombineMode.Intersect);
                if(backdrop)drawUnderlay!(g);
                int alpha=FrostVeilAlpha(backdrop,colors.Light,sceneFrost,websiteFrost,strongerMenuVeil,extraTint);
                Color milk=ChromePalette.Mix(colors.Face,colors.Frame,.13f);
                if(!backdrop && AllowsTransparency && colors.Light)
                    milk=ChromePalette.Mix(milk,Color.FromArgb(175,193,214),.30f);
                using var frost=new SolidBrush(Color.FromArgb(alpha,milk));
                g.FillRectangle(frost,bounds);
                g.Restore(state);
                return;
            }
            if (backdrop) {
                var clip=g.Save();
                g.SetClip(shape,CombineMode.Intersect);
                drawUnderlay!(g);
                g.Restore(clip);
            }
            using var veil=new LinearGradientBrush(bounds,
                Color.FromArgb(backdrop?TintGradientAlpha(colors.Light?149:169,extraTint):255,
                    ChromePalette.Mix(colors.Face,Color.White,colors.Light?.13f:.025f)),
                Color.FromArgb(backdrop?TintGradientAlpha(colors.Light?166:184,extraTint):255,
                    ChromePalette.Mix(colors.Face,colors.Frame,.33f)),LinearGradientMode.Vertical);
            g.FillPath(veil,shape);
            // Other glass components retain their own subtle rim and sheen.
            var sheenClip=g.Save();
            g.SetClip(shape,CombineMode.Intersect);
            int band=Math.Min(16,Math.Max(3,bounds.Height/6));
            var cap=new Rectangle(bounds.X,bounds.Y,bounds.Width,band);
            using(var sheen=new LinearGradientBrush(cap,
                Color.FromArgb(colors.Light?42:25,Color.White),Color.FromArgb(0,Color.White),LinearGradientMode.Vertical))
                g.FillRectangle(sheen,cap);
            g.Restore(sheenClip);
            using var rim=new Pen(colors.Light?Color.FromArgb(36,25,32,44):Color.FromArgb(68,230,242,255));
            // Distinct from the inside sheen; not used by seamless panels.
            g.DrawPath(rim,shape);
        }
        g.Restore(state);
    }
    // Keep the backdrop layer even; light interacts only with its perimeter.
    internal static void PaintWebMenuFrost(Graphics g,GraphicsPath shape,Rectangle bounds,ChromePalette colors,
        Action<Graphics>? drawUnderlay,bool startScene=false,bool websiteFrost=false,bool strongerMenuVeil=false,bool extraTint=true)
    {
        g.Clear(SystemInformation.HighContrast?SystemColors.Window:colors.Frame);
        PaintGlass(g,shape,bounds,colors,drawUnderlay,seamlessFrost:true,sceneFrost:startScene,websiteFrost:websiteFrost,strongerMenuVeil:strongerMenuVeil,extraTint:extraTint);
        PaintPopupRim(g,shape,bounds,colors);
    }

    internal static void PaintPopupRim(Graphics g,GraphicsPath outline,Rectangle bounds,ChromePalette colors)
    {
        if(!AllowsTransparency || bounds.Width<7 || bounds.Height<7)return;
        var box=outline.GetBounds();
        float stroke=Math.Clamp(g.DpiX/96f,1f,2f);
        float inset=stroke*.90f;
        if(box.Width<=inset*2 || box.Height<=inset*2)return;
        var saved=g.Save();
        g.SetClip(outline,CombineMode.Intersect);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using var edge=(GraphicsPath)outline.Clone();
        float sx=(box.Width-2*inset)/box.Width, sy=(box.Height-2*inset)/box.Height;
        using(var fit=new Matrix(sx,0,0,sy,box.Left*(1-sx)+inset,box.Top*(1-sy)+inset))
            edge.Transform(fit);
        // One rim: a stronger reflected highlight on the upper left and a
        // faint return on the other side. No extra fill or second outline.
        Color Alpha(int a,int r,int green,int b) => Color.FromArgb(LiquidMaterial.OutlineAlpha(a),r,green,b);
        using var light=new LinearGradientBrush(bounds,Color.Transparent,Color.Transparent,65f);
        light.InterpolationColors=new ColorBlend {
            Positions=[0,.28f,.61f,.84f,1],
            Colors=colors.Light
                ? [Alpha(188,255,255,255),Alpha(122,255,255,255),Alpha(56,96,101,111),Alpha(43,110,121,133),Alpha(150,246,249,253)]
                : [Alpha(151,252,251,250),Alpha(88,249,250,252),Alpha(32,240,244,249),Alpha(23,246,249,253),Alpha(72,240,247,252)]
        };
        using var rim=new Pen(light,stroke);
        g.DrawPath(rim,edge);
        g.Restore(saved);
    }

    internal static void PaintTahoe(Graphics g,GraphicsPath shape,Rectangle bounds,ChromePalette colors,Action<Graphics>? drawUnderlay=null) =>
        PaintGlass(g,shape,bounds,colors,drawUnderlay);

    internal static bool CheckTintForFixture()
    {
        if(WebsiteAlpha!=229 || ContextMenuAlpha(WebsiteAlpha)!=237 ||
           FrostVeilAlpha(true,true,true,false,false,false)!=135 ||
           FrostVeilAlpha(true,true,false,false,false,false)!=143 ||
           FrostVeilAlpha(true,false,false,true,false,false)!=112 ||
           FrostVeilAlpha(true,false,false,false,false,false)!=174 ||
           FrostVeilAlpha(true,true,true,false,false)!=155 ||
           FrostVeilAlpha(true,false,false,true,false)!=132 ||
           FrostVeilAlpha(false,true,true,false,false)!=255)return false;
        if(!AllowsTransparency)return true;
        foreach(var palette in new[]{GlassPalette(ChromePalette.Default),GlassPalette(ChromePalette.Home)}){
            var rect=new Rectangle(0,0,60,44);
            Color render(Color background,bool tint){
                using var bitmap=new Bitmap(rect.Width,rect.Height);using var g=Graphics.FromImage(bitmap);
                using var shape=SafariSearchPopup.Round(rect,10);using var brush=new SolidBrush(background);
                PaintWebMenuFrost(g,shape,rect,palette,canvas=>canvas.FillRectangle(brush,rect),startScene:true,extraTint:tint);
                return bitmap.GetPixel(30,22);
            }
            int difference(Color a,Color b)=>Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B);
            int original=difference(render(Color.Black,false),render(Color.White,false));
            int thicker=difference(render(Color.Black,true),render(Color.White,true));
            if(original<=thicker||thicker<25)return false;
        }
        return true;
    }

    internal static string? SeamlessFrostFailureForFixture()
    {
        if (SystemInformation.HighContrast) return null;
        foreach (var source in new[]{ChromePalette.Home,ChromePalette.Default}) {
            var palette=GlassPalette(source);
            using var warm=Render(Color.FromArgb(193,110,80),true);
            using var cool=Render(Color.FromArgb(63,124,210),true);
            using var originalWarm=Render(Color.FromArgb(193,110,80),false);
            using var originalCool=Render(Color.FromArgb(63,124,210),false);
            var atTop=warm.GetPixel(63,0);
            var justIn=warm.GetPixel(63,2);
            if (Distance(atTop,justIn)>8) return $"top row {palette.Light}: {atTop}, 2px in: {justIn}";
            int difference=Distance(warm.GetPixel(63,26),cool.GetPixel(63,26));
            if (AllowsTransparency && difference<=Distance(originalWarm.GetPixel(63,26),originalCool.GetPixel(63,26))) return $"backdrop strength {palette.Light}: {difference}";
            if (!AllowsTransparency && difference!=0) return $"unexpected backdrop with reduced transparency: {difference}";

            Bitmap Render(Color scene,bool seamless)
            {
                var result=new Bitmap(126,52);
                using var g=Graphics.FromImage(result);
                g.Clear(palette.Frame);
                var rect=new Rectangle(Point.Empty,result.Size);
                using var shape=SafariSearchPopup.Round(rect,10);
                using var brush=new SolidBrush(scene);
                PaintGlass(g,shape,rect,palette,canvas=>canvas.FillRectangle(brush,rect),seamlessFrost:seamless);
                return result;
            }
            static int Distance(Color a,Color b)=>Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B);
        }
        if(AllowsTransparency) {
            var rect=new Rectangle(0,0,240,120);
            var palette=GlassPalette(ChromePalette.Default);
            using var source=new Bitmap(rect.Width,rect.Height);
            using(var g=Graphics.FromImage(source)) {
                g.Clear(Color.FromArgb(30,38,48));
                g.FillRectangle(Brushes.White,120,0,120,120);
            }
            using var website=GlassBackdrop.FromOwnedWebsite(source,rect,()=>true);
            using var rendered=new Bitmap(rect.Width,rect.Height);
            using(var g=Graphics.FromImage(rendered))
            using(var shape=SafariSearchPopup.Round(rect,16))
                PaintWebMenuFrost(g,shape,rect,palette,canvas=>website.Paint(canvas,Point.Empty),websiteFrost:true);
            using var plain=new Bitmap(rect.Width,rect.Height);
            using(var g=Graphics.FromImage(plain))
            using(var shape=SafariSearchPopup.Round(rect,16)) {
                g.Clear(palette.Frame);
                PaintGlass(g,shape,rect,palette,canvas=>website.Paint(canvas,Point.Empty),seamlessFrost:true,websiteFrost:true);
            }
            if(LiquidMaterial.OutlineStrength>10) {
                var top=rendered.GetPixel(55,1);
                var baseTop=plain.GetPixel(55,1);
                if(top.R-baseTop.R<5 || rendered.GetPixel(120,60).ToArgb()!=plain.GetPixel(120,60).ToArgb() ||
                   rendered.GetPixel(1,1).ToArgb()!=plain.GetPixel(1,1).ToArgb())
                    return $"single glass rim containment and unchanged interior: {top}/{baseTop}";
            }
            var shadow=rendered.GetPixel(30,60);
            var highlight=rendered.GetPixel(210,60);
            if(highlight.R-shadow.R<55 || highlight.R>115 || highlight.G>115 || highlight.B>115)
                return $"visible, contrast-safe website glass: {shadow} / {highlight}";
        }
        return null;
    }

    internal static void Separator(Graphics g,ChromePalette colors,int left,int right,int y)
    {
        using var pen=new Pen(SystemInformation.HighContrast?SystemColors.GrayText:Color.FromArgb(colors.Light?30:47,colors.Ink));
        if(right>left)g.DrawLine(pen,left,y,right,y);
    }
}
