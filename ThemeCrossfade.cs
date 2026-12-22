using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using Microsoft.Win32;

internal static class ThemeCrossfade
{
    internal const int DurationMs=500;
    // Normalized luminance of the fixed settings background in the supplied clip,
    // sampled across the light and dark fades at roughly 33 ms spacing.
    private static readonly float[] Curve=[0,.038f,.128f,.270f,.425f,.554f,.655f,.736f,
        .805f,.855f,.903f,.938f,.960f,.977f,.991f,1];
    internal static float Phase(double elapsedMs)
    {
        double f=Math.Clamp(elapsedMs/DurationMs,0,1)*(Curve.Length-1);
        int lo=Math.Min(Curve.Length-2,(int)f);
        return Curve[lo]+(Curve[lo+1]-Curve[lo])*(float)(f-lo);
    }

    internal static bool SettingsLight(string theme)
    {
        if(theme=="Light")return true;
        if(theme=="Dark")return false;
        try {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme",0) is int light && light!=0;
        } catch(Exception error) when(error is UnauthorizedAccessException or System.Security.SecurityException or IOException) { return false; }
    }
    internal static Color SettingsCanvas(bool light)=>light?Color.FromArgb(232,232,232):Color.FromArgb(26,25,28);
    internal static Color SettingsHeader(bool light)=>light?Color.FromArgb(235,235,235):Color.FromArgb(45,45,45);
    internal static Color SettingsInk(bool light)=>light?Color.FromArgb(28,28,29):Color.FromArgb(240,240,242);

    private static readonly ConditionalWeakTable<Control,BlendSurface> Active=new();
    internal const int TabToolbarMs=180;
    internal static float TabToolbarPhase(double elapsed)=>GlassMotion.EaseInOut((float)Math.Clamp(elapsed/TabToolbarMs,0,1));
    internal static void Change(bool animate,Action apply,params Control[] surfaces) =>
        ChangeCore(animate,apply,null,surfaces);
    internal static void ChangeTabToolbar(bool animate,Action apply,Func<bool> materialChanged,params Control[] chrome) =>
        ChangeCore(animate,apply,TabToolbarPhase,chrome,materialChanged);
    private static void ChangeCore(bool animate,Action apply,Func<double,float>? transition,
        Control[] surfaces,Func<bool>? materialChanged=null)
    {
        if(!animate || !GlassMotion.Enabled){apply();return;}
        var taken=new List<(Control surface,Bitmap before)>();
        var created=new List<BlendSurface>();
        bool retargeted=false;
        BlendSurface? toolbarGuard=null;
        bool started=false;
        try{
            foreach(var surface in surfaces.Distinct()){
                if(!surface.Visible || surface.IsDisposed || surface.Disposing || !surface.IsHandleCreated ||
                    surface.Width<8 || surface.Height<8 || (long)surface.Width*surface.Height>1_400_000)continue;
                if(Active.TryGetValue(surface,out var existing)){
                    var current=existing.Snapshot();
                    retargeted=true;
                    existing.Dispose();
                    taken.Add((surface,current));
                } else if(Capture(surface) is {} scene) taken.Add((surface,scene));
            }
            // Enabling/disabling the native Back HWND can synchronously paint
            // its new palette before the rest of the chrome is presented.
            // Hold the outgoing toolbar frame *before* mutation, then reuse
            // that same cover for the existing crossfade. The rail is unchanged.
            if(materialChanged!=null && taken.FirstOrDefault(t=>ReferenceEquals(t.surface,surfaces[0])) is {surface:{Parent:not null} toolbar,before:{} frame}){
                toolbarGuard=new BlendSurface(toolbar,new Bitmap(frame),new Bitmap(frame),
                    transition:transition,sibling:true);
                Active.Add(toolbar,toolbarGuard);
                toolbarGuard.Attach();
                toolbarGuard.Update();
            }
            apply();
            if(materialChanged!=null && !retargeted && !materialChanged())return;
            // Capture the final capsule only for material transitions.
            // Same-theme switches keep their independent selection spring.
            if(materialChanged!=null)
                foreach(var (surface,_) in taken)
                    if(surface is SafariTabStrip strip)strip.SettleSelectionForChromeBlend();
            foreach(var (surface,before) in taken){
                if(surface.IsDisposed || surface.Disposing || !surface.Visible || surface.ClientSize!=before.Size)continue;
                using var after=Capture(surface);
                if(after is null || !Changed(before,after))continue;
                if(toolbarGuard is {IsDisposed:false} guard && ReferenceEquals(surface,surfaces[0])){
                    guard.SetTarget(new Bitmap(after));
                    created.Add(guard);
                }else{
                    var cover=new BlendSurface(surface,new Bitmap(before),new Bitmap(after),transition:transition,
                        sibling:materialChanged!=null);
                    Active.Add(surface,cover);
                    cover.Attach();
                    created.Add(cover);
                }
            }
            // Begin both rows from a shared compositor-clock epoch.
            long start=GlassMotion.Now;
            foreach(var cover in created)cover.Start(start);
            started=true;
        }finally{
            if(toolbarGuard!=null && (!started || !created.Contains(toolbarGuard)))toolbarGuard.Dispose();
            if(!started)foreach(var cover in created)cover.Dispose();
            foreach(var item in taken)item.before.Dispose();
        }
    }
    internal const int SettingsPaneMs=145;
    internal static float SettingsPanePhase(double elapsedMs)=>
        GlassMotion.EaseInOut((float)Math.Clamp(elapsedMs/SettingsPaneMs,0,1));

