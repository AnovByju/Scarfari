using System.Globalization;
using System.Runtime.InteropServices;

internal sealed partial class Browser
{
    private FlowLayoutPanel? _inputRail;
    private Label? _inputState,_inputHelp,_inputFps;
    private ListBox? _inputEvents;
    private bool _inputDebugRequested;
    private readonly bool _inputDebugCheck;
    private string? _lastInputState,_lastInputColor;
    private (Tab Tab,int Generation)? _inputVideoScope;
    private nint _inputVideoRequest;
    private long _inputVideoNext,_inputVideoDeadline,_inputVideoEpoch,_inputStateNext;
    private const string InputHelpText="No text, URLs or form values recorded.";

    private void ToggleInputDiagnostics()
    {
        _inputDebugRequested=!_inputDebugRequested;
        if(_inputDebugRequested)CreateInputRail();
        else {
            _inputEvents?.Items.Clear();
            ResetInputVideo("Video FPS · hidden");
        }
        PerformLayout();
    }

    private void CreateInputRail()
    {
        if(_inputRail is not null)return;
        var close=new Button {Text="×",AccessibleName="Close Live Input panel",Width=LogicalToDeviceUnits(31),
            Height=LogicalToDeviceUnits(26),FlatStyle=FlatStyle.Flat,Margin=Padding.Empty};
        close.Click+=(_,_)=>ToggleInputDiagnostics();
        var caption=new Label {Text="Live Input",AutoSize=true,Font=new Font(Font,FontStyle.Bold),Margin=new Padding(0,4,8,2)};
        var head=new FlowLayoutPanel {AutoSize=true,WrapContents=false,Margin=Padding.Empty};
        head.Controls.Add(caption);head.Controls.Add(close);
        _inputState=new Label {AutoEllipsis=true,Margin=new Padding(0,4,0,0)};
        _inputFps=new Label {AutoEllipsis=true,AccessibleName="Web video frames per second",Margin=new Padding(0,1,0,3)};
        _inputHelp=new Label {Text=InputHelpText,AutoEllipsis=true,Margin=new Padding(0,2,0,0)};
        _inputEvents=new ListBox {IntegralHeight=false,BorderStyle=BorderStyle.None,
            AccessibleName="Recent input routing events",TabStop=false,Margin=Padding.Empty};
        _inputRail=new FlowLayoutPanel {AccessibleName="Floating Live Input debugger",AccessibleRole=AccessibleRole.Pane,
            FlowDirection=FlowDirection.TopDown,WrapContents=false,BorderStyle=BorderStyle.FixedSingle,
            Padding=new Padding(LogicalToDeviceUnits(8)),Visible=false};
        _inputRail.Controls.AddRange([head,_inputState,_inputFps,_inputEvents,_inputHelp]);
        Controls.Add(_inputRail);
        _inputRail.Disposed+=(_,_)=>InputVideoRate.Cancel(_inputVideoRequest);
        UpdateInputDebugStatus();
    }

    private int LayoutInputRail(int right,int top,int left,int height)
    {
        if(_inputRail is not {} rail)return 0;
        int P(int n)=>LogicalToDeviceUnits(n);
        bool visible=_inputDebugRequested && !_fullscreen && !_showOverview && !_overviewClosing &&
            right-left>=P(390) && height-top>=P(195);
        rail.Visible=visible;
        if(!visible){ResetInputVideo("Video FPS · hidden");return 0;}
        int width=Math.Min(P(257),right-left-P(24));
        rail.Bounds=new Rectangle(right-width-P(12),top+P(11),width,P(164));
        int inner=Math.Max(1,width-rail.Padding.Horizontal-2);
        _inputState!.Size=new Size(inner,P(19));_inputFps!.Size=new Size(inner,P(19));
        _inputEvents!.Size=new Size(inner,P(49));_inputHelp!.Size=new Size(inner,P(18));
        rail.BringToFront();
        return 0; // Overlay only: never reduce or resize the WebKit viewport.
    }

