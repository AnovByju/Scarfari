using System.Drawing.Drawing2D;

internal static class FavoriteLogo
{
    private static readonly Dictionary<string,Bitmap?> Images=new(StringComparer.Ordinal);
    private static readonly Dictionary<string,string?> Inline=new(StringComparer.Ordinal);
    private static Stream? Open(string tone)=>typeof(FavoriteLogo).Assembly.GetManifestResourceStream("Scarfari.FavoriteIcons."+tone+".png");
    internal static string? Html(string tone)
    {
        if(Inline.TryGetValue(tone,out var value))return value;
        using var source=Open(tone);
        if(source is null){Inline[tone]=null;return null;}
        using var bytes=new MemoryStream();source.CopyTo(bytes);
        return Inline[tone]="<img alt=\"\" src=\"data:image/png;base64,"+Convert.ToBase64String(bytes.ToArray())+"\">";
    }
    internal static bool Paint(Graphics g,Rectangle box,string tone)
    {
        if(!Images.TryGetValue(tone,out var image)){
            using var source=Open(tone);
            if(source!=null){using var original=Image.FromStream(source);image=new Bitmap(original);}
            Images[tone]=image;
        }
        if(image!=null){
            int pad=(int)Math.Round(box.Width*(tone=="fitgirl"?.015f:.16f));
            var rect=Rectangle.Inflate(box,-pad,-pad);
            float scale=Math.Min(rect.Width/(float)image.Width,rect.Height/(float)image.Height);
            int w=(int)Math.Round(image.Width*scale),h=(int)Math.Round(image.Height*scale);
            var state=g.Save();g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            if(tone=="fitgirl"){using var mask=SafariSearchPopup.Round(box,box.Width/4);g.SetClip(mask,CombineMode.Intersect);} g.DrawImage(image,new Rectangle(box.X+(box.Width-w)/2,box.Y+(box.Height-h)/2,w,h));
            g.Restore(state);return true;
        }
        // Crisp vector marks for unavailable image assets and the Surprise action.
        if(tone is not ("youtube" or "fitgirl" or "surprise" or "cloud"))return false;
        var st=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TranslateTransform(box.X,box.Y);g.ScaleTransform(box.Width/100f,box.Height/100f);
        using var white=new SolidBrush(Color.White);
        if(tone=="youtube"){
            using var red=new SolidBrush(Color.FromArgb(255,0,34));
            using var shape=new GraphicsPath();
            shape.AddArc(17,26,18,18,180,90);shape.AddArc(65,26,18,18,270,90);
            shape.AddArc(65,56,18,18,0,90);shape.AddArc(17,56,18,18,90,90);shape.CloseFigure();
            g.FillPath(red,shape);g.FillPolygon(white,[new PointF(44,38),new PointF(44,62),new PointF(65,50)]);
        }else if(tone=="cloud"){
            using var blue=new SolidBrush(Color.FromArgb(25,144,230));
            g.FillEllipse(blue,18,43,34,28);g.FillEllipse(blue,34,25,34,38);g.FillEllipse(blue,57,40,27,30);g.FillRectangle(blue,34,51,35,19);
        }else if(tone=="surprise"){
            using var accent=new SolidBrush(Color.FromArgb(255,218,81));
            PointF[] points=new PointF[10];for(int i=0;i<10;i++){float a=-MathF.PI/2+i*MathF.PI/5;float r=i%2==0?32:13;points[i]=new(50+MathF.Cos(a)*r,50+MathF.Sin(a)*r);}
            g.FillPolygon(accent,points);
        }else{
            using var font=new Font("Segoe UI Semibold",34,FontStyle.Bold,GraphicsUnit.Pixel);
            using var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center};
            g.DrawString("FG",font,white,new RectangleF(0,0,100,100),fmt);
        }
        g.Restore(st);return true;
    }
}
