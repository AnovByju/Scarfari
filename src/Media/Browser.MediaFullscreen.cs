internal sealed partial class Browser
{
    private sealed class MediaCurtain : Form
    {
        internal MediaCurtain(){
            FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=false;BackColor=Color.Black;Opacity=.01;TabStop=false;
        }
        protected override bool ShowWithoutActivation=>true;
        protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20;return p;}}
    }
    private const int MediaFadeMs=150;
    private MediaCurtain? _mediaCurtain;
    private System.Windows.Forms.Timer? _mediaCurtainTimer;
    private bool MediaCurtainAnimating=>_mediaCurtainTimer is not null;
    private bool DedicatedPlayerOpen=>_mediaSession is {VideoOnly:false,Starting:false};
    private void StopMediaCurtainTimer(){_mediaCurtainTimer?.Stop();_mediaCurtainTimer?.Dispose();_mediaCurtainTimer=null;}
    private void CancelMediaCurtain(){
        StopMediaCurtainTimer();
        if(_mediaCurtain is {} curtain){_mediaCurtain=null;curtain.Close();curtain.Dispose();}
    }
    private void AnimateMediaCurtain(double from,double to,Action done){
        StopMediaCurtainTimer();
        if(!GlassMotion.Enabled){if(_mediaCurtain is {} direct)direct.Opacity=to;done();return;}
        long began=GlassMotion.Now;
        _mediaCurtainTimer=new(){Interval=15};
        _mediaCurtainTimer.Tick+=(_,_)=>{
            if(_closing||IsDisposed){CancelMediaCurtain();return;}
            float t=GlassMotion.Progress(began,MediaFadeMs);
            if(_mediaCurtain is {} curtain&&!curtain.IsDisposed)curtain.Opacity=Math.Clamp(from+(to-from)*GlassMotion.EaseInOut(t),0,1);
            if(t>=1){StopMediaCurtainTimer();done();}
        };
        _mediaCurtainTimer.Start();
    }
    private void CoverMediaCurtain(Action atBlack){
        CancelMediaCurtain();
        if(_closing||IsDisposed)return;
        if(GlassMotion.Enabled&&!Program.IsAutomatedFixture&&IsHandleCreated&&Visible&&WindowState!=FormWindowState.Minimized&&
            (WindowChrome.IsForeground(Handle)||ActiveForm==this)){
            try{_mediaCurtain=new MediaCurtain{Bounds=WindowChrome.OuterBounds(Handle)};_mediaCurtain.Show(this);}
            catch{CancelMediaCurtain();}
        }
        AnimateMediaCurtain(0,1,atBlack);
    }
    private void RevealMediaCurtain(Action? after=null){
        if(_mediaCurtain is {} curtain&&!curtain.IsDisposed&&IsHandleCreated){curtain.Bounds=WindowChrome.OuterBounds(Handle);curtain.Opacity=1;}
        AnimateMediaCurtain(1,0,()=>{CancelMediaCurtain();after?.Invoke();});
    }
    private void EnterDedicatedFullscreen(MediaSession s){
        if(!ReferenceEquals(_mediaSession,s)||!MediaCurrent(s)||s.Tab!=_active){CancelMediaCurtain();return;}
        s.OwnsFullscreen=!_fullscreen;
        if(s.OwnsFullscreen)SetFullscreen(true);
        ApplyFullscreenChrome(false);
        if(!_fullscreen){EndMediaPresentation();return;}
        FocusPage();
        RevealMediaCurtain();
    }
    private void RequestEndMediaPresentation(Action? after=null){
        if(_mediaSession is not {} s){after?.Invoke();return;}
        if(s.VideoOnly||s.Starting||_closing||IsDisposed){EndMediaPresentation();after?.Invoke();return;}
        if(s.Ending)return;s.Ending=true;
        CoverMediaCurtain(()=>{
            if(!ReferenceEquals(_mediaSession,s)){CancelMediaCurtain();return;}
            EndMediaPresentation(true,keepCurtain:true);
            RevealMediaCurtain(after);
        });
    }
}
