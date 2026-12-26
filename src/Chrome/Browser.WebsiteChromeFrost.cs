using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Microsoft.Win32;

// One small, app-owned texture is shared by the two native chrome rows.
// It is prepared from an already-cached viewport; painting never calls WebKit.
internal sealed class WebsiteChromeFrost : IDisposable
{
    private readonly Bitmap _texture;
    private readonly Color? _flatTopEdge;
    internal WebsiteChromeFrost(Bitmap source,Color? flatTopEdge=null)
    {
        _flatTopEdge=flatTopEdge;
        _texture=new Bitmap(Math.Clamp(source.Width/8,30,84),24,PixelFormat.Format32bppArgb);
        using (var g=Graphics.FromImage(_texture)) {
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            // Extend only the page's upper picture into the title area, not a
            // thumbnail of the whole page and not any screen or other-window pixels.
            using var attrs=new ImageAttributes();
            attrs.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(source,new Rectangle(Point.Empty,_texture.Size),0,0,source.Width,
                Math.Clamp((source.Height+11)/12,1,source.Height),GraphicsUnit.Pixel,attrs);
        }
        BlurTexture();
    }

    private void BlurTexture()
    {
        int w=_texture.Width,h=_texture.Height;
        var one=new int[w*h]; var next=new int[w*h];
        var map=_texture.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
        try {
            for(int y=0;y<h;y++) Marshal.Copy(IntPtr.Add(map.Scan0,y*map.Stride),one,y*w,w);
            // Four clamped passes approximate soft lens blur without exposing a
            // dark/transparent seam at either side of the shared background.
            for(int pass=0;pass<4;pass++) {
                int radius=(pass%2)==0?3:2;
                bool horizontal=(pass%2)==0;
                for(int y=0;y<h;y++) for(int x=0;x<w;x++) {
                    int red=0,green=0,blue=0;
                    for(int j=-radius;j<=radius;j++) {
                        int ax=horizontal?Math.Clamp(x+j,0,w-1):x, ay=horizontal?y:Math.Clamp(y+j,0,h-1);
                        int p=one[ay*w+ax];red+=(p>>16)&255;green+=(p>>8)&255;blue+=p&255;
                    }
                    int n=2*radius+1;
                    next[y*w+x]=unchecked((int)0xff000000)|(red/n)<<16|(green/n)<<8|blue/n;
                }
                (one,next)=(next,one);
            }
            for(int y=0;y<h;y++) Marshal.Copy(one,y*w,IntPtr.Add(map.Scan0,y*map.Stride),w);
        } finally { _texture.UnlockBits(map); }
    }

    internal void Paint(Graphics g,Rectangle row,Point inWindow,Size band,ChromePalette colors)
    {
        if (row.Width<1 || row.Height<1 || band.Width<1 || band.Height<1) return;
        using var fallback=new SolidBrush(colors.Frame);
        g.FillRectangle(fallback,row);
        // Preserve an actual uniform header exactly. Photo colors from lower in the
        // viewport must not dirty a white, gray, or black seam.
        if(_flatTopEdge.HasValue)return;
        var state=g.Save();
        try {
            g.SetClip(row,CombineMode.Intersect);
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            using var wrap=new ImageAttributes();
            wrap.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(_texture,new Rectangle(-inWindow.X,-inWindow.Y,band.Width,band.Height),
                0,0,_texture.Width,_texture.Height,GraphicsUnit.Pixel,wrap);
            // A strong tinted veil keeps labels and toolbar glyphs legible even
            // when a light site contains black photography, or vice versa.
            var matte=ChromePalette.Mix(colors.Frame,colors.Light?Color.White:Color.Black,colors.Light?.25f:.28f);
            using var veil=new SolidBrush(Color.FromArgb(colors.Light?176:194,matte));
            g.FillRectangle(veil,row);
        } finally {g.Restore(state);}
    }

    // Keep the page edge color behind each control. Only the capsules get
    // the light-catching face, so matching a solid web header stays seamless.
    internal static void PaintCapsule(Graphics g,GraphicsPath shape,RectangleF bounds,ChromePalette colors,bool selected,bool mirrorLower=false)
    {
        var top=Color.FromArgb(colors.Light?(selected?172:118):(selected?45:28),Color.White);
        var middle=Color.FromArgb(colors.Light?(selected?112:74):(selected?32:12),Color.White);
        var bottom=Color.FromArgb(colors.Light?(selected?57:22):(selected?24:6),Color.White);
        // Address-field-only test: reflect the existing lower-half tint about
        // the pill's center. Keep the original lower material and outer rim.
        Color center=Color.FromArgb((int)Math.Round(middle.A+(bottom.A-middle.A)*(.5-.46)/(1-.46)),Color.White);
        using var face=new LinearGradientBrush(bounds,mirrorLower?bottom:top,bottom,LinearGradientMode.Vertical);
        face.InterpolationColors=mirrorLower && colors.Light
            ? new ColorBlend {Colors=[Color.FromArgb(selected?104:68,Color.White),Color.FromArgb(selected?26:13,Color.FromArgb(66,66,69)),Color.FromArgb(selected?104:68,Color.White)],Positions=[0f,.5f,1f]}
            : mirrorLower ? new ColorBlend {Colors=[bottom,center,bottom],Positions=[0f,.5f,1f]}
            : new ColorBlend {Colors=[top,middle,bottom],Positions=[0f,.46f,1f]};
        using var edge=new Pen(Color.FromArgb(colors.Light?24:(selected?27:23),colors.Light?Color.Black:Color.White));
        g.FillPath(face,shape);
        g.DrawPath(edge,shape);
    }