    internal static bool PaneActive(Control surface)=>Active.TryGetValue(surface,out _);
    internal static void ChangeSettingsPane(Form window,Panel surface,Func<Size> apply)
    {
        var start=window.ClientSize;
        if(!GlassMotion.Enabled || !CanPaintPane(surface)){
            window.ClientSize=apply();
            window.PerformLayout();
            return;
        }
        Bitmap? old=null;
        try {
            if(Active.TryGetValue(surface,out var running)){
                old=running.Snapshot();running.Dispose();
            }else old=Capture(surface);
            var target=apply();
            using var after=old!=null && CanPaintPane(surface) ? Capture(surface) : null;
            if(old is null || after is null){
                window.ClientSize=target;
                window.PerformLayout();
                return;
            }
            // Pad both frames, clipping at the current height instead of stretching text.
            var canvas=new Size(Math.Max(old.Width,after.Width),Math.Max(old.Height,after.Height));
            Bitmap Pad(Bitmap frame){
                var bitmap=new Bitmap(canvas.Width,canvas.Height,PixelFormat.Format32bppPArgb);
                using var g=Graphics.FromImage(bitmap);
                g.Clear(surface.BackColor);
                g.DrawImageUnscaled(frame,0,0);
                return bitmap;
            }
            void ResizePane(float phase){
                window.ClientSize=new Size(
                    start.Width+(int)Math.Round((target.Width-start.Width)*phase),
                    start.Height+(int)Math.Round((target.Height-start.Height)*phase));
            }
            surface.AutoScroll=false;
            window.PerformLayout();
            var cover=new BlendSurface(surface,Pad(old),Pad(after),transition:SettingsPanePhase,resize:ResizePane);
            cover.Disposed+=(_,_)=>{if(!surface.IsDisposed && !surface.Disposing)surface.AutoScroll=true;};
            Active.Add(surface,cover);
            surface.Controls.Add(cover);
            cover.BringToFront();
            cover.Start();
        }finally{old?.Dispose();}
    }

    private static bool CanPaintPane(Control surface)=>
        surface.Visible && surface.IsHandleCreated && !surface.IsDisposed && !surface.Disposing &&
        surface.ClientSize.Width>=8 && surface.ClientSize.Height>=8 &&
        (long)surface.ClientSize.Width*surface.ClientSize.Height<=1_400_000;

    internal static bool CheckSettingsPaneMotion() =>
        SettingsPaneMs<=150 && SettingsPanePhase(-5)==0 && SettingsPanePhase(SettingsPaneMs)==1 &&
        Math.Abs(SettingsPanePhase(SettingsPaneMs/2.0)-.5f)<.001f &&
        Enumerable.Range(0,SettingsPaneMs).All(ms=>SettingsPanePhase(ms)<=SettingsPanePhase(ms+1));

