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
    // The reference's panel is a full-width translation, with the content
    // edge and toolbar sharing one progress value. Approximate the measured
    // 30 Hz samples with monotone cubic segments (zero velocity at each end).
    internal const int SidebarOpenMs=300, SidebarCloseMs=280;
    private static readonly double[] SidebarOpenSamples=[0,.11,.39,.59,.76,.87,.93,.967,.99,1];
    private static readonly double[] SidebarCloseSamples=[0,.07,.34,.59,.733,.85,.92,.98,1];
    internal static double SidebarDuration(bool opening,double distance)=>
        Math.Max(100,(opening?SidebarOpenMs:SidebarCloseMs)*Math.Abs(distance));
    internal static (double Position,double Velocity) SidebarSpring(double from,double target,double velocity,double elapsed,double duration)
    {
        if(duration<=0 || elapsed>=duration)return(target,0);
        if(elapsed<=0)return(from,velocity);
        // Reversal carries the signed instantaneous velocity and never
        // teleports to a new keyframe or restarts from an endpoint.
        if(Math.Abs(velocity)>.000001){
            var (p,v)=DampedSpring(from,target,velocity,elapsed,duration);
            return p<0 || p>1?(Math.Clamp(p,0,1),0):(p,v);
        }
        var samples=target>from?SidebarOpenSamples:SidebarCloseSamples;
        int n=samples.Length-1;
        double sample=elapsed/duration*n;
        int i=Math.Min(n-1,(int)sample);
        double t=sample-i, t2=t*t,t3=t2*t;
        double a=samples[i],b=samples[i+1];
        double Tangent(int j){
            if(j==0 || j==n)return 0;
            double l=samples[j]-samples[j-1],r=samples[j+1]-samples[j];
            return l<=0 || r<=0?0:2*l*r/(l+r);
        }
        double ma=Tangent(i),mb=Tangent(i+1);
        double phase=(2*t3-3*t2+1)*a+(t3-2*t2+t)*ma+(-2*t3+3*t2)*b+(t3-t2)*mb;
        double slope=(6*t2-6*t)*a+(3*t2-4*t+1)*ma+(-6*t2+6*t)*b+(3*t2-2*t)*mb;
        return (from+(target-from)*Math.Clamp(phase,0,1),(target-from)*slope*n/duration);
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
        if(Math.Abs(SidebarSpring(0,1,0,100,SidebarOpenMs).Position-.59)>.02 ||
            Math.Abs(SidebarSpring(1,0,0,140,SidebarCloseMs).Position-.267)>.02)return false;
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