    private void ObserveDiagnosticInput(ref Message m)
    {
        if(_inputRail?.Visible!=true || _active is not {} tab || HasPrivateTab(tab))return;
        bool key=m.Msg==0x100 && m.WParam.ToInt32()==(int)Keys.Enter && (m.LParam.ToInt64()&(1L<<30))==0;
        bool click=m.Msg==0x201;
        if(!key && !click)return;
        if(key && _address.ContainsFocus){AddInputEvent("Enter → address bar");return;}
        if(tab.Window!=0 && (m.HWnd==tab.Window || IsChild(tab.Window,m.HWnd)))
            AddInputEvent(key?"Enter → WebKit webpage":"Click → WebKit webpage");
        else if(click && tab.Host.IsHandleCreated && (m.HWnd==tab.Host.Handle || IsChild(tab.Host.Handle,m.HWnd)))
            AddInputEvent("Click → page host, not WebKit");
    }

    private void AddInputEvent(string label)
    {
        if(_inputEvents is not {} items || _inputRail?.Visible!=true || HasPrivateTab(_active))return;
        items.Items.Insert(0,$"{DateTime.Now:HH:mm:ss}  {label}");
        while(items.Items.Count>8)items.Items.RemoveAt(items.Items.Count-1);
    }

    private void ResetInputVideo(string label)
    {
        if(_inputVideoRequest!=0){InputVideoRate.Cancel(_inputVideoRequest);_inputVideoRequest=0;}
        if(_inputVideoScope is not null){++_inputVideoEpoch;_inputVideoScope=null;}
        _inputVideoNext=_inputVideoDeadline=0;
        if(_inputFps is {} fps && fps.Text!=label)fps.Text=label;
    }

    private bool CanSampleInputVideo(Tab tab,int generation)=>!_closing && !IsDisposed && !Disposing &&
        _inputDebugRequested && _inputRail?.Visible==true && WindowState!=FormWindowState.Minimized &&
        !_fullscreen && !_showOverview && !_overviewClosing && ReferenceEquals(DisplayedTab,tab) &&
        !HasPrivateTab(tab) && tab.Host.Visible && !tab.RendererStopped && !tab.ShowsSharedStart &&
        tab.Page!=0 && tab.ViewGeneration==generation;

    private void PollInputVideo(Tab? tab)
    {
        if(tab is null || !CanSampleInputVideo(tab,tab.ViewGeneration)) {
            ResetInputVideo(HasPrivateTab(_active)?"Video FPS · private, paused":"Video FPS · no visible web video");
            return;
        }
        var scope=(tab,tab.ViewGeneration);
        if(_inputVideoScope!=scope) {
            ResetInputVideo("Video FPS · measuring…");
            _inputVideoScope=scope;
        }
        long now=Environment.TickCount64;
        if(_inputVideoRequest!=0) {
            if(now<_inputVideoDeadline)return;
            InputVideoRate.Cancel(_inputVideoRequest);
            _inputVideoRequest=0;
            ++_inputVideoEpoch;
        }
        if(now<_inputVideoNext)return;
        _inputVideoNext=now+2400;_inputVideoDeadline=now+2100;
        long epoch=++_inputVideoEpoch;
        _inputVideoRequest=InputVideoRate.Sample(tab.Page, value=>{
            if(epoch!=_inputVideoEpoch || !CanSampleInputVideo(tab,scope.Item2))return;
            _inputVideoRequest=0;
            if(_inputFps is {} fps && InputVideoRate.Describe(value) is var label && fps.Text!=label)fps.Text=label;
        });
    }

