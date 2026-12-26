using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal static partial class StartWallpaper
{
    private static readonly Lazy<Bitmap> FoldedLightSample = new(() => SampleFold(HomeAppearance.FoldedLight));
    private static readonly Lazy<Bitmap> FoldedDarkSample = new(() => SampleFold(HomeAppearance.FoldedDark));
    private static readonly Lazy<Bitmap> FoldedRoseSample = new(() => SampleFold(HomeAppearance.FoldedRose));
    private static readonly Lazy<Bitmap> FoldedGoldSample = new(() => SampleFold(HomeAppearance.FoldedGold));

    internal static bool IsFolded(HomeAppearance art) =>
        art is HomeAppearance.FoldedLight or HomeAppearance.FoldedDark or HomeAppearance.FoldedRose or HomeAppearance.FoldedGold;

    private static Bitmap SampleFold(HomeAppearance art)
    {
        var image=new Bitmap(100,65,PixelFormat.Format24bppRgb);
        using var canvas=Graphics.FromImage(image);
        DrawFoldedPaper(canvas,new Rectangle(Point.Empty,image.Size),art);
        return image;
    }

    // Original, resolution-independent paper planes. They meet just above the
    // top edge, where the reference's blue corner and pearl sheet converge.
    private static void DrawFoldedPaper(Graphics graphics,Rectangle frame,HomeAppearance art)
    {
        var state=graphics.Save();
        try {
            graphics.TranslateTransform(frame.X,frame.Y);
            graphics.ScaleTransform(frame.Width/1000f,frame.Height/1000f);
            graphics.SmoothingMode=SmoothingMode.AntiAlias;
            var paper=new RectangleF(-8,-8,1016,1016);
            PointF tip=new(880,-12), creaseEnd=new(470,1010);
            int[] colors=art switch {
                HomeAppearance.FoldedDark => [0x1f3838,0x0d2024,0x2d4c86,0x13244d,0x7a8694,0x4b5666,0x497582,0x203e4c],
                HomeAppearance.FoldedRose => [0xc7d1c8,0x798d8d,0x65425f,0x301c35,0xf6eade,0xd7c4bc,0xe2b6be,0xb47989],
                HomeAppearance.FoldedGold => [0xb5d2df,0x7097b2,0xe0b554,0xa3712a,0xfff6df,0xe1d8bd,0xffad7b,0xcb693e],
                _ => [0x718e88,0x2f4e46,0x6285c4,0x324e92,0xeeeae0,0xb3b8bb,0xb0d8d9,0x63949c]
            };
            Color Tone(int index)=>Color.FromArgb(unchecked((int)0xff000000)|colors[index]);
            void Plane(PointF[] points,Color start,Color end,float angle) {
                using var light=new LinearGradientBrush(paper,start,end,angle);
                if(points.Length==0) graphics.FillRectangle(light,paper);
                else graphics.FillPolygon(light,points);
            }
            Plane([],Tone(0),Tone(1),65);
            Plane([new(-8,-8),tip,creaseEnd,new(-8,1010)],Tone(2),Tone(3),75);
            Plane([new(-8,-8),tip,new(-8,890)],Tone(4),Tone(5),107);
            Plane([new(-8,-8),tip,new(-8,410)],Tone(6),Tone(7),34);

            // Shade the exposed plane perpendicular to the fold. Use the same
            // strip width throughout so no wrapped gradient seam appears below it.
            float dx=creaseEnd.X-tip.X, dy=creaseEnd.Y-tip.Y;
            float reach=56f/MathF.Sqrt(dx*dx+dy*dy);
            PointF Edge(PointF p)=>new(p.X+dy*reach,p.Y-dx*reach);
            using var shadow=new LinearGradientBrush(tip,Edge(tip),
                Color.FromArgb(art==HomeAppearance.FoldedDark?88:79,5,13,24),Color.FromArgb(0,5,13,24)) {
                WrapMode=WrapMode.TileFlipXY
            };
            graphics.FillPolygon(shadow,[tip,creaseEnd,Edge(creaseEnd),Edge(tip)]);
        } finally { graphics.Restore(state); }
    }
}