    private static Bitmap? Capture(Control surface)
    {
        var bitmap=new Bitmap(surface.ClientSize.Width,surface.ClientSize.Height,PixelFormat.Format32bppPArgb);
        try { surface.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));return bitmap; }
        catch(Exception error) when(error is ArgumentException or InvalidOperationException or System.Runtime.InteropServices.ExternalException){
            bitmap.Dispose();return null;
        }
    }
    private static bool Changed(Bitmap from,Bitmap to)
    {
        for(int y=1;y<=5;y++)for(int x=1;x<=7;x++){
            int px=x*(from.Width-1)/8,py=y*(from.Height-1)/6;
            if(from.GetPixel(px,py).ToArgb()!=to.GetPixel(px,py).ToArgb())return true;
        }
        return false;
    }
    private sealed class BlendSurface : Control
    {
        private readonly Control _owner;
        private readonly Bitmap _old;
        private Bitmap _new;
        private readonly AnimationPulse _tick=new();
        private readonly ImageAttributes _attrs=new();
        private readonly ColorMatrix _matrix=new();
        private long _start;
        private float _progress;
        private bool _disposed;
        private readonly bool _sibling;
        internal BlendSurface(Control owner,Bitmap before,Bitmap after,Func<double,float>? transition=null,Action<float>? resize=null,bool sibling=false)
        {
            _owner=owner;_old=before;_new=after;_sibling=sibling && owner.Parent!=null;
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.Opaque,true);
            TabStop=false;
            AccessibleRole=AccessibleRole.None;
            Bounds=_sibling?owner.Bounds:owner.ClientRectangle;
            if(_sibling)_owner.LocationChanged+=Cancel;
            if(resize==null)_owner.SizeChanged+=Cancel;
            else _owner.SizeChanged+=FitPane;
            _owner.VisibleChanged+=Cancel;
            _tick.Tick+=(_,_)=>{
                var elapsed=GlassMotion.Elapsed(_start);
                _progress=transition?.Invoke(elapsed) ?? Phase(elapsed);
                resize?.Invoke(_progress);
                if(_progress>=1){Dispose();return;}
                Invalidate();
            };
        }
        internal void Attach(){
            // Do not put the cover inside the logical tab collection.
            var host=_sibling?_owner.Parent!:_owner;
            host.SuspendLayout();
            try{host.Controls.Add(this);BringToFront();}
            finally{host.ResumeLayout(false);}
        }
        internal void SetTarget(Bitmap after){_new.Dispose();_new=after;}
        internal void Start(long? epoch=null){_start=epoch??GlassMotion.Now;_tick.Start();}
        private void FitPane(object? sender,EventArgs e)=>Bounds=_owner.ClientRectangle;
        private void Cancel(object? sender,EventArgs e)=>Dispose();
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x0084){m.Result=-1;return;}  // HTTRANSPARENT
            if(m.Msg==0x0021){m.Result=3;return;}   // MA_NOACTIVATE
            base.WndProc(ref m);
        }
        protected override void OnPaintBackground(PaintEventArgs e){}
        protected override void OnPaint(PaintEventArgs e)=>Draw(e.Graphics);
        private void Draw(Graphics g)
        {
            g.DrawImageUnscaled(_old,0,0);
            if(_progress<=0)return;
            _matrix.Matrix33=_progress;
            _attrs.SetColorMatrix(_matrix);
            g.DrawImage(_new,new Rectangle(Point.Empty,_new.Size),0,0,_new.Width,_new.Height,GraphicsUnit.Pixel,_attrs);
        }
        internal Bitmap Snapshot(){
            var b=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb);
            using var g=Graphics.FromImage(b);Draw(g);return b;
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing && !_disposed){
                _disposed=true;
                Active.Remove(_owner);
                _owner.SizeChanged-=FitPane;_owner.SizeChanged-=Cancel;_owner.VisibleChanged-=Cancel;
                _owner.LocationChanged-=Cancel;
                _tick.Dispose();_attrs.Dispose();_old.Dispose();_new.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal static bool CheckTabChromeBlendForFixture(Control host){
        using var top=new Panel{Bounds=new Rectangle(2,2,80,20),BackColor=Color.Black};
        using var tabs=new Panel{Bounds=new Rectangle(2,22,80,20),BackColor=Color.Black};
        host.Controls.Add(top);host.Controls.Add(tabs);
        try{
            ChangeTabToolbar(true,()=>{},()=>false,top,tabs);
            if(PaneActive(top)||PaneActive(tabs))return false;
            // The toolbar guard must already be visible during a synchronous
            // native Back.Enabled repaint, not installed after the palette changes.
            using var back=new Button{Bounds=new Rectangle(2,2,20,16),Text="<",Enabled=false};
            top.Controls.Add(back);
            bool protectedChange=false;
            ChangeTabToolbar(true,()=>{
                top.BackColor=Color.White;tabs.BackColor=Color.White;back.Enabled=true;
                protectedChange=Active.TryGetValue(top,out var guard) && guard.Visible && guard.IsHandleCreated &&
                    guard.Parent==host && host.Controls.GetChildIndex(guard)<host.Controls.GetChildIndex(top);
                back.Update();
            },()=>true,top,tabs);
            if(!protectedChange || !Active.TryGetValue(top,out var a)||!Active.TryGetValue(tabs,out var b))return false;
            if(a.Parent!=host || b.Parent!=host || top.Controls.Count!=1 || tabs.Controls.Count!=0)return false;
            using(var first=a.Snapshot())if(first.GetPixel(60,10).ToArgb()!=Color.Black.ToArgb())return false;
            ChangeTabToolbar(true,()=>{top.BackColor=Color.Black;tabs.BackColor=Color.Black;},()=>true,top,tabs);
            return a.IsDisposed && b.IsDisposed;
        }finally{
            if(Active.TryGetValue(top,out var topCover))topCover.Dispose();
            if(Active.TryGetValue(tabs,out var tabsCover))tabsCover.Dispose();
        }
    }
    internal static bool CheckFixture() => DurationMs==500 && Phase(0)==0 && Phase(500)==1 &&
        Phase(100) is >.24f and <.30f && Phase(300) is >.84f and <.87f &&
        Enumerable.Range(0,500).All(ms=>Phase(ms)<=Phase(ms+1)) &&
        SettingsCanvas(true).ToArgb()==Color.FromArgb(232,232,232).ToArgb() &&
        SettingsCanvas(false).ToArgb()==Color.FromArgb(26,25,28).ToArgb();
}