    private void UpdateInputDebugStatus()
    {
        if(_inputRail is not {} rail || _inputState is not {} line || _inputHelp is not {})return;
        string appearance=SystemInformation.HighContrast?"contrast":ThemeCrossfade.SettingsLight(CurrentLook.Theme)?"light":"dark";
        if(_lastInputColor!=appearance){
            _lastInputColor=appearance;
            Color canvas=appearance=="contrast"?SystemColors.Window:ThemeCrossfade.SettingsCanvas(appearance=="light");
            Color ink=appearance=="contrast"?SystemColors.WindowText:ThemeCrossfade.SettingsInk(appearance=="light");
            rail.BackColor=_inputEvents!.BackColor=canvas;
            rail.ForeColor=_inputEvents.ForeColor=ink;
        }
        var tab=_active;
        bool visible=rail.Visible && WindowState!=FormWindowState.Minimized;
        if(!visible){
            if(_inputVideoScope is not null || _inputVideoRequest!=0)
                ResetInputVideo("Video FPS · hidden");
            _inputStateNext=0;
            return;
        }
        bool isPrivate=HasPrivateTab(tab);
        if(isPrivate && _inputEvents!.Items.Count!=0)_inputEvents.Items.Clear();
        // Keep private-state transitions immediate; ordinary telemetry need not track every UI tick.
        long now=Environment.TickCount64;
        if(!isPrivate && now<_inputStateNext && _lastInputState!="Private tab · diagnostics paused") {
            PollInputVideo(DisplayedTab);
            return;
        }
        _inputStateNext=now+350;
        string state=isPrivate?"Private tab · diagnostics paused":tab?.RendererStopped==true?"WebKit page process stopped":
            tab is null || tab.ShowsSharedStart || tab.Page==0?"Start Page · no webpage":
            $"WebKit page · {Math.Clamp((int)(Kit.WKPageGetEstimatedProgress(tab.Page)*100),0,100)}% loaded";
        if(_lastInputState!=state){_lastInputState=state;line.Text=state;}
        PollInputVideo(DisplayedTab);
    }

    private void CheckInputDiagnostics()
    {
        if(!_inputDebugRequested)ToggleInputDiagnostics();
        int right=_area.Right;
        bool visible=_inputRail!.Visible && _inputRail.Left>_area.Left && _inputRail.Right<right &&
            _inputRail.Top>_area.Top && _inputRail.Height<LogicalToDeviceUnits(180) && right==ClientRectangle.Right;
        AddInputEvent("Fixture event");
        bool logs=_inputEvents!.Items.Count==1 && _inputEvents.Items[0].ToString()!.EndsWith("Fixture event");
        AddTab(false,privateTab:true);
        UpdateInputDebugStatus();
        AddInputEvent("Private fixture event");
        bool privateSafe=_inputState!.Text=="Private tab · diagnostics paused" && _inputEvents.Items.Count==0 &&
            _inputFps!.Text=="Video FPS · private, paused" && _inputVideoRequest==0 && _inputVideoScope is null;
        ToggleInputDiagnostics();
        bool closed=!_inputRail.Visible && _area.Right==right && _inputEvents.Items.Count==0;
        bool labels=InputVideoRate.Describe("presented|59.94")=="59.9 FPS · video presented" &&
            InputVideoRate.Describe("estimate|24")=="24.0 FPS · video estimated" &&
            InputVideoRate.Describe("presented|900")=="Video FPS · unavailable";
        bool ok=visible&&logs&&privateSafe&&closed&&labels;
        FinishSmoke(ok?"PASS: compact floating Live Input overlay keeps viewport width, input logging bounded, video FPS labeled, and private tabs clear logs and suspend sampling.":
            $"FAIL: floating={visible}, logs={logs}, private={privateSafe}, closed={closed}, labels={labels}",ok?0:1);
    }
}

internal static class InputVideoRate
{
    [DllImport("WebKit2.dll")] private static extern nuint WKGetTypeID(nint value);
    [DllImport("WebKit2.dll")] private static extern nuint WKStringGetTypeID();
    private static readonly Dictionary<nint,Action<string>> Pending=[];
    private static nint _serial;
    private static readonly Kit.ScriptResult Completed=(value,error,info)=>{
        if(!Pending.Remove(info,out var receive))return;
        string result="";
        try {
            if(error==0 && value!=0 && WKGetTypeID(value)==WKStringGetTypeID())result=Kit.ReadString(value,72);
        } catch(ExternalException) { }
        receive(result);
    };
    internal static nint Sample(nint page,Action<string> receive)
    {
        nint id=++_serial;
        Pending.Add(id,receive);
        nint script=Kit.WKStringCreateWithUTF8CString(Script);
        try {Kit.CallScriptWithoutUserGesture(page,script,id,Completed);return id;}
        catch(ExternalException){Pending.Remove(id);receive("");return 0;}
        finally {Kit.Release(script);}
    }
    internal static void Cancel(nint request)=>Pending.Remove(request);

