using System.Drawing.Imaging;

// Refraction uses the built-in Start Page wallpaper model; no window capture.
internal sealed class PageRefraction : IDisposable
{
    private const int Columns=112, Rows=9;
    private readonly Dictionary<Rectangle, Bitmap> _lenses = [];
    private Color[]? _source;
    private int _sourceLeft, _sourceWidth, _wallpaperRevision;
    private HomeAppearance _appearance;
    private int _textureStrength=-1,_textureChromatic=-1;
    internal static int EdgeStrength {get;set;}=50;
    internal bool HasSource => _source is not null;
    internal bool HasChromaticSource => HasSource;
    internal bool UsesStartPageBackdrop => HasSource;

    internal bool Refresh(int left, int width, bool suspended, bool isStartPage, HomeAppearance appearance)
    {
        // Do not ask WebKit's live GPU child to print itself: that forced an
        // independent paint through the same renderer during normal browsing.
        if (suspended || !isStartPage || appearance == HomeAppearance.Dark || SystemInformation.HighContrast || width < 32)
            return Clear();
        if (_source is not null && _sourceLeft == left && _sourceWidth == width && _appearance == appearance && _wallpaperRevision==StartWallpaper.Revision) return false;
        _source = new Color[Columns*Rows];
        _appearance = appearance;
        _wallpaperRevision=StartWallpaper.Revision;
        FillStartPageWallpaper(_source, appearance);
        _sourceLeft = left;
        _sourceWidth = width;
        DropTextures();
        return true;
    }

    private static void FillStartPageWallpaper(Color[] colors, HomeAppearance appearance)
    {
        for (int y=0; y<Rows; y++) for(int x=0; x<Columns; x++)
            colors[y*Columns+x]=StartWallpaper.At((float)x/(Columns-1),.12F*(float)y/(Rows-1),appearance);
    }

    internal Bitmap? Texture(Rectangle bounds)
    {
        int strength=Math.Clamp(EdgeStrength,0,100);
        int chromatic=Math.Clamp(LiquidMaterial.ChromaticStrength,0,100);
        if(_textureStrength!=strength || _textureChromatic!=chromatic){DropTextures();_textureStrength=strength;_textureChromatic=chromatic;}
        if (strength==0 || _source is null || _sourceWidth < 1 || bounds.Width < 3 || bounds.Height < 3) return null;
        float effect=strength/50f;
        if (_lenses.TryGetValue(bounds,out var hit)) return hit;
        if (_lenses.Count >= 12) DropTextures();
        const int h=16;
        int w=Math.Clamp(bounds.Width/3,20,164);
        var texture=new Bitmap(w,h,PixelFormat.Format32bppArgb);
        var pixels=new int[w*h];
        for(int j=0;j<h;j++) for(int i=0;i<w;i++) {
            float x=(i+.5F)/w, y=(j+.5F)/h;
            float edgeY=2*y-1;
            float tip=Math.Min(x,1-x)*bounds.Width / Math.Max(1,bounds.Height);
            float rim=MathF.Pow(MathF.Abs(edgeY),3);
            float curve = MathF.Pow(1-Math.Clamp(tip*1.6F,0,1),2);
            float dx=(x<.5F ? 1 : -1) * curve * .34F * bounds.Height*effect;
            float dy=-edgeY * rim * 2.8F*effect;
            float sx=(bounds.Left + x*bounds.Width + dx - _sourceLeft)/_sourceWidth*(Columns-1);
            float sy=(.12F + .78F*y)*(Rows-1)+dy;
            // Opposite sampling offsets are strongest near the curved ends and the rim.
            float split=4.2f*(chromatic/100f)*Math.Max(curve,.63f*rim);
            float direction=(x<.5f?-1:1);
            Color v=Sample(sx,sy);
            Color r=split>0?Sample(sx-split*direction,sy):v;
            Color b=split>0?Sample(sx+split*direction,sy):v;
            // Dark glass stays legible; the rim carries stronger page color.
            var pixel=Color.FromArgb((int)((20+37*rim+17*curve)*effect),r.R,v.G,b.B);
            if (StartWallpaper.FullRasterTimingBaseline) texture.SetPixel(i,j,pixel);
            else pixels[j*w+i]=pixel.ToArgb();
        }
        if (!StartWallpaper.FullRasterTimingBaseline) {
            var data=texture.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
            try {
                if (data.Stride==w*4) System.Runtime.InteropServices.Marshal.Copy(pixels,0,data.Scan0,pixels.Length);
                else for(int j=0;j<h;j++) System.Runtime.InteropServices.Marshal.Copy(pixels,j*w,data.Scan0+j*data.Stride,w);
            } finally { texture.UnlockBits(data); }
        }
        _lenses.Add(bounds,texture);
        return texture;
    }

    internal static bool CheckChromatic()
    {
        if(SystemInformation.HighContrast)return true;
        int previous=LiquidMaterial.ChromaticStrength, previousEdge=EdgeStrength;
        try {
            using var lens=new PageRefraction();
            lens._sourceWidth=336;
            lens._source=new Color[Columns*Rows];
            for(int i=0;i<lens._source.Length;i++){
                int v=20+2*(i%Columns);lens._source[i]=Color.FromArgb(v,v,v);
            }
            EdgeStrength=50;LiquidMaterial.ChromaticStrength=0;
            var bounds=new Rectangle(64,0,208,34);
            var regular=lens.Texture(bounds);
            if(regular is null)return false;
            Color neutral=regular.GetPixel(0,8),neutralCenter=regular.GetPixel(regular.Width/2,8);
            LiquidMaterial.ChromaticStrength=100;
            var color=lens.Texture(bounds);
            if(color is null)return false;
            Color edge=color.GetPixel(0,8),other=color.GetPixel(color.Width-1,8),center=color.GetPixel(color.Width/2,8);
            return neutral.R==neutral.G && neutral.B==neutral.G && edge.R>edge.B+5 &&
                other.B>other.R+5 && Math.Abs(center.R-neutralCenter.R)<=1 &&
                center.G==neutralCenter.G && Math.Abs(center.B-neutralCenter.B)<=1;
        } finally {LiquidMaterial.ChromaticStrength=previous;EdgeStrength=previousEdge;}
    }
    private Color Sample(float x,float y)
    {
        x=Math.Clamp(x,0,Columns-1); y=Math.Clamp(y,0,Rows-1);
        int ix=(int)x, iy=(int)y, nx=Math.Min(ix+1,Columns-1), ny=Math.Min(iy+1,Rows-1);
        Color a=_source![iy*Columns+ix],b=_source[iy*Columns+nx],c=_source[ny*Columns+ix],d=_source[ny*Columns+nx];
        float tx=x-ix, ty=y-iy;
        int Mix(int p,int q,int r,int s)=>(int)((p+(q-p)*tx)*(1-ty)+(r+(s-r)*tx)*ty);
        return Color.FromArgb(Mix(a.R,b.R,c.R,d.R),Mix(a.G,b.G,c.G,d.G),Mix(a.B,b.B,c.B,d.B));
    }
    private bool Clear()
    {
        bool had=_source is not null;
        _source=null;
        if(had) DropTextures();
        return had;
    }
    private void DropTextures()
    {
        foreach(var bitmap in _lenses.Values) bitmap.Dispose();
        _lenses.Clear();
    }
    public void Dispose() => Clear();
}
