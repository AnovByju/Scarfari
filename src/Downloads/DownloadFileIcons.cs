using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text.Json;

// Meridian's original packaged file artwork, drawn using its high-resolution
// PNG fallback rather than adding a WebView or SVG renderer. Never inspect or
// open the downloaded file; extension matching uses only the display name.
internal static class DownloadFileIcons
{
    private const string Prefix="Scarfari.FileIcons.";
    private const int CacheLimit=36;
    private static readonly Lazy<IReadOnlyDictionary<string,string>> Map=new(ReadMap);
    private static readonly Dictionary<(string Stem,int W,int H),Bitmap> Cache=new();
    private static readonly Queue<(string Stem,int W,int H)> Order=new();
    private static IReadOnlyDictionary<string,string> ReadMap()
    {
        var map=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        try {
            using var stream=typeof(DownloadFileIcons).Assembly.GetManifestResourceStream(Prefix+"IconMap");
            if(stream is null)return map;
            using var document=JsonDocument.Parse(stream);
            foreach(var entry in document.RootElement.GetProperty("icons").EnumerateObject()){
                string? path=entry.Value.GetString();
                if(path is null||!path.StartsWith("svg/",StringComparison.Ordinal)||!path.EndsWith(".svg",StringComparison.Ordinal))continue;
                string stem=path[4..^4];
                if(stem.Length>0&&stem.All(c=>char.IsAsciiLetterLower(c)||char.IsAsciiDigit(c)||c=='-'))map[entry.Name]=stem;
            }
        }catch(Exception e)when(e is IOException or JsonException or InvalidOperationException or KeyNotFoundException){}
        return map;
    }
    internal static string ResolveStem(string? name)
    {
        if(string.IsNullOrWhiteSpace(name))return "file";
        // Match compound extensions (e.g. .tar.gz) before the last suffix.
        int slash=Math.Max(name.LastIndexOf('/'),name.LastIndexOf('\\'));
        string leaf=name[(slash+1)..];
        int dot=leaf.IndexOf('.');
        while(dot>=0&&dot<leaf.Length-1){
            if(dot>0&&Map.Value.TryGetValue(leaf[(dot+1)..],out string? stem))return stem;
            dot=leaf.IndexOf('.',dot+1);
        }
        return "file";
    }
    private static Bitmap? Load(string stem,int w,int h)
    {
        var key=(stem,w,h);
        if(Cache.TryGetValue(key,out var hit))return hit;
        try{
            using var stream=typeof(DownloadFileIcons).Assembly.GetManifestResourceStream(Prefix+stem+".png");
            if(stream is null)return null;
            using var source=Image.FromStream(stream,useEmbeddedColorManagement:false,validateImageData:true);
            var bitmap=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
            try{
                using var g=Graphics.FromImage(bitmap);
                g.Clear(Color.Transparent);g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.HighQuality;
                float scale=Math.Min(w/(float)source.Width,h/(float)source.Height);
                var width=Math.Max(1,(int)Math.Round(source.Width*scale));
                var height=Math.Max(1,(int)Math.Round(source.Height*scale));
                using var attrs=new ImageAttributes();attrs.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(source,new Rectangle((w-width)/2,(h-height)/2,width,height),0,0,source.Width,source.Height,GraphicsUnit.Pixel,attrs);
            }catch{bitmap.Dispose();throw;}
            if(Cache.Count>=CacheLimit){var oldest=Order.Dequeue();Cache.Remove(oldest,out var old);old?.Dispose();}
            Cache[key]=bitmap;Order.Enqueue(key);
            return bitmap;
        }catch(Exception e)when(e is ArgumentException or IOException or System.Runtime.InteropServices.ExternalException or InvalidOperationException){return null;}
    }
    internal static bool Paint(Graphics g,string? name,Rectangle bounds)
    {
        if(bounds.Width<1||bounds.Height<1||bounds.Width>256||bounds.Height>256)return false;
        // GDI+ bitmap objects and the bounded cache are used exclusively on the UI thread.
        var bitmap=Load(ResolveStem(name),bounds.Width,bounds.Height)??Load("file",bounds.Width,bounds.Height);
        if(bitmap is null)return false;
        g.DrawImageUnscaled(bitmap,bounds.Left,bounds.Top);
        return true;
    }
    internal static bool CheckForFixture()
    {
        if(Map.Value.Count<90||ResolveStem("PHOTO.JPEG")!="jpg"||ResolveStem("archive.TAR.GZ")!="gz"||
           ResolveStem("project.docm")!="docx"||ResolveStem("no-extension")!="file"||
           ResolveStem("unrecognized.unknown")!="file"||ResolveStem(".pdf")!="file")return false;
        var stems=Map.Value.Values.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if(stems.Length!=93)return false;
        foreach(var stem in stems){
            var original=Load(stem,31,35);
            if(original is null||original.Width!=31||original.Height!=35||Cache.Count>CacheLimit)return false;
        }
        foreach(int dpi in new[]{96,144,192}){
            int width=31*dpi/96,height=35*dpi/96;
            using var pdf=new Bitmap(width,height);using var zip=new Bitmap(width,height);using var fallback=new Bitmap(width,height);
            void Render(Bitmap bitmap,string file){using var g=Graphics.FromImage(bitmap);g.Clear(Color.Transparent);if(!Paint(g,file,new Rectangle(0,0,width,height)))throw new InvalidOperationException("missing file artwork");}
            Render(pdf,"document.pdf");Render(zip,"archive.zip");Render(fallback,"file.unknown");
            int difference=0,shown=0,unknown=0;
            for(int y=0;y<height;y++)for(int x=0;x<width;x++){
                if(pdf.GetPixel(x,y)!=zip.GetPixel(x,y))difference++;
                if(pdf.GetPixel(x,y).A>0)shown++;
                if(fallback.GetPixel(x,y).A>0)unknown++;
            }
            if(difference<width*height/5||shown<width*height/3||unknown<width*height/3||Cache.Count>CacheLimit)return false;
        }
        return true;
    }
}