    internal static bool CheckCapsuleForFixture()
    {
        if(SystemInformation.HighContrast)return true;
        foreach(var frame in new[]{Color.FromArgb(18,18,18),Color.FromArgb(239,239,239)}){
            var palette=ChromePalette.Matching(frame);
            using var image=new Bitmap(120,50);
            using var g=Graphics.FromImage(image);
            g.Clear(frame);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var bounds=new RectangleF(4,7,110,34);
            using var path=new GraphicsPath();
            path.AddArc(4,7,34,34,90,180);
            path.AddArc(80,7,34,34,270,180);
            path.CloseFigure();
            PaintCapsule(g,path,bounds,palette,selected:true);
            var upper=image.GetPixel(60,13);
            var lower=image.GetPixel(60,34);
            if(upper.R-lower.R<(palette.Light?3:9) || upper.R!=upper.G || upper.G!=upper.B ||
                image.GetPixel(0,25).ToArgb()!=frame.ToArgb())return false;
        }
        return true;
    }

    internal static bool CheckHeaderOnly()
    {
        using var page=new Bitmap(280,240);
        using var after=new Bitmap(280,240);
        using var a=Graphics.FromImage(page);
        using var b=Graphics.FromImage(after);
        a.Clear(Color.Fuchsia);
        b.Clear(Color.Lime);
        foreach(var g in new[]{a,b}){
            g.FillRectangle(Brushes.Navy,0,0,140,28);
            g.FillRectangle(Brushes.Teal,140,0,140,28);
        }
        using var first=new WebsiteChromeFrost(page);
        using var second=new WebsiteChromeFrost(after);
        for(int y=0;y<first._texture.Height;y++)
            for(int x=0;x<first._texture.Width;x++)
                if(first._texture.GetPixel(x,y)!=second._texture.GetPixel(x,y))return false;
        return first._texture.GetPixel(2,8)!=first._texture.GetPixel(first._texture.Width-3,8);
    }

    public void Dispose()=>_texture.Dispose();
}

internal sealed partial class Browser
{
    private WebsiteChromeFrost? _websiteChromeFrost;
    private Bitmap? _websiteChromeFrostSource;
    private long _websiteTransparencyNext;
    private bool _websiteTransparency=true;

    private bool WebsiteTransparencyAvailable()
    {
        if (SystemInformation.HighContrast) return false;
        long now=Environment.TickCount64;
        if (now>=_websiteTransparencyNext) {
            _websiteTransparencyNext=now+3000;
            try {
                _websiteTransparency=Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "EnableTransparency",1) is not 0;
            } catch(Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) {
                _websiteTransparency=true;
            }
        }
        return _websiteTransparency;
    }

    private Color? CachedWebsiteTopEdge(Tab tab) =>
        GetPreviewIdentity(tab) is {} current && HasCurrentPreview(current) ? _tabPreviews[tab].TopEdge : null;

    internal Color? RenderedWebsiteTopEdgeForFixture(Tab tab) => CachedWebsiteTopEdge(tab);

    private void SynchronizeWebsiteChromeFrost(bool website, PreviewIdentity? current=null)
    {
        if (!website || !_preferences.TintChrome || (_fullscreen && !_fullscreenChromeVisible) || _showOverview || _overviewClosing ||
            ReaderViewIsOpen || _closing || WindowState==FormWindowState.Minimized ||
            !WebsiteTransparencyAvailable() || DisplayedTab is not { Host.Visible:true } active ||
            (current ?? GetPreviewIdentity(active)) is not { } identity || identity.Tab!=active || !HasCurrentPreview(identity)) {
            if (_websiteChromeFrost is not null) ClearWebsiteChromeFrost();
            return;
        }
        var source=_tabPreviews[active].Image;
        if (!ReferenceEquals(source,_websiteChromeFrostSource)) {
            var prior=_websiteChromeFrost;
            _websiteChromeFrost=new WebsiteChromeFrost(source,_tabPreviews[active].TopEdge);
            _websiteChromeFrostSource=source;
            prior?.Dispose();
        }
        var band=new Size(ClientSize.Width,_toolbar.Height+(_tabs.Visible?_tabs.Height:0));
        _toolbar.SetWebsiteFrost(_websiteChromeFrost,band);
        _tabs.SetWebsiteFrost(_websiteChromeFrost,band);
    }

    private void ClearWebsiteChromeFrost()
    {
        _toolbar.SetWebsiteFrost(null,Size.Empty);
        _tabs.SetWebsiteFrost(null,Size.Empty);
        _websiteChromeFrost?.Dispose();
        _websiteChromeFrost=null;
        _websiteChromeFrostSource=null;
    }

    private void ForgetWebsiteChromeSnapshot(Tab tab)
    {
        if (DisplayedTab==tab && _websiteChromeFrost is not null) ClearWebsiteChromeFrost();
        if (_tabPreviews.Remove(tab,out var old)) old.Image.Dispose();
        ForgetSharpOverview(tab);
        if (_previewCandidate?.Tab==tab) _previewCandidate=null;
    }
}
