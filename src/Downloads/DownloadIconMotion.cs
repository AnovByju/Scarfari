using System.Drawing.Drawing2D;

internal readonly record struct DownloadIconState(int Active,float? Fraction)
{
    internal static DownloadIconState Idle=>new(0,null);
}

internal static class DownloadIconMotion
{
    internal const int ArrivalMs=300,CompletionMs=720,ProgressMs=180;
    internal readonly record struct Frame(float Scale,float ArrowOffset,float Halo,float Check);
    internal static Frame At(double elapsed,bool saved,bool otherActive)
    {
        float t=Math.Clamp((float)(elapsed/(saved?CompletionMs:ArrivalMs)),0,1);
        if(t>=1)return new(1,0,0,0);
        if(saved){
            float bump=MathF.Sin(MathF.PI*Math.Clamp(t*2.4f,0,1));
            float check=0; // Completed downloads are shown in blue, not a replacement checkmark.
            return new(1+.16f*bump,0,.6f*bump,check);
        }
        float settle=MathF.Sin(MathF.PI*t);
        return new(1+.13f*settle,-2.1f*(1-GlassMotion.EaseOut(t))+.8f*MathF.Sin(2*MathF.PI*t)*settle,.7f*settle,0);
    }
    internal static Frame Rest=>new(1,0,0,0);
    internal static int PaintFailures;
    private static bool RecoverablePaintFailure(Exception e)=>e is ArgumentException or
        System.Runtime.InteropServices.ExternalException or OutOfMemoryException or InvalidOperationException;
    internal static void Paint(Graphics g,Color ink,Color accent,DownloadIconState state,float progress,Frame frame,int unread=0)
    {
        // GDI+ reports some invalid tiny sweep geometry as OutOfMemory (even
        // on machines with ample RAM). A decorative icon must never crash a download.
        if(unread>0)ink=accent;
        GraphicsState? saved=null;
        try{
            saved=g.Save();
            var scale=float.IsFinite(frame.Scale)?Math.Clamp(frame.Scale,.85f,1.2f):1;
            g.ScaleTransform(scale,scale);
            using var normal=new Pen(ink,1.4f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
            using var blue=new Pen(accent,1.55f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
            if(float.IsFinite(frame.Halo)&&frame.Halo>.01f){
                using var halo=new SolidBrush(Color.FromArgb((int)Math.Clamp(frame.Halo*35,0,35),accent));
                g.FillEllipse(halo,-8,-8,16,16);
            }
            if(state.Active>0){
                using var track=new Pen(Color.FromArgb(80,ink),1.4f);
                g.DrawEllipse(track,-6,-6,12,12);
                float fraction=state.Fraction.HasValue?(float.IsFinite(progress)?Math.Clamp(progress,0,1):0):100f/360;
                DrawProgress(g,blue,accent,fraction);
            }else g.DrawEllipse(normal,-6,-6,12,12);
            float dy=float.IsFinite(frame.ArrowOffset)?Math.Clamp(frame.ArrowOffset,-2.2f,2.2f):0;
            g.DrawLine(normal,0,-3.4f+dy,0,3.2f+dy);
            g.DrawLines(normal,new PointF[]{new(-2.3f,.8f+dy),new(0,3.3f+dy),new(2.3f,.8f+dy)});
        }catch(Exception e) when(RecoverablePaintFailure(e)){
            Interlocked.Increment(ref PaintFailures);
            System.Diagnostics.Debug.WriteLine("Downloads glyph frame skipped: "+e.GetType().Name);
        }finally{
            if(saved is not null)try{g.Restore(saved);}catch(Exception e)when(RecoverablePaintFailure(e)){}
        }
        if(unread>1)try{
            string label=unread>99?"99+":unread.ToString(System.Globalization.CultureInfo.InvariantCulture);
            using var font=new Font("Segoe UI Semibold",6.4f,FontStyle.Bold,GraphicsUnit.Pixel);
            using var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center};
            float width=label.Length>2?14f:label.Length>1?11f:8.5f;
            var badge=new RectangleF(3.5f,-10.5f,width,8.5f);
            // Rounded ends without degenerate AddArc paths at one-digit width.
            using var fill=new SolidBrush(accent);
            g.FillEllipse(fill,badge.X,badge.Y,badge.Height,badge.Height);
            if(badge.Width>badge.Height){
                g.FillRectangle(fill,badge.X+badge.Height/2,badge.Y,badge.Width-badge.Height,badge.Height);
                g.FillEllipse(fill,badge.Right-badge.Height,badge.Y,badge.Height,badge.Height);
            }
            using var text=new SolidBrush(SystemInformation.HighContrast?SystemColors.HighlightText:Color.White);
            g.DrawString(label,font,text,badge,format);
        }catch(Exception e)when(RecoverablePaintFailure(e)){
            Interlocked.Increment(ref PaintFailures);
            System.Diagnostics.Debug.WriteLine("Downloads count frame skipped: "+e.GetType().Name);
        }
    }
    private static void DrawProgress(Graphics g,Pen stroke,Color accent,float fraction)
    {
        if(fraction<=0)return;
        if(fraction>=.999f){g.DrawEllipse(stroke,-6,-6,12,12);return;}
        // Never ask GDI+ to create a near-zero arc; a very early transfer gets
        // a round dot, then an arc made from bounded, distinct line segments.
        if(fraction<.0125f){using var dot=new SolidBrush(accent);g.FillEllipse(dot,-.8f,-6.8f,1.6f,1.6f);return;}
        int count=Math.Clamp((int)MathF.Ceiling(fraction*64),2,64);
        Span<PointF> points=stackalloc PointF[count+1];
        for(int i=0;i<=count;i++){
            float theta=-MathF.PI/2+2*MathF.PI*fraction*i/count;
            points[i]=new(6*MathF.Cos(theta),6*MathF.Sin(theta));
        }
        g.DrawLines(stroke,points.ToArray());
    }

    internal static bool CheckForFixture()
    {
        int failures=PaintFailures;
        var arrival=At(150,false,false);var complete=At(240,true,false);
        if(arrival.Scale<=1 || arrival.Halo<=0 || At(0,false,false).ArrowOffset>=0 ||
           complete.Check!=0 || At(240,true,true).Check!=0 || At(ArrivalMs,false,false)!=Rest ||
           At(CompletionMs,true,false)!=Rest)return false;
        // Render the actual production glyph at two palettes and DPI scales,
        // not merely animation numbers. All changed pixels fit the icon slot.
        foreach(var palette in new[]{ChromePalette.Default,ChromePalette.Matching(Color.White)})
        foreach(float scale in new[]{1f,1.5f,2f}){
            using var idle=new Bitmap(40,40);using var live=new Bitmap(40,40);using var done=new Bitmap(40,40);
            void Render(Bitmap target,DownloadIconState state,float progress,Frame frame,int unread=0){
                using var g=Graphics.FromImage(target);g.Clear(palette.Frame);g.SmoothingMode=SmoothingMode.AntiAlias;g.TranslateTransform(20,20);g.ScaleTransform(scale,scale);
                Paint(g,palette.Ink,LiquidMaterial.Accent(palette.Light),state,progress,frame,unread);
            }
            Render(idle,DownloadIconState.Idle,0,Rest);Render(live,new(1,.55f),.55f,arrival);Render(done,DownloadIconState.Idle,0,Rest,3);
            int a=0,b=0;
            for(int y=0;y<40;y++)for(int x=0;x<40;x++){
                if(idle.GetPixel(x,y)!=live.GetPixel(x,y))a++;
                if(idle.GetPixel(x,y)!=done.GetPixel(x,y))b++;
            }
            if(a<20||b<20)return false;
            // Stress the exact formerly dangerous tiny arc sweep, rapid
            // progress updates, active/complete retargeting and all badge sizes.
            foreach(float fraction in new[]{float.NaN,0f,1e-9f,.000001f,.00002778f,.0001f,.001f,.01f,.0125f,.05f,.5f,.99f,1f})
            foreach(int unread in new[]{0,1,2,9,10,99,100}){
                Render(live,new(1,float.IsNaN(fraction)?0:fraction),fraction,At(12,false,false),unread);
                Render(done,DownloadIconState.Idle,0,At(200,true,false),unread);
            }
        }
        return PaintFailures==failures;
    }
}