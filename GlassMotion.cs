internal static class GlassMotion
{
    internal const int HoverMs=135, OpenMs=205, CloseMs=145;
    internal static bool Enabled => SystemInformation.IsMenuAnimationEnabled && !SystemInformation.HighContrast &&
        (!SystemParametersInfoW(0x1042,0,out int clientAnimation,0) || clientAnimation != 0);

    [System.Runtime.InteropServices.DllImport("user32.dll", ExactSpelling=true)]
    private static extern bool SystemParametersInfoW(uint action,uint parameter,out int value,uint flags);
    internal static long Now => System.Diagnostics.Stopwatch.GetTimestamp();
    internal static double Elapsed(long start)=>System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    internal static float Progress(long start,double duration)=>Math.Clamp((float)(Elapsed(start)/duration),0f,1f);
    // Moving objects start and settle at zero velocity. Direct feedback reacts
    // immediately on entry, with the mirrored curve for pointer exit.
    internal static float EaseInOut(float t)
    {
        t=Math.Clamp(t,0f,1f);
        return t*t*(3f-2f*t);
    }
    internal static float EaseOut(float t)
    {
        t=Math.Clamp(t,0f,1f);
        return t*(2f-t);
    }
    internal static float EaseIn(float t)
    {
        t=Math.Clamp(t,0f,1f);
        return t*t;
    }
    internal static float Feedback(float from,float to,float t)
    {
        if(t>=1)return to;
        if(t<=0)return from;
        var phase=to==0?EaseIn(t):EaseOut(t);
        return from+(to-from)*phase;
    }
    // General analytic critically damped spring. Works for any [from, target]
    // range, preserves signed velocity across interruptions/reversals, and
    // settles smoothly at the exact endpoint with zero derivative and no jump.
    internal static (double Position,double Velocity) DampedSpring(double from,double target,double velocity,double elapsed,double duration)
    {
        if(duration<=0 || elapsed>=duration)return (target,0);
        if(elapsed<=0)return (from,velocity);
        double u=elapsed/duration,omega=5.5/duration;
        double offset=from-target,term=velocity+omega*offset;
        double decay=Math.Exp(-omega*elapsed);
        double displacement=(offset+term*elapsed)*decay;
        double speed=(term-omega*(offset+term*elapsed))*decay;
        // Smoothly blend out the tiny residual tail over the final quarter.
        if(u>.75){
            double k=(u-.75)*4, q=1-k*k*(3-2*k);
            double dq=-24*k*(1-k)/duration;
            speed=speed*q+displacement*dq;
            displacement*=q;
        }
        return (target+displacement,speed);
    }
    // Analytic critically damped motion. Keep the configured duration, preserve
    // signed velocity at a reversal, and settle exactly at the endpoint.
    internal static (double Position,double Velocity) SidebarSpring(double from,double target,double velocity,double elapsed,double duration)
    {
        var (position,speed)=DampedSpring(from,target,velocity,elapsed,duration);
        if(position<0 || position>1)return (Math.Clamp(position,0,1),0);
        return (position,speed);
    }
    internal static float Scale(float level) => 1+Math.Min(level,1)*.043f-Math.Max(0,level-1)*.13f;
    internal static int RevealHeight(int height,int min,float phase) => Math.Min(height,Math.Max(min,(int)Math.Round(height*phase)));
    internal static bool Check()
    {
        if(EaseInOut(0)!=0 || EaseInOut(1)!=1 || Scale(2)>=Scale(1) || RevealHeight(150,20,1)!=150) return false;
        for(int i=1;i<=100;i++){
            float t=i/100f;
            if(EaseInOut(t)<EaseInOut((i-1)/100f) || Math.Abs(EaseInOut(t)+EaseInOut(1-t)-1)>.00001f ||
                Math.Abs(EaseIn(t)+EaseOut(1-t)-1)>.00001f)return false;
        }
        if(EaseInOut(.01f)>.001f || EaseInOut(.99f)<.999f || Feedback(.55f,0,0)!=.55f || Feedback(.55f,0,1)!=0)return false;
        double prior=0;
        for(int i=0;i<=260;i++){
            var (p,v)=SidebarSpring(0,1,0,i,260);
            if(p<prior || p>1 || v<-.000001)return false;
            prior=p;
        }
        var (at,velocity)=SidebarSpring(0,1,0,80,260);
        var (reverse,carried)=SidebarSpring(at,0,velocity,0,240);
        var (dp1,dv1)=DampedSpring(100,320,0,70,195);
        var (dp2,dv2)=DampedSpring(dp1,140,dv1,0,195);
        var (ds1,dsv1)=DampedSpring(0,1,0,40,200);
        var (ds2,dsv2)=DampedSpring(0,1,0,80,200);
        var (dsStep,_)=DampedSpring(ds1,1,dsv1,40,160);
        return prior==1 && reverse==at && carried==velocity &&
            SidebarSpring(at,0,velocity,240,240)==(0d,0d) &&
            dp2==dp1 && dv2==dv1 &&
            DampedSpring(dp1,140,dv1,195,195)==(140d,0d) &&
            Math.Abs(ds2-dsStep)<0.08 && !double.IsNaN(dsv2);
    }
}
