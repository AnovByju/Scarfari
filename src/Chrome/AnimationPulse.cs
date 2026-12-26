using System.Diagnostics;
using System.Runtime.InteropServices;

// One clock per WinForms UI thread. Never wait on the message pump, and never
// queue a backlog of missed animation frames when painting takes too long.
internal sealed class AnimationPulse : IDisposable
{
    [ThreadStatic] private static FrameLoop? _loop;
    private FrameLoop? _owner;
    private bool _disposed;
    internal event EventHandler? Tick;
    internal bool Enabled => _owner!=null;

    internal void Start()
    {
        if(Enabled || _disposed)return;
        _owner=_loop??=new FrameLoop();
        _owner.Add(this);
    }
    internal void Stop()
    {
        _owner?.Remove(this);
        _owner=null;
    }
    public void Dispose()
    {
        Stop();
        _disposed=true;
        Tick=null;
    }

    private sealed class FrameLoop
    {
        private readonly WindowsFormsSynchronizationContext _ui=
            SynchronizationContext.Current as WindowsFormsSynchronizationContext ?? new();
        private readonly List<AnimationPulse> _active=new(8),_batch=new(8);
        private readonly SendOrPostCallback _draw;
        private readonly AutoResetEvent _wake=new(false);
        private volatile bool _running;
        private Thread? _clockThread;
        private volatile bool _pending;
        private bool _compositor=OperatingSystem.IsWindowsVersionAtLeast(10,0,22000);
        internal FrameLoop()=>_draw=Draw;

        internal void Add(AnimationPulse pulse)
        {
            if(!_active.Contains(pulse))_active.Add(pulse);
            _running=true;
            EnsureThread();
            RequestFrame();
        }
        internal void Remove(AnimationPulse pulse)
        {
            _active.Remove(pulse);
            if(_active.Count==0)_running=false;
        }
        private void EnsureThread()
        {
            if(_clockThread is { IsAlive:true })return;
            _clockThread=new Thread(ClockLoop) {
                IsBackground=true,
                Priority=ThreadPriority.AboveNormal,
                Name="Scarfari Compositor Clock"
            };
            _clockThread.Start();
        }
        private void RequestFrame()
        {
            if(_pending || _active.Count==0)return;
            _pending=true;
            _wake.Set();
        }

        [DllImport("dcomp.dll",ExactSpelling=true)]
        private static extern uint DCompositionWaitForCompositorClock(uint count,nint handles,uint timeoutInMs);

        private void ClockLoop()
        {
            while(true){
                _wake.WaitOne();
                if(!_running){
                    _pending=false;
                    continue;
                }
                long start=Stopwatch.GetTimestamp();
                bool signaled=false;
                if(_compositor){
                    try { signaled=DCompositionWaitForCompositorClock(0,0,32)==0; }
                    catch(Exception ex) when(ex is EntryPointNotFoundException or DllNotFoundException){_compositor=false;}
                }
                // Older Windows, disconnected sessions and displays in standby.
                if(!signaled){
                    int remaining=16-(int)Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    if(remaining>0)Thread.Sleep(remaining);
                }
                try{_ui.Post(_draw,null);}
                catch(InvalidOperationException){ _running=false; _pending=false; return; /* The owning UI thread exited. */ }
            }
        }
        private void Draw(object? unused)
        {
            // A callback may dispose its own window or start another animation.
            _batch.AddRange(_active);
            try{
                foreach(var pulse in _batch)
                    if(pulse._owner==this)pulse.Tick?.Invoke(pulse,EventArgs.Empty);
            }finally{
                _batch.Clear();
                _pending=false;
                RequestFrame();
            }
        }
    }
}

// Retarget from the last drawn value AND preserve signed velocity even if the
// pointer changes direction between two compositor ticks.
internal sealed class PointerTransition : IDisposable
{
    private readonly AnimationPulse _pulse=new();
    private readonly Control _control;
    private long _started;
    private double _from,_target,_velocity,_duration;
    internal float Value {get;private set;}
    internal PointerTransition(Control control)
    {
        _control=control;
        _pulse.Tick+=(_,_)=>{
            double elapsed=GlassMotion.Elapsed(_started);
            var (pos,_)=GlassMotion.DampedSpring(_from,_target,_velocity,elapsed,_duration);
            Value=(float)pos;
            if(elapsed>=_duration){_velocity=0;Value=(float)_target;_pulse.Stop();}
            _control.Invalidate();
        };
    }
    internal void MoveTo(float target)
    {
        if(target==_target)return;
        if(_pulse.Enabled){
            var (pos,vel)=GlassMotion.DampedSpring(_from,_target,_velocity,GlassMotion.Elapsed(_started),_duration);
            _from=pos;
            _velocity=vel;
        } else {
            _from=Value;
            _velocity=0;
        }
        _target=target;
        _duration=target==2?80:target==0?105:GlassMotion.HoverMs;
        _started=GlassMotion.Now;
        if(GlassMotion.Enabled && _control.Visible && Math.Abs(_from-target)>.001)_pulse.Start();
        else {_pulse.Stop();_velocity=0;Value=target;_control.Invalidate();}
    }
    public void Dispose()=>_pulse.Dispose();
}
