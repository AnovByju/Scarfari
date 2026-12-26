using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal static partial class StartWallpaper
{
    private static Bitmap? _custom;
    private static bool _restored;
    private static HomeAppearance? _savedChoice;
    internal static bool HasCustom => _custom is not null;
    internal static bool CustomUsesLightInk { get; private set; }
    internal static int Revision { get; private set; }
    private static string ImageLocation => Path.Combine(BrowserPreferences.DataFolder,"Appearance","StartWallpaper.png");
    private static string ChoiceLocation => Path.ChangeExtension(ImageLocation,".selected");

    internal static HomeAppearance? RestoreWallpaperChoice()
    {
        if (!_restored) {
            _restored=true;
            try {
                if (File.Exists(ChoiceLocation)) {
                    var selected=ReadWallpaperMarker(ChoiceLocation);
                    if(selected!=HomeAppearance.Custom)return _savedChoice=selected;
                    var bitmap=ReadNormalized(ImageLocation);
                    ReplaceCustom(bitmap);
                    _savedChoice=HomeAppearance.Custom;
                }
            } catch (Exception ex) when (Expected(ex)) { }
        }
        return _savedChoice;
    }

    internal static bool ImportCustom(string source,string? fixturePath=null)
    {
        Bitmap? image=null;
        try {
            image=ReadNormalized(source);
            var destination=fixturePath ?? ImageLocation;
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            var temporary=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                image.Save(temporary,ImageFormat.Png);
                File.Move(temporary,destination,overwrite:true);
            } finally { try{File.Delete(temporary);}catch(Exception ex) when(Expected(ex)){} }
            ReplaceCustom(image);
            image=null;
            if(fixturePath is null)SaveWallpaperChoice(HomeAppearance.Custom);
            return true;
        } catch(Exception ex) when(Expected(ex)){return false;}
        finally{image?.Dispose();}
    }

    internal static void SaveWallpaperChoice(HomeAppearance mode)
    {
        _restored=true;
        HomeAppearance? next=mode!=HomeAppearance.Custom || HasCustom ? mode : null;
        if(next==_savedChoice)return;
        try {
            if(next is { } stored) WriteWallpaperMarker(ChoiceLocation,stored);
            else File.Delete(ChoiceLocation);
            _savedChoice=next;
        } catch(Exception ex) when(Expected(ex)){}
    }

    private static HomeAppearance? ReadWallpaperMarker(string location)
    {
        var value=File.ReadAllText(location).Trim();
        if (value=="1")return HomeAppearance.Custom;
        if (Enum.TryParse<HomeAppearance>(value,out var preset) && preset!=HomeAppearance.Custom &&
            string.Equals(preset.ToString(),value,StringComparison.Ordinal))return preset;
        return null;
    }

    private static void WriteWallpaperMarker(string location,HomeAppearance mode)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(location)!);
        File.WriteAllText(location,mode==HomeAppearance.Custom?"1":mode.ToString());
    }

    internal static bool CheckBuiltInChoiceOnDisk(HomeAppearance mode)
    {
        var path=Path.Combine(Path.GetTempPath(),"Scarfari-Wallpaper-QA-"+Guid.NewGuid().ToString("N")+".selected");
        try {
            WriteWallpaperMarker(path,mode);
            return ReadWallpaperMarker(path)==mode;
        } finally { File.Delete(path); }
    }

    private static void ReplaceCustom(Bitmap next)
    {
        var previous=_custom;
        _custom=next;
        previous?.Dispose();
        double luminance=0;
        for(int x=1;x<=5;x++)for(int y=1;y<=5;y++){
            var color=next.GetPixel(next.Width*x/6,next.Height*y/6);
            luminance+=.2126*color.R+.7152*color.G+.0722*color.B;
        }
        CustomUsesLightInk=luminance/25<136;
        Revision++;
        _windowPainted=_softPainted=_popupSoftPainted=Size.Empty;
        _softRaster?.Dispose();
        _softRaster=null;
        _popupSoftRaster?.Dispose();
        _popupSoftRaster=null;
    }

    private static Bitmap ReadNormalized(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\",StringComparison.Ordinal) ||
            new DriveInfo(Path.GetPathRoot(path)!).DriveType==DriveType.Network)
            throw new ArgumentException("Choose a local image.");
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(stream.Length is <1 or >25_000_000)throw new ArgumentException("Image size limit.");
        using var source=Image.FromStream(stream,false,false);
        if(source.RawFormat.Guid!=ImageFormat.Png.Guid && source.RawFormat.Guid!=ImageFormat.Jpeg.Guid &&
            source.RawFormat.Guid!=ImageFormat.Bmp.Guid)throw new ArgumentException("Unsupported image.");
        if(source.Width<2 || source.Height<2 || (long)source.Width*source.Height>32_000_000)
            throw new ArgumentException("Image dimensions limit.");
        if(source.PropertyIdList.Contains(0x0112)) {
            var orientation=source.GetPropertyItem(0x0112)?.Value?.FirstOrDefault();
            var rotation=orientation switch {
                2=>RotateFlipType.RotateNoneFlipX,3=>RotateFlipType.Rotate180FlipNone,4=>RotateFlipType.Rotate180FlipX,
                5=>RotateFlipType.Rotate90FlipX,6=>RotateFlipType.Rotate90FlipNone,
                7=>RotateFlipType.Rotate270FlipX,8=>RotateFlipType.Rotate270FlipNone,_=>RotateFlipType.RotateNoneFlipNone
            };
            if(rotation!=RotateFlipType.RotateNoneFlipNone)source.RotateFlip(rotation);
        }
        double scale=Math.Min(1,2880d/Math.Max(source.Width,source.Height));
        var bitmap=new Bitmap(Math.Max(2,(int)Math.Round(source.Width*scale)),
            Math.Max(2,(int)Math.Round(source.Height*scale)),PixelFormat.Format24bppRgb);
        try {
            using var canvas=Graphics.FromImage(bitmap);
            canvas.InterpolationMode=InterpolationMode.HighQualityBicubic;
            canvas.Clear(Color.FromArgb(41,42,45));
            canvas.DrawImage(source,0,0,bitmap.Width,bitmap.Height);
            return bitmap;
        } catch {bitmap.Dispose();throw;}
    }

    private static (Size Frame,int Revision,Color Color) _chromeSample;
    internal static Color ChromeSample(Size frame)
    {
        if(_custom is not { } art || frame.Width<2 || frame.Height<2)
            return Color.FromArgb(203,221,214);
        if(_chromeSample.Frame==frame && _chromeSample.Revision==Revision) return _chromeSample.Color;
        var crop=Cover(art.Size,frame);
        int r=0,g=0,b=0;
        for(int y=1;y<=3;y++) for(int x=0;x<9;x++){
            int px=Math.Clamp(crop.Left+(2*x+1)*crop.Width/18,0,art.Width-1);
            int py=Math.Clamp(crop.Top+y*crop.Height/30,0,art.Height-1);
            var c=art.GetPixel(px,py);
            r+=c.R;g+=c.G;b+=c.B;
        }
        var color=Color.FromArgb(r/27,g/27,b/27);
        _chromeSample=(frame,Revision,color);
        return color;
    }
    internal static bool WantsDarkChrome(Size frame)
    {
        var pixel=ChromeSample(frame);
        return .2126*pixel.R+.7152*pixel.G+.0722*pixel.B<147;
    }

    private static Rectangle Cover(Size source,Size target)
    {
        double factor=Math.Max(target.Width/(double)source.Width,target.Height/(double)source.Height);
        int w=Math.Clamp((int)Math.Round(target.Width/factor),1,source.Width);
        int h=Math.Clamp((int)Math.Round(target.Height/factor),1,source.Height);
        return new Rectangle((source.Width-w)/2,(source.Height-h)/2,w,h);
    }

    private static bool Expected(Exception ex)=>ex is ArgumentException or IOException or UnauthorizedAccessException or
        NotSupportedException or ExternalException or OutOfMemoryException or System.Security.SecurityException;
}
