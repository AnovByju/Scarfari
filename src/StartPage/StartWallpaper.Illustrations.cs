#pragma warning disable CA5394 // Seeded, deterministic geometric wallpaper art only; not authentication or cryptographic randomness.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal static partial class StartWallpaper
{
    private static readonly Lazy<Bitmap> CoastSample = new(() => SampleIllustration(HomeAppearance.TidalCoast));
    private static readonly Lazy<Bitmap> BotanicalSample = new(() => SampleIllustration(HomeAppearance.BotanicalSketch));
    private static readonly Lazy<Bitmap> AuroraSample = new(() => SampleIllustration(HomeAppearance.MidnightAurora));

    internal static bool IsDarkPreset(HomeAppearance mode) =>
        mode is HomeAppearance.FoldedDark or HomeAppearance.MidnightAurora or HomeAppearance.NightGrid;

    internal static bool HasVectorArt(HomeAppearance mode) => IsFolded(mode) ||
        mode is HomeAppearance.TidalCoast or HomeAppearance.BotanicalSketch or HomeAppearance.MidnightAurora or
            HomeAppearance.TerrazzoStudio or HomeAppearance.NightGrid;

    private static Bitmap SampleIllustration(HomeAppearance mode)
    {
        var sample=new Bitmap(100,65,PixelFormat.Format24bppRgb);
        using var g=Graphics.FromImage(sample);
        DrawIllustration(g,new Rectangle(Point.Empty,sample.Size),mode);
        return sample;
    }

    private static void DrawIllustration(Graphics g,Rectangle frame,HomeAppearance mode)
    {
        if (IsFolded(mode)) { DrawFoldedPaper(g,frame,mode); return; }
        var saved=g.Save();
        try {
            g.TranslateTransform(frame.X,frame.Y);
            g.ScaleTransform(frame.Width/1000f,frame.Height/650f);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            switch(mode) {
                case HomeAppearance.TidalCoast: DrawCoast(g); break;
                case HomeAppearance.BotanicalSketch: DrawBotanical(g); break;
                case HomeAppearance.MidnightAurora: DrawAurora(g); break;
                case HomeAppearance.TerrazzoStudio: DrawTerrazzo(g); break;
                case HomeAppearance.NightGrid: DrawNightGrid(g); break;
            }
        } finally { g.Restore(saved); }
    }

    private static readonly RectangleF IllustrationCanvas=new(-4,-4,1008,658);
    private static Color Hex(int rgb)=>Color.FromArgb(unchecked((int)0xff000000)|rgb);
    private static void Wash(Graphics g,int first,int last,float angle)
    {
        using var color=new LinearGradientBrush(IllustrationCanvas,Hex(first),Hex(last),angle);
        g.FillRectangle(color,IllustrationCanvas);
    }

    private static void DrawCoast(Graphics g)
    {
        Wash(g,0x96c9cb,0x26556f,52f);
        void Shoal(int top,int bottom,int shift,float glint) {
            using var path=new GraphicsPath();
            path.AddBezier(-20,386+shift,230,317+shift,410,600+shift,665,414+shift);
            path.AddBezier(665,414+shift,812,294+shift,869,252+shift,1030,263+shift);
            using var spray=new Pen(Color.FromArgb((int)(glint*255),248,250,237),1.9f);
            using var shore=(GraphicsPath)path.Clone();
            shore.AddLine(1030,263+shift,1030,690);
            shore.AddLine(1030,690,-20,690);
            shore.CloseFigure();
            using var brush=new LinearGradientBrush(IllustrationCanvas,Hex(top),Hex(bottom),127f);
            g.FillPath(brush,shore);
            g.DrawPath(spray,path);
        }
        Shoal(0x3b7f8b,0x7bb6b0,-145,.21f);
        Shoal(0x70a7ad,0xa8cdc0,-88,.38f);
        Shoal(0x9cc8bc,0xc1d9c9,-48,.55f);
        Shoal(0xc2ded1,0xdee5cd,-18,.62f);
        Shoal(0xdcd9b8,0xf3dfbc,0,.90f);
        using var foam=new Pen(Color.FromArgb(140,255,252,231),1.25f);
        using var surf=new Pen(Color.FromArgb(62,246,253,235),1.0f);
        g.DrawBezier(surf,-14,177,230,104,316,318,502,304);
        g.DrawBezier(surf,4,199,190,133,281,280,441,318);
        g.DrawBezier(surf,465,285,632,314,749,124,977,106);
        g.DrawBezier(foam,42,382,202,375,293,468,438,478);
        g.DrawBezier(foam,651,441,771,368,871,275,998,285);
        var grains=new Random(139);
        using var grain=new SolidBrush(Color.FromArgb(39,104,91,61));
        for(int i=0;i<80;i++){
            float x=680+grains.NextSingle()*330,y=490+grains.NextSingle()*160;
            float dot=.65f+grains.NextSingle()*1.3f;
            g.FillEllipse(grain,x,y,dot,dot);
        }
    }

    private static void DrawBotanical(Graphics g)
    {
        Wash(g,0xf0ebdb,0xd1ddce,122f);
        // Arranged from the edges, leaving the favorites grid over clean paper.
        void Stem(PointF root,PointF a,PointF b,PointF tip,int leafCount,float leafScale,int green,bool fern=false) {
            using var stalk=new Pen(Color.FromArgb(125,Hex(green)),2.25f) { StartCap=LineCap.Round,EndCap=LineCap.Round };
            g.DrawBezier(stalk,root,a,b,tip);
            PointF At(float t){
                float q=1-t;
                return new(q*q*q*root.X+3*q*q*t*a.X+3*q*t*t*b.X+t*t*t*tip.X,
                    q*q*q*root.Y+3*q*q*t*a.Y+3*q*t*t*b.Y+t*t*t*tip.Y);
            }
            for(int i=0;i<leafCount;i++){
                float t=.15f+i*.78f/Math.Max(1,leafCount-1);
                var basePoint=At(t);
                var forward=At(t+.025f);
                float dx=forward.X-basePoint.X,dy=forward.Y-basePoint.Y;
                float length=Math.Max(.001f,MathF.Sqrt(dx*dx+dy*dy));
                dx/=length;dy/=length;
                float size=leafScale*(1f-.65f*t);
                if(fern){Leaf(1,size);Leaf(-1,size*.84f);}
                else Leaf(i%2==0 ? 1 : -1,size);
                void Leaf(int sign,float span) {
                    float nx=-dy*sign,ny=dx*sign;
                    PointF Local(float across,float along)=>new(basePoint.X+nx*span*across+dx*span*along,basePoint.Y+ny*span*across+dy*span*along);
                    float spread=fern?.24f:.43f;
                    using var blade=new GraphicsPath();
                    blade.AddBezier(basePoint,Local(.16f,spread),Local(.62f,.44f+spread),Local(.94f,.65f));
                    blade.AddBezier(Local(.94f,.65f),Local(.68f,.36f-spread),Local(.21f,-.12f),basePoint);
                    using var leaf=new SolidBrush(Color.FromArgb(fern?92:109,Hex(green)));
                    g.FillPath(leaf,blade);
                    using var vein=new Pen(Color.FromArgb(75,Hex(green)),.9f);
                    g.DrawBezier(vein,basePoint,Local(.28f,.25f),Local(.67f,.51f),Local(.91f,.64f));
                }
            }
        }
        Stem(new(-28,672),new(70,537),new(138,380),new(55,258),9,110,0x547959);
        Stem(new(19,677),new(128,602),new(239,542),new(340,594),11,105,0x557650,true);
        Stem(new(-27,592),new(3,516),new(-15,423),new(39,378),8,75,0x8c9e6d,true);
        Stem(new(1073,672),new(990,534),new(895,540),new(843,427),9,112,0x607b63);
        Stem(new(1045,496),new(956,456),new(949,334),new(912,278),11,80,0x759974,true);
        Stem(new(1044,-55),new(946,64),new(839,38),new(807,12),8,102,0x7f9772);
        Stem(new(1064,-40),new(1004,47),new(1030,119),new(944,191),9,78,0x56785d,true);
        var speck=new Random(263);
        using var fiber=new SolidBrush(Color.FromArgb(33,115,111,81));
        for(int i=0;i<104;i++) g.FillEllipse(fiber,speck.NextSingle()*1000,speck.NextSingle()*650,1.3f,.8f);
    }

    private static void DrawAurora(Graphics g)
    {
        Wash(g,0x171737,0x061623,97f);
        void ArcBand(float y,float rise,int hue,float width,int alpha) {
            using var arc=new GraphicsPath();
            arc.AddBezier(-180,y+80,160,y-200*rise,284,y+150*rise,557,y-70*rise);
            arc.AddBezier(557,y-70*rise,726,y-184*rise,920,y-112*rise,1160,y-235*rise);
            for(int i=6;i>=1;i--){
                using var pen=new Pen(Color.FromArgb(i==1?alpha:Math.Max(3,alpha/10),Hex(hue)),width*(.20f+i*.17f)){
                    StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round
                };
                g.DrawPath(pen,arc);
            }
        }
        ArcBand(416,1.34f,0x655bd9,164,29);
        ArcBand(360,1.30f,0x546ac1,126,45);
        ArcBand(346,1.25f,0x59e7b3,138,57);
        ArcBand(342,1.25f,0x71f9d3,46,92);
        ArcBand(298,1.10f,0xa79af2,62,62);
        ArcBand(299,1.10f,0xc3c1ff,13,52);
        var rng=new Random(6210);
        using var starlight=new SolidBrush(Color.FromArgb(174,225,241,254));
        using var distant=new SolidBrush(Color.FromArgb(72,215,233,250));
        for(int i=0;i<98;i++) {
            float x=rng.NextSingle()*1000,y=rng.NextSingle()*585;
            float radius=.55f+rng.NextSingle()*(i%9==0?2.1f:.8f);
            g.FillEllipse(i%5==0?starlight:distant,x,y,radius,radius);
        }
        using var terrain=new GraphicsPath();
        terrain.AddLines(new PointF[]{new(-5,590),new(64,562),new(170,574),new(294,542),new(369,575),new(484,568),
            new(564,605),new(690,576),new(774,558),new(837,577),new(935,545),new(1005,565),new(1005,654),new(-5,654)});
        terrain.CloseFigure();
        using var ground=new LinearGradientBrush(IllustrationCanvas,Hex(0x101e2a),Hex(0x060e17),90f);
        g.FillPath(ground,terrain);
    }
}

#pragma warning restore CA5394
