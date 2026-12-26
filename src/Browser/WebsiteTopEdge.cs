internal static class WebsiteTopEdge
{
    internal static Color? Sample(Bitmap frame)
    {
        if(frame.Width<24 || frame.Height<24)return null;
        Span<int> red=stackalloc int[39], green=stackalloc int[39], blue=stackalloc int[39];
        var samples=new Color[39];
        int n=0;
        // Read only three rows just within the top edge. Skip the outermost
        // columns (window rounding and scrollbar) and ignore isolated glyphs.
        for(int y=2;y<=6;y+=2)for(int x=1;x<=13;x++){
            var c=frame.GetPixel(x*(frame.Width-1)/14,y);
            if(c.A<250 || c.ToArgb()==Color.Magenta.ToArgb())continue;
            red[n]=c.R;green[n]=c.G;blue[n]=c.B;samples[n++]=c;
        }
        if(n<30)return null;
        red[..n].Sort();green[..n].Sort();blue[..n].Sort();
        var mid=Color.FromArgb(red[n/2],green[n/2],blue[n/2]);
        int agreement=0;
        foreach(var c in samples[..n]){
            if(Math.Abs(c.R-mid.R)<=9 && Math.Abs(c.G-mid.G)<=9 && Math.Abs(c.B-mid.B)<=9)agreement++;
        }
        // Keep normal frosted rendering for genuinely multicolor headers.
        return agreement*3>=n*2?mid:null;
    }

    internal static bool CheckFixture()
    {
        using var frame=new Bitmap(280,220);
        using var g=Graphics.FromImage(frame);
        foreach(var edge in new[]{Color.White,Color.FromArgb(128,128,128),Color.Black}){
            g.Clear(Color.DarkRed);
            using var paint=new SolidBrush(edge);
            g.FillRectangle(paint,0,0,frame.Width,24);
            g.FillRectangle(Brushes.Yellow,50,0,16,9);
            if(Sample(frame)?.ToArgb()!=edge.ToArgb())return false;
        }
        g.FillRectangle(Brushes.Navy,0,0,frame.Width/2,20);
        g.FillRectangle(Brushes.Salmon,frame.Width/2,0,frame.Width/2,20);
        return Sample(frame) is null;
    }
}