    internal static string Describe(string result)
    {
        if(result=="none")return "Video FPS · no visible video";
        if(result=="paused")return "Video FPS · video paused";
        if(result=="waiting")return "Video FPS · waiting for frames";
        var fields=result.Split('|');
        if(fields.Length!=2 || fields[0] is not ("presented" or "estimate") ||
            !double.TryParse(fields[1],NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double fps) ||
            !double.IsFinite(fps) || fps<0 || fps>300)return "Video FPS · unavailable";
        return $"{fps.ToString("0.0",CultureInfo.InvariantCulture)} FPS · video {(fields[0]=="presented"?"presented":"estimated")}";
    }

    // Returns only a fixed status/method and numeric rate, never an address,
    // media metadata, page text, or a CSS selector. No persistent page listener.
    private const string Script="""
        if (document.hidden) return "none";
        // Bounded, player-agnostic scan. Evaluate geometry once and skip style resolution.
        const videos=document.getElementsByTagName("video");
        let v=null,maxArea=0,sawVisible=false;
        for(let i=0;i<Math.min(videos.length,12);++i){
          const candidate=videos[i],r=candidate.getBoundingClientRect();
          if(r.width<8||r.height<8)continue;
          const area=Math.max(0,Math.min(innerWidth,r.right)-Math.max(0,r.left))*
            Math.max(0,Math.min(innerHeight,r.bottom)-Math.max(0,r.top));
          if(area<64)continue;
          sawVisible=true;
          if(!candidate.paused&&!candidate.ended&&area>maxArea){v=candidate;maxArea=area;}
        }
        if(!v)return sawVisible?"paused":"none";
        if(v.readyState<2)return "waiting";
        const measure=(count,ms,method)=>Number.isFinite(count)&&count>=0&&ms>=300
          ? method+"|"+(1000*count/ms).toFixed(2) : "waiting";
        return await new Promise(resolve=>{
          const quality=()=>{
            try {
              const q=v.getVideoPlaybackQuality();
              const n=q.totalVideoFrames-q.droppedVideoFrames;
              return Number.isFinite(n)&&n>=0?n:null;
            }catch(e){return null;}
          };
          const started=performance.now(), initial=quality();
          let first=null,last=null,handle=0,finished=false;
          const end=()=>{
            finished=true;
            if(handle && typeof v.cancelVideoFrameCallback==="function")v.cancelVideoFrameCallback(handle);
            if(document.hidden||!v.isConnected)return resolve("none");
            if(v.paused||v.ended)return resolve("paused");
            if(first&&last&&last.t-first.t>=300 && last.n>=first.n)
              return resolve(measure(last.n-first.n,last.t-first.t,"presented"));
            const final=quality();
            resolve(initial!==null&&final!==null ? measure(final-initial,performance.now()-started,"estimate") :
              typeof v.requestVideoFrameCallback==="function"?"waiting":"unavailable");
          };
          if(typeof v.requestVideoFrameCallback==="function"&&typeof v.cancelVideoFrameCallback==="function"){
            // presentedFrames is cumulative. Two samples are enough; do not ask a busy
            // renderer to call the debug panel once on every video frame.
            handle=v.requestVideoFrameCallback((t,m)=>{
              handle=0;
              if(!finished&&Number.isFinite(m.presentedFrames))first={t,n:m.presentedFrames};
            });
            setTimeout(()=>{
              if(finished||!first)return;
              handle=v.requestVideoFrameCallback((t,m)=>{
                handle=0;
                if(!finished&&Number.isFinite(m.presentedFrames))last={t,n:m.presentedFrames};
              });
            },820);
          }
          setTimeout(end,1100);
        });
        """;
}
