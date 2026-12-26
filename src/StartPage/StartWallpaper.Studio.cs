#pragma warning disable CA5394 // Seeded, deterministic geometric wallpaper art only; not authentication or cryptographic randomness.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal static partial class StartWallpaper
{
    private static readonly Lazy<Bitmap> TerrazzoSample=new(() => SampleIllustration(HomeAppearance.TerrazzoStudio));
    private static readonly Lazy<Bitmap> GridSample=new(() => SampleIllustration(HomeAppearance.NightGrid));

    private static void DrawTerrazzo(Graphics g)
    {
        Wash(g,0xf3e8dc,0xdec9b4,43f);
        int[] pigments=[0xa64f40,0xbd785a,0xe7bb8d,0x6d7d6e,0x869888,0x586376,0xd1979c,0xf9ead2];
        var rng=new Random(1518);
        // Irregular mineral chips suspended in a warm ground, not a repeated tile.
        for(int row=-1;row<=8;row++) for(int col=-1;col<=12;col++){
            float x=col*91+rng.NextSingle()*63,y=row*86+rng.NextSingle()*63;
            float radius=5+rng.NextSingle()*22, turn=rng.NextSingle()*MathF.PI*2;
            int jagged=5+rng.Next(4);
            var polygon=new PointF[jagged];
            for(int i=0;i<jagged;i++){
                float a=turn+i*MathF.PI*2/jagged;
                float edge=radius*(.64f+rng.NextSingle()*.50f);
                polygon[i]=new PointF(x+MathF.Cos(a)*edge,y+MathF.Sin(a)*edge*.78f);
            }
            var color=Hex(pigments[rng.Next(pigments.Length)]);
            using var stone=new SolidBrush(Color.FromArgb(184+rng.Next(51),color));
            using var glint=new Pen(Color.FromArgb(80,255,248,232),.8f);
            g.FillPolygon(stone,polygon);
            g.DrawLine(glint,polygon[0],polygon[1]);
        }
        using var grain=new SolidBrush(Color.FromArgb(40,116,80,62));
        using var pale=new SolidBrush(Color.FromArgb(95,255,248,229));
        for(int i=0;i<164;i++){
            float x=rng.NextSingle()*1000,y=rng.NextSingle()*650;
            float speck=.6f+rng.NextSingle()*3.2f;
            g.FillEllipse(i%3==0?pale:grain,x,y,speck,speck*.68f);
        }
    }

    private static void DrawNightGrid(Graphics g)
    {
        Wash(g,0x182d42,0x091625,86f);
        using var grid=new Pen(Color.FromArgb(25,144,196,209),.9f);
        using var major=new Pen(Color.FromArgb(36,151,204,225),1.0f);
        for(int i=0;i<=50;i++){
            int x=i*20;
            g.DrawLine(i%5==0?major:grid,x,0,x,650);
        }
        for(int i=0;i<=33;i++){
            int y=i*20;
            g.DrawLine(i%5==0?major:grid,0,y,1000,y);
        }
        using var baseline=new Pen(Color.FromArgb(78,140,192,210),1.25f);
        g.DrawLine(baseline,0,557,1000,557);
        g.DrawLine(grid,0,619,1000,619);
        void Tower(float x,float y,float w,float h,float roof,int bays,int levels,int face,int side,int edge,bool showcase=false)
        {
            float b=y+h;
            var front=new PointF[]{new(x,y),new(x+w,y),new(x+w,b),new(x,b)};
            var flank=new PointF[]{new(x+w,y),new(x+w+roof,y-roof*.55f),new(x+w+roof,b-roof*.55f),new(x+w,b)};
            var top=new PointF[]{new(x,y),new(x+roof,y-roof*.55f),new(x+w+roof,y-roof*.55f),new(x+w,y)};
            using var filled=new SolidBrush(Hex(face));
            using var shade=new SolidBrush(Hex(side));
            using var crown=new SolidBrush(Color.FromArgb(72,Hex(edge)));
            using var rim=new Pen(Color.FromArgb(showcase?151:92,Hex(edge)),showcase?1.45f:1.15f);
            using var detail=new Pen(Color.FromArgb(showcase?101:53,Hex(edge)),.82f);
            using var lamp=new SolidBrush(Color.FromArgb(160,242,194,126));
            g.FillPolygon(filled,front);g.FillPolygon(shade,flank);g.FillPolygon(crown,top);
            g.DrawPolygon(rim,front);g.DrawPolygon(rim,flank);g.DrawPolygon(rim,top);
            for(int i=1;i<levels;i++){
                float q=y+h*i/levels;
                g.DrawLine(detail,x,q,x+w,q);
                g.DrawLine(detail,x+w,q,x+w+roof,q-roof*.55f);
            }
            for(int i=1;i<bays;i++){float q=x+w*i/bays;g.DrawLine(detail,q,y,q,b);}
            if(showcase) {
                g.DrawLine(rim,x+w*.59f,y-roof*.34f,x+w*.59f,y-roof*.34f-45);
                g.DrawLine(detail,x+w*.59f-13,y-roof*.34f-36,x+w*.59f+14,y-roof*.34f-36);
                for(int r=1;r<levels;r++) for(int c=0;c<bays;c++){
                    if((r*23+c*7)%15!=2)continue;
                    g.FillRectangle(lamp,x+w*(c+.25f)/bays,y+h*(r+.32f)/levels,w*.37f/bays,h*.26f/levels);
                }
            }
        }
        Tower(752,338,125,217,79,7,13,0x1a3851,0x0e2436,0x77a9c6);
        Tower(881,399,102,159,53,6,9,0x24475f,0x102b41,0x79b4ca);
        Tower(688,469,165,89,45,9,5,0x213d54,0x11293d,0x84a8c0);
        Tower(844,240,112,322,53,6,17,0x27465f,0x0e2538,0xa7c5da,true);
        Tower(-59,428,126,130,50,6,8,0x244158,0x152e43,0x81a4bd);
        Tower(54,489,90,67,47,5,4,0x19364b,0x122c40,0x638fa9);
        Tower(628,514,195,44,33,16,3,0x163148,0x12273a,0x76a3bf);
        // Construction-rule markings and quiet drafting hatch below the skyline.
        using var marks=new Pen(Color.FromArgb(95,128,185,208),1f);
        g.DrawLine(marks,610,237,610,560);
        g.DrawLine(marks,597,237,623,237);
        g.DrawLine(marks,597,560,623,560);
        for(int i=0;i<18;i++)g.DrawLine(grid,610,247+i*17,617,247+i*17);
        for(int i=0;i<43;i++)g.DrawLine(grid,i*24,572,i*24+21,555);
    }
}

#pragma warning restore CA5394
