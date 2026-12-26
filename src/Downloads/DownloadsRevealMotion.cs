internal static class DownloadsRevealMotion
{
    // One 300-ms real-time deadline for the spring and Gaussian fade.
    // Closing goes farther than opening's initial frame so it disappears
    // at the size of the anchor button, rather than jumping away at 40%.
    internal const double Duration=.300, CloseTarget=-.48;
    internal static (double Phase,double Velocity) Sample(double from,double initialVelocity,bool opening,double seconds)
    {
        double target=opening?1:CloseTarget;
        if(seconds<=0)return(from,initialVelocity);
        if(seconds>=Duration)return(target,0);
        double frequency=2*Math.PI/Duration;
        double damping=opening?.74:.97;
        double a=frequency*damping,b=frequency*Math.Sqrt(1-damping*damping);
        double x=from-target,c=(initialVelocity+a*x)/b;
        double cos=Math.Cos(b*seconds),sin=Math.Sin(b*seconds),exp=Math.Exp(-a*seconds);
        double wave=x*cos+c*sin;
        double displacement=exp*wave, velocity=exp*(b*(-x*sin+c*cos)-a*wave);
        // Smooth the spring's residual tail to zero at 300ms, including
        // its derivative. Retargets start with the last presented velocity.
        const double tailStart=.225, tailLength=Duration-tailStart;
        if(seconds>tailStart){
            double u=(seconds-tailStart)/tailLength;
            double blend=1-u*u*(3-2*u), rate=-6*u*(1-u)/tailLength;
            velocity=velocity*blend+displacement*rate;
            displacement*=blend;
        }
        return(target+displacement,velocity);
    }
    internal static double Scale(double phase)=>.40+.60*Math.Clamp(phase,CloseTarget,1.1);
    internal static double SubtleFade(double phase)=>.92+.08*Math.Clamp(phase,0,1);
    internal static double FrostTime(double from,bool opening,double elapsedSeconds)=>
        from+((opening?1:0)-from)*Math.Clamp(elapsedSeconds/Duration,0,1);
    internal static float Frost(double phase)
    {
        double u=Math.Clamp(phase,0,1);
        return (float)(u*u*(3-2*u));
    }
    internal static Rectangle Bounds(Rectangle final,Point pivot,double phase)
    {
        double scale=Scale(phase);
        return new Rectangle(
            (int)Math.Round(pivot.X+(final.X-pivot.X)*scale),
            (int)Math.Round(pivot.Y+(final.Y-pivot.Y)*scale),
            Math.Max(1,(int)Math.Round(final.Width*scale)),
            Math.Max(1,(int)Math.Round(final.Height*scale)));
    }
    internal static bool Settled(double phase,double velocity,bool opening,double seconds)=>seconds>=Duration;
    internal static bool Check()
    {
        var rect=new Rectangle(100,200,320,100);
        var anchor=new Point(390,200);
        var start=Bounds(rect,anchor,0);
        var end=Bounds(rect,anchor,CloseTarget);
        if(start.Width!=128 || start.Y!=200 || Bounds(rect,anchor,1)!=rect || end.Width>40 || end.Y!=200 ||
           Frost(0)!=0 || Frost(1)!=1 || Frost(.5)!=.5f || Frost(.25)>=Frost(.5) || Frost(.75)<=Frost(.5) ||
           FrostTime(0,true,.15)!=.5 || FrostTime(1,false,.30)!=0 || SubtleFade(0)!=.92 || SubtleFade(1)!=1)return false;
        bool overshoot=false;
        double previousClose=1;
        for(int ms=0;ms<=300;ms++){
            var (p,v)=Sample(0,0,true,ms/1000d);
            overshoot|=p>1.005;
            if(p<-.0001 || p>1.1 || !double.IsFinite(v))return false;
            var (q,w)=Sample(1,0,false,ms/1000d);
            if(q>previousClose+.000001 || q<CloseTarget-.000001 || !double.IsFinite(w))return false;
            previousClose=q;
        }
        var last=Sample(0,0,true,.300);
        var closed=Sample(1,0,false,.300);
        var previous=Sample(1,0,false,.20);
        var reversed=Sample(previous.Phase,previous.Velocity,true,0);
        return overshoot && last==(1d,0d) && closed==(CloseTarget,0d) && reversed==previous &&
               previous.Phase<0 && !Settled(0,0,false,.299) && Settled(CloseTarget,0,false,.300) &&
               Bounds(rect,new Point(390,299),1)==rect;
    }
}