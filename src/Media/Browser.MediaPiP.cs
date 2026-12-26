using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

// Origin-clean, opt-in live video surface. The source page keeps its WebKit
// view and decoder, and the media element remains owned by its website.
// No URL extraction, stream downloading, disk writes, or second playback.
internal static partial class PageMediaPresentation
{
    internal static string StartPip(string token)=>Choose+StyleSupport+$$$"""
        const v=choose();if(!v)return 'no-video';
        const key={{{JsonSerializer.Serialize(token)}}},marker='data-scarfari-video-focus';
        if(v.hasAttribute(marker))return 'unavailable';
        const canvas=document.createElement('canvas');
        const ctx=canvas.getContext('2d',{willReadFrequently:true});
        if(!ctx||!v.videoWidth||!v.videoHeight)return 'unavailable';
        canvas.width=2;canvas.height=2;
        try{ctx.drawImage(v,0,0,2,2);ctx.getImageData(0,0,2,2);}catch(_){return 'frame-access-unavailable';}
        let css='';
        css='video['+marker+'="'+key+'"]{filter:brightness(0)!important;background:#000!important;}';
        const placeholder=document.createElement('div');
        placeholder.setAttribute('data-scarfari-pip-placeholder',key);
        placeholder.style.cssText='position:fixed!important;z-index:2147483647!important;pointer-events:none!important;background:#000!important;color:white!important;display:flex!important;align-items:center!important;justify-content:center!important;font:500 13px system-ui,sans-serif!important;text-align:center!important;box-sizing:border-box!important;overflow:hidden!important;';
        const shadow=placeholder.attachShadow({mode:'closed'});
        shadow.innerHTML='<style>:host{color:#eee}.message{display:flex;flex-direction:column;align-items:center;justify-content:center;gap:12px;font:500 13px system-ui,sans-serif;color:#b9b9bc}.message svg{width:52px;height:42px;opacity:.8}</style><div class="message"><svg viewBox="0 0 52 42" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round" aria-hidden="true"><rect x="2" y="2" width="38" height="27" rx="2"/><rect x="26" y="22" width="24" height="18" rx="2" fill="#000"/></svg><span>This video is playing in Picture in Picture.</span></div>';
        function place(){const r=v.getBoundingClientRect();const left=Math.max(0,r.left),top=Math.max(0,r.top),right=Math.min(innerWidth,r.right),bottom=Math.min(innerHeight,r.bottom);placeholder.style.setProperty('left',left+'px','important');placeholder.style.setProperty('top',top+'px','important');placeholder.style.setProperty('width',Math.max(0,right-left)+'px','important');placeholder.style.setProperty('height',Math.max(0,bottom-top)+'px','important');}
        let removeStyle=()=>{};const state={video:v,marker,key,canvas,ctx,lastTime:-1,place};
        state.restore=()=>{if(v.getAttribute(marker)===key)v.removeAttribute(marker);removeStyle();placeholder.remove();window.removeEventListener('scroll',place,true);window.removeEventListener('resize',place);delete window[key];};
        try{v.setAttribute(marker,key);removeStyle=installStyle(css);document.documentElement.append(placeholder);window[key]=state;window.addEventListener('scroll',place,true);window.addEventListener('resize',place);place();return 'ready';}
        catch(_){state.restore();return 'unavailable';}
        """;
    internal static string PipFrame(string token)=>$$$"""
        const s=window[{{{JsonSerializer.Serialize(token)}}}],v=s?.video;
        if(!(v instanceof HTMLVideoElement)||!v.isConnected||v.ownerDocument!==document||v.mediaKeys||v.disablePictureInPicture||v.hasAttribute('disablepictureinpicture')||document.fullscreenElement||document.webkitFullscreenElement||v.getAttribute(s.marker)!==s.key)return 'lost';
        s.place();
        const status=v.paused||v.ended?'paused':'playing';
        if(v.readyState<2||!v.videoWidth||!v.videoHeight||s.lastTime===v.currentTime)return 'same|'+status;
        const scale=Math.min(1,480/v.videoWidth,270/v.videoHeight),w=Math.max(1,Math.round(v.videoWidth*scale)),h=Math.max(1,Math.round(v.videoHeight*scale));
        try{
          if(s.canvas.width!==w||s.canvas.height!==h){s.canvas.width=w;s.canvas.height=h;}
          s.ctx.drawImage(v,0,0,w,h);
          const data=s.ctx.getImageData(0,0,w,h).data;
          for(let i=0;i<data.length;i+=4){const r=data[i];data[i]=data[i+2];data[i+2]=r;data[i+3]=255;}
          let bytes='';for(let i=0;i<data.length;i+=8192)bytes+=String.fromCharCode.apply(null,data.subarray(i,i+8192));
          s.lastTime=v.currentTime;
          return status+'|'+w+'|'+h+'|'+btoa(bytes);
        }catch(_){return 'lost';}
        """;
    internal static string PipCommand(string token,string command)=>$$$"""
        const s=window[{{{JsonSerializer.Serialize(token)}}}],v=s?.video;if(!(v instanceof HTMLVideoElement)||!v.isConnected||v.ownerDocument!==document||v.mediaKeys)return 'lost';
        switch({{{JsonSerializer.Serialize(command)}}}){case 'toggle':if(v.paused)await v.play().catch(()=>{});else v.pause();break;case 'back':v.currentTime=Math.max(0,v.currentTime-10);break;case 'forward':if(Number.isFinite(v.duration))v.currentTime=Math.min(v.duration,v.currentTime+10);break;case 'mute':v.muted=!v.muted;break;}
        return v.paused?'paused':'playing';
        """;
}

internal sealed class MediaFloatingWindow : Form
{
    private Bitmap? _frame;private double _videoAspect=16d/9d;private bool _aspectKnown;
    private byte[]? _frameBytes;
    private readonly PipGlyph _closeButton,_returnButton,_playButton,_backButton,_forwardButton;
    private readonly PipGlyph[] _buttons;
    private readonly System.Windows.Forms.Timer _hoverTimer=new(){Interval=80};
    private readonly Action<string> _command;
    private readonly ToolTip _tips=new(){InitialDelay=500};
    private bool _hover,_keyboardMode;private readonly Action _close;
    internal int FrameCount{get;private set;}
    internal uint FrameSignature{get;private set;}
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams {get{var cp=base.CreateParams;cp.Style|=0x00040000|0x00080000;cp.ExStyle|=0x80;return cp;}}
    internal void ClickReturnForFixture()=>_returnButton.PerformClick();
    internal void ClickCloseForFixture()=>_closeButton.PerformClick();
    internal void ClickPlayForFixture()=>_playButton.PerformClick();
    internal bool CheckDesignForFixture()=>FormBorderStyle==FormBorderStyle.None&&!ShowInTaskbar&&
        HitFor(new Point(ClientSize.Width/2,ClientSize.Height/4))==2&&HitFor(new Point(2,ClientSize.Height/2))==10&&
        HitFor(new Point(_playButton.Left+_playButton.Width/2,_playButton.Top+_playButton.Height/2))==1&&
        WindowChrome.CheckCornerMask(Handle,RectangleToScreen(ClientRectangle),true)&&ControlsFitForFixture();
    internal MediaFloatingWindow(Action closing,Action returning,Action<string> command){
        _command=command;_close=closing;Text="Scarfari · Picture in Picture";FormBorderStyle=FormBorderStyle.None;
        TopMost=true;ShowInTaskbar=false;MinimizeBox=false;MaximizeBox=false;DoubleBuffered=true;
        BackColor=Color.Black;ForeColor=Color.White;Size=new Size(432,243);MinimumSize=new Size(240,135);
        SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.ResizeRedraw,true);
        PipGlyph Make(string glyph,string title,Action action){
            var b=new PipGlyph(glyph,title);b.Click+=(_,_)=>action();b.KeyDown+=(_,_)=>_keyboardMode=true;b.MouseDown+=(_,_)=>_keyboardMode=false;_tips.SetToolTip(b,title);Controls.Add(b);return b;
        }
        _closeButton=Make("close","Close Picture in Picture",closing);
        _returnButton=Make("return","Return to website player",returning);
        _playButton=Make("pause","Play or pause",()=>_command("toggle"));
        _backButton=Make("back","Back ten seconds",()=>_command("back"));
        _forwardButton=Make("forward","Forward ten seconds",()=>_command("forward"));
        _buttons=[_closeButton,_returnButton,_backButton,_playButton,_forwardButton];
        LayoutControls();SetHover(Program.IsAutomatedFixture);
        _hoverTimer.Tick+=(_,_)=>{bool inside=ClientRectangle.Contains(PointToClient(Cursor.Position));SetHover(Program.IsAutomatedFixture||inside||(_keyboardMode&&_buttons.Any(b=>b.Focused)));};
        _hoverTimer.Start();
    }
    private void SetHover(bool value){
        if(_hover==value)return;
        _hover=value;LayoutControls();Invalidate();
    }
    private void LayoutControls(){
        if(_buttons is null)return;
        int w=ClientSize.Width,h=ClientSize.Height;
        int pad=Math.Clamp(Math.Min(w,h)/14,LogicalToDeviceUnits(7),LogicalToDeviceUnits(12));
        int corner=Math.Min(LogicalToDeviceUnits(34),Math.Max(20,h/4));
        int play=Math.Min(LogicalToDeviceUnits(50),Math.Max(26,Math.Min(h/3,w/3)));
        int gap=Math.Clamp(w/38,LogicalToDeviceUnits(5),LogicalToDeviceUnits(12));
        int skip=Math.Min(LogicalToDeviceUnits(40),Math.Min(Math.Max(24,h/4),Math.Max(24,(w-play-2*gap-2*pad)/2)));
        int x=w/2,y=h/2;
        _closeButton.SetBounds(pad,pad,corner,corner);
        _returnButton.SetBounds(Math.Max(pad,w-pad-corner),pad,corner,corner);
        _playButton.SetBounds(x-play/2,y-play/2,play,play);
        _backButton.SetBounds(_playButton.Left-gap-skip,y-skip/2,skip,skip);
        _forwardButton.SetBounds(_playButton.Right+gap,y-skip/2,skip,skip);
        bool room=_backButton.Left>=pad&&_forwardButton.Right<=w-pad&&y-play/2>=pad+corner+4;
        _closeButton.Visible=_returnButton.Visible=_playButton.Visible=_hover;
        _backButton.Visible=_forwardButton.Visible=_hover&&room;
    }
    [StructLayout(LayoutKind.Sequential)] private struct SizingRect{public int Left,Top,Right,Bottom;}
    private Size RatioSize(double width,Rectangle work){
        double minWidth=Math.Min(LogicalToDeviceUnits(240),Math.Max(LogicalToDeviceUnits(130),_videoAspect*LogicalToDeviceUnits(90)));
        double maxWidth=Math.Max(1,Math.Min(work.Width,work.Height*_videoAspect));
        int w=Math.Max(1,(int)Math.Round(Math.Clamp(width,Math.Min(minWidth,maxWidth),maxWidth)));
        return new Size(w,Math.Max(1,(int)Math.Round(w/_videoAspect)));
    }
    private void FitVideo(int w,int h){
        double aspect=(double)w/h;
        if(!double.IsFinite(aspect)||aspect<=0)return;
        if(_aspectKnown&&Math.Abs(aspect-_videoAspect)/_videoAspect<.012)return;
        bool first=!_aspectKnown;_aspectKnown=true;_videoAspect=aspect;
        var old=Bounds;var work=Screen.FromRectangle(old).WorkingArea;
        double target=first?Math.Min(LogicalToDeviceUnits(432),LogicalToDeviceUnits(432)*aspect):Math.Min(old.Width,old.Height*aspect);
        var size=RatioSize(target,work);
        MinimumSize=new Size(1,1);
        int left=old.Right-size.Width,top=old.Bottom-size.Height;
        if(!Program.IsAutomatedFixture){
            if(old.Left+old.Width/2<work.Left+work.Width/2)left=old.Left;
            if(old.Top+old.Height/2<work.Top+work.Height/2)top=old.Top;
            left=Math.Clamp(left,work.Left,Math.Max(work.Left,work.Right-size.Width));
            top=Math.Clamp(top,work.Top,Math.Max(work.Top,work.Bottom-size.Height));
        }else{left=old.Left;top=old.Top;}
        SetBounds(left,top,size.Width,size.Height);
    }
    private void AdjustSizing(nint address,int edge){
        if(!_aspectKnown||address==0||edge is <1 or >8)return;
        var rect=Marshal.PtrToStructure<SizingRect>(address);
        int width=Math.Max(1,rect.Right-rect.Left),height=Math.Max(1,rect.Bottom-rect.Top);
        double candidate=edge is 3 or 6?height*_videoAspect:width;
        if(edge is 4 or 5 or 7 or 8)candidate=Math.Abs(width-Width)>=Math.Abs(height-Height)*_videoAspect?width:height*_videoAspect;
        var size=RatioSize(candidate,Screen.FromHandle(Handle).WorkingArea);
        if(edge is 1 or 4 or 7)rect.Left=rect.Right-size.Width;else rect.Right=rect.Left+size.Width;
        if(edge is 3 or 4 or 5)rect.Top=rect.Bottom-size.Height;else rect.Bottom=rect.Top+size.Height;
        Marshal.StructureToPtr(rect,address,false);
    }
    internal bool AspectMatchesFrameForFixture()=>_frame is {} f&&Math.Abs(ClientSize.Width/(double)Math.Max(1,ClientSize.Height)-f.Width/(double)f.Height)<.035;
    private bool ControlsFitForFixture(){
        var visible=_buttons.Where(b=>b.Visible).ToArray();
        return visible.All(b=>ClientRectangle.Contains(b.Bounds))&&visible.All(b=>visible.All(other=>ReferenceEquals(other,b)||!b.Bounds.IntersectsWith(other.Bounds)))&&
            (!_backButton.Visible||(_backButton.Left+_backButton.Width/2<_playButton.Left&&_forwardButton.Left>_playButton.Right&&Math.Abs((_backButton.Top+_backButton.Height/2)-(_playButton.Top+_playButton.Height/2))<=1&&Math.Abs((_forwardButton.Top+_forwardButton.Height/2)-(_playButton.Top+_playButton.Height/2))<=1));
    }
    internal bool CheckWideAspectForFixture(){
        var old=Bounds;double oldRatio=_videoAspect;bool oldKnown=_aspectKnown;
        FitVideo(480,205);bool wide=Math.Abs(ClientSize.Width/(double)ClientSize.Height-480d/205)<.035&&ControlsFitForFixture();
        FitVideo(152,270);bool portrait=Math.Abs(ClientSize.Width/(double)ClientSize.Height-152d/270)<.035&&ControlsFitForFixture();
        _videoAspect=oldRatio;_aspectKnown=oldKnown;Bounds=old;
        return wide&&portrait;
    }
    protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);WindowChrome.RefreshClientFrame(Handle);WindowChrome.SetCorners(Handle,true);ApplyShape();}
    private void ApplyShape(){if(IsHandleCreated&&Width>=40&&Height>=40)WindowChrome.ApplyCornerMask(Handle,Size,LogicalToDeviceUnits(12),true);}
    protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);LayoutControls();ApplyShape();Invalidate();}
    protected override void SetClientSizeCore(int x,int y){if(IsHandleCreated){SetBounds(Left,Top,x,y,BoundsSpecified.Size);return;}base.SetClientSizeCore(x,y);}
    private int HitFor(Point p){
        if(_buttons is not null&&_hover&&_buttons.Any(b=>b.Visible&&b.Bounds.Contains(p)))return 1;
        int edge=WindowChrome.ResizeHit(p,ClientSize,Math.Max(5,LogicalToDeviceUnits(6)),LogicalToDeviceUnits(12));
        return edge!=0?edge:ClientRectangle.Contains(p)?2:0;
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x0214){AdjustSizing(m.LParam,(int)m.WParam);m.Result=1;return;}
        if(m.Msg==WindowChrome.CalculateClientMessage||m.Msg==WindowChrome.NonClientPaintMessage){m.Result=0;return;}
        if(m.Msg==WindowChrome.HitTestMessage){m.Result=(nint)HitFor(PointToClient(WindowChrome.ScreenPoint(m.LParam)));return;}
        if(m.Msg==WindowChrome.CaptionDoubleClickMessage&&m.WParam==2){_command("toggle");m.Result=0;return;}
        base.WndProc(ref m);
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData){if(keyData==Keys.Escape){_close();return true;}if(keyData==Keys.Space&&ActiveControl is not Button){_command("toggle");return true;}return base.ProcessCmdKey(ref msg,keyData);}
    protected override void OnPaint(PaintEventArgs e){
        e.Graphics.Clear(Color.Black);
        if(_frame is {} frame){
            float scale=Math.Min(ClientSize.Width/(float)frame.Width,ClientSize.Height/(float)frame.Height);
            int w=(int)Math.Round(frame.Width*scale),h=(int)Math.Round(frame.Height*scale);
            e.Graphics.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
            e.Graphics.DrawImage(frame,new Rectangle((ClientSize.Width-w)/2,(ClientSize.Height-h)/2,w,h));
        }
        if(_hover){
            using var shade=new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0,0,Math.Max(1,ClientSize.Width),Math.Max(1,ClientSize.Height)),Color.FromArgb(56,0,0,0),Color.FromArgb(14,0,0,0),90f);
            e.Graphics.FillRectangle(shade,ClientRectangle);
        }
        using var edge=new Pen(Color.FromArgb(74,255,255,255),1);
        if(ClientSize.Width>2&&ClientSize.Height>2)e.Graphics.DrawRectangle(edge,0,0,ClientSize.Width-1,ClientSize.Height-1);
    }
    private void PaintGlyphBackdrop(Graphics g,Rectangle button){
        if(_frame is not {} f){g.Clear(Color.FromArgb(25,25,28));return;}
        float scale=Math.Min(ClientSize.Width/(float)f.Width,ClientSize.Height/(float)f.Height);
        if(scale<=0)return;
        float left=(ClientSize.Width-f.Width*scale)/2,top=(ClientSize.Height-f.Height*scale)/2;
        var src=new RectangleF((button.X-left)/scale,(button.Y-top)/scale,button.Width/scale,button.Height/scale);
        g.Clear(Color.Black);g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.Low;
        g.DrawImage(f,new Rectangle(0,0,button.Width,button.Height),src,GraphicsUnit.Pixel);
        using var shade=new SolidBrush(Color.FromArgb(69,8,8,10));g.FillRectangle(shade,0,0,button.Width,button.Height);
    }
    internal void SetPlaying(bool playing)=>_playButton.SetGlyph(playing?"pause":"play");
    internal bool ShowFrame(int w,int h,string encoded){
        if(w<1||h<1||w>480||h>270||encoded.Length>((w*h*4+2)/3)*4)return false;
        if(_frameBytes?.Length!=w*h*4)_frameBytes=new byte[w*h*4];
        if(!Convert.TryFromBase64String(encoded,_frameBytes,out int written)||written!=_frameBytes.Length)return false;
        if(_frame is null||_frame.Width!=w||_frame.Height!=h){_frame?.Dispose();_frame=new Bitmap(w,h,PixelFormat.Format32bppArgb);}
        try{
            var bits=_frame.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
            try{for(int row=0;row<h;row++)Marshal.Copy(_frameBytes,row*w*4,bits.Scan0+row*bits.Stride,w*4);}finally{_frame.UnlockBits(bits);}
            uint sig=2166136261;for(int i=0;i<_frameBytes.Length;i+=113)sig=unchecked((sig^_frameBytes[i])*16777619);
            FrameSignature=sig;FrameCount++;FitVideo(w,h);Invalidate();if(_hover)foreach(var b in _buttons)if(b.Visible)b.Invalidate();return true;
        }catch{return false;}
    }
    protected override void Dispose(bool disposing){
        if(disposing){_hoverTimer.Stop();_hoverTimer.Dispose();_tips.Dispose();_frame?.Dispose();_frame=null;_frameBytes=null;}
        base.Dispose(disposing);
    }
    private sealed class PipGlyph:Button{
        private string _glyph;private bool _hovered;
        internal PipGlyph(string glyph,string title){
            _glyph=glyph;AccessibleName=title;AccessibleRole=AccessibleRole.PushButton;
            FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;TabStop=true;BackColor=Color.FromArgb(32,32,34);ForeColor=Color.White;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            MouseEnter+=(_,_)=>{_hovered=true;Invalidate();};MouseLeave+=(_,_)=>{_hovered=false;Invalidate();};
        }
        internal void SetGlyph(string glyph){if(_glyph!=glyph){_glyph=glyph;Invalidate();}}
        protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);using var path=new System.Drawing.Drawing2D.GraphicsPath();if(Width>0&&Height>0){path.AddEllipse(0,0,Width,Height);var old=Region;Region=new Region(path);old?.Dispose();}}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            if(Parent is MediaFloatingWindow owner)owner.PaintGlyphBackdrop(g,Bounds);
            var bounds=new RectangleF(1,1,Width-3,Height-3);
            using var shape=new System.Drawing.Drawing2D.GraphicsPath();shape.AddEllipse(bounds);
            var palette=LiquidMaterial.NeutralStartPalette(ChromePalette.Default);
            using var fill=LiquidMaterial.StartGlassFace(bounds,palette,hovered:_hovered);
            g.FillPath(fill,shape);
            using(var tint=new System.Drawing.Drawing2D.LinearGradientBrush(bounds,Color.FromArgb(_hovered?48:25,255,255,255),Color.FromArgb(26,0,0,0),90f))g.FillPath(tint,shape);
            LiquidMaterial.Rim(g,shape,bounds,palette,neutral:true);
            using(var edge=new Pen(Color.FromArgb(46,255,255,255),1f))g.DrawPath(edge,shape);
            g.TranslateTransform(Width/2f,Height/2f);float z=Math.Min(Width,Height)/32f;g.ScaleTransform(z,z);
            using var p=new Pen(Color.White,1.7f){StartCap=System.Drawing.Drawing2D.LineCap.Round,EndCap=System.Drawing.Drawing2D.LineCap.Round,LineJoin=System.Drawing.Drawing2D.LineJoin.Round};
            using var white=new SolidBrush(Color.White);
            switch(_glyph){
                case "close":g.DrawLine(p,-4.5f,-4.5f,4.5f,4.5f);g.DrawLine(p,4.5f,-4.5f,-4.5f,4.5f);break;
                case "return":
                    g.DrawRectangle(p,-8,-6,16,12);
                    g.DrawLines(p,[new PointF(3,3),new PointF(-3,-3),new PointF(-3,2)]);
                    g.DrawLine(p,-3,-3,2,-3);break;
                case "pause":g.FillRectangle(white,-5,-6,3.5f,12);g.FillRectangle(white,1.5f,-6,3.5f,12);break;
                case "play":g.FillPolygon(white,[new PointF(-4,-7),new PointF(7,0),new PointF(-4,7)]);break;
                default:
                    bool back=_glyph=="back";
                    if(back)g.ScaleTransform(-1,1);
                    g.DrawArc(p,-8,-8,16,16,-90,299);
                    g.DrawLines(p,[new PointF(-.5f,-11),new PointF(4,-8),new PointF(-.5f,-5)]);
                    if(back)g.ScaleTransform(-1,1);
                    using(var font=new Font("Segoe UI",8f,FontStyle.Bold,GraphicsUnit.Pixel))
                    using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
                        g.DrawString("10",font,white,new RectangleF(-8,-6,16,14),format);
                    break;
            }
            if(Focused&&Parent is MediaFloatingWindow focusOwner&&focusOwner._keyboardMode){g.ResetTransform();using var f=new Pen(Color.FromArgb(220,134,195,255),2);g.DrawEllipse(f,1,1,Width-3,Height-3);}
        }
    }
}
internal sealed partial class Browser
{
    private System.Windows.Forms.Timer? _pipTimer;
    private nint _pipRequest;
    private long _pipDeadline;
    private void StartPipFrames(MediaSession s){
        StopPipFrames();
        _pipTimer=new(){Interval=67};
        _pipTimer.Tick+=(_,_)=>FetchPipFrame(s);
        _pipTimer.Start();FetchPipFrame(s);
    }
    private void StopPipFrames(){
        _pipTimer?.Stop();_pipTimer?.Dispose();_pipTimer=null;
        PageMediaPresentation.Cancel(_pipRequest);_pipRequest=0;
    }
    private void FetchPipFrame(MediaSession s){
        if(!ReferenceEquals(_mediaSession,s)||!MediaCurrent(s)||s.Window is not {} window||window.IsDisposed){if(ReferenceEquals(_mediaSession,s))EndMediaPresentation();return;}
        if(_pipRequest!=0){if(Environment.TickCount64>=_pipDeadline)EndMediaPresentation();return;}
        _pipDeadline=Environment.TickCount64+4000;
        try{_pipRequest=PageMediaPresentation.Run(s.Page,PageMediaPresentation.PipFrame(s.Token),raw=>{
            _pipRequest=0;
            if(!ReferenceEquals(_mediaSession,s)||!MediaCurrent(s)||window.IsDisposed)return;
            var parts=raw.Split('|',4);
            if(parts.Length==2&&parts[0]=="same"){window.SetPlaying(parts[1]=="playing");return;}
            if(parts.Length!=4||(parts[0]!="playing"&&parts[0]!="paused")||!int.TryParse(parts[1],out int w)||!int.TryParse(parts[2],out int h)||!window.ShowFrame(w,h,parts[3])){EndMediaPresentation();return;}
            window.SetPlaying(parts[0]=="playing");
        },2200000);}catch{EndMediaPresentation();}
    }
    private void SendPipCommand(MediaSession s,string command){
        if(!ReferenceEquals(_mediaSession,s)||!MediaCurrent(s)||s.Window is null)return;
        try{PageMediaPresentation.RunDetached(s.Page,PageMediaPresentation.PipCommand(s.Token,command));}catch{EndMediaPresentation();}
    }
}
