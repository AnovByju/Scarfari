using System.Globalization;
using System.Runtime.InteropServices;

internal sealed partial class Browser
{
    private PrecisionTouchpadOverview? _precisionGestures;
    private long _gestureHistoryRevision;
    private long _gesturePinchAt = -1000;
    private bool? _gesturePinchRaw;
    private TouchpadOverviewMode _gesturePinchMode;
    private bool _gesturePinchLive;
    private float _gesturePinchAnchor;
    private long _gesturePinchSequence,_retiredRawPinch,_retiredPointerPinch;
    private bool? _lastPinchRoute;
    private bool _pinchDrainQueued;
    private readonly List<(TouchpadPinchFrame Frame,bool Raw)> _pinchFrames=[];
    private bool _gestureClosing;

    private void InitializePrecisionGestures()
    {
        if (_smoke is not null || _gestureClosing || !IsHandleCreated || _precisionGestures is not null) return;
        _precisionGestures=PrecisionTouchpadOverview.TryAttach(Handle,PrecisionOverviewTarget,
            QueueOverviewGesture,PreparePrecisionHistory,() => !_gestureClosing && _preferences.PrecisionPinchOverview);
        RefreshPrecisionGestureBridge();
    }

    private void RefreshPrecisionGestureBridge()
    {
        if (_gestureClosing || _precisionGestures is not { IsEnabled: true } gestures) return;
        gestures.RefreshInputRegistration();
        gestures.AttachInputChild(DisplayedTab?.Window ?? IntPtr.Zero);
        Control? surface=_showOverview ? _overview : _home.Visible ? _home : null;
        if (surface is { IsHandleCreated: true }) gestures.AttachInputChild(surface.Handle);
    }

    private void DisposePrecisionGestures()
    {
        _gestureClosing=true;
        ++_gestureHistoryRevision;
        ClearHistorySwipe();
        ClearHistoryImages();
        // Keep the delegate rooted if Windows still has a subclass installed.
        if (_precisionGestures?.Detach() == true) _precisionGestures=null;
    }

    private bool CoversGesturePoint(Control control, Point screenPoint) =>
        control.Visible && control.IsHandleCreated && control.RectangleToScreen(control.ClientRectangle).Contains(screenPoint);

    private TouchpadOverviewMode PrecisionOverviewTarget(int x, int y)
    {
        if (!_preferences.PrecisionPinchOverview || _gestureClosing || IsDisposed || !IsHandleCreated || _items.Count==0 ||
            ReaderViewIsOpen || PageFindOpen || _suggestions.Visible || !RectangleToScreen(ClientRectangle).Contains(x,y))
            return TouchpadOverviewMode.None;
        return _showOverview ? TouchpadOverviewMode.Close : TouchpadOverviewMode.Open;
    }

    private void QueueOverviewGesture(TouchpadPinchFrame frame, bool raw)
    {
        if (_gestureClosing || IsDisposed || !IsHandleCreated) return;
        // Hardware may deliver two native streams faster than composition.
        // Coalesce only updates in the same contact sequence, never releases.
        if(!frame.Finished){
            for(int i=_pinchFrames.Count-1;i>=0;i--){
                var old=_pinchFrames[i];
                if(old.Raw!=raw)continue;
                if(old.Frame.Sequence!=frame.Sequence || old.Frame.Finished)break;
                _pinchFrames[i]=(frame,raw);
                return;
            }
        }
        _pinchFrames.Add((frame,raw));
        if(_pinchDrainQueued)return;
        _pinchDrainQueued=true;
        try{BeginInvoke((Action)DrainPinchFrames);}
        catch(InvalidOperationException){_pinchDrainQueued=false;_pinchFrames.Clear();}
    }

    private void DrainPinchFrames()
    {
        _pinchDrainQueued=false;
        if(_gestureClosing || IsDisposed){_pinchFrames.Clear();return;}
        var frames=_pinchFrames.ToArray();
        _pinchFrames.Clear();
        foreach(var frame in frames)ApplyOverviewGesture(frame.Frame,frame.Raw);
    }

    private long RetiredPinch(bool raw)=>raw?_retiredRawPinch:_retiredPointerPinch;
    private void RetirePinch(bool raw,long sequence)
    {
        if(raw)_retiredRawPinch=Math.Max(_retiredRawPinch,sequence);
        else _retiredPointerPinch=Math.Max(_retiredPointerPinch,sequence);
    }
    private static float PinchPhase(float anchor,bool opening,float progress)=>
        anchor+((opening?1f:0f)-anchor)*Math.Clamp(progress,0,1);

    private void ApplyOverviewGesture(TouchpadPinchFrame frame, bool raw)
    {
        if (_gestureClosing || IsDisposed || frame.Sequence<=RetiredPinch(raw)) return;
        if (_gesturePinchRaw is null)
        {
            if (frame.Finished || !_preferences.PrecisionPinchOverview ||
                _suggestions.Visible || _items.Count==0 ||
                ReaderViewIsOpen || PageFindOpen ||
                frame.Mode != (_showOverview ? TouchpadOverviewMode.Close : TouchpadOverviewMode.Open) ||
                (_lastPinchRoute is bool prior && prior!=raw && Environment.TickCount64-_gesturePinchAt<100)) {
                RetirePinch(raw,frame.Sequence);return;
            }
            if(frame.Progress<=0)return;
            _gesturePinchRaw=raw;
            _gesturePinchSequence=frame.Sequence;
            _gesturePinchMode=frame.Mode;
            _gesturePinchAnchor=_overview.Visible?_overview.CurrentPhaseForFixture:(_showOverview?1f:0f);
            _gesturePinchLive=!_fullscreen && !SystemInformation.HighContrast && (_overview.MotionOverrideForFixture??GlassMotion.Enabled);
            if (_gesturePinchLive && frame.Mode==TouchpadOverviewMode.Open)
                SetOverview(true,focusSearch:false,interactivePinchPhase:PinchPhase(_gesturePinchAnchor,true,frame.Progress));
        }
        if (_gesturePinchRaw!=raw || _gesturePinchSequence!=frame.Sequence || _gesturePinchMode!=frame.Mode) {
            RetirePinch(raw,frame.Sequence);return;
        }
        bool opening=frame.Mode==TouchpadOverviewMode.Open;
        if (!frame.Finished && _preferences.PrecisionPinchOverview)
        {
            if (_gesturePinchLive) _overview.TrackPinch(PinchPhase(_gesturePinchAnchor,opening,frame.Progress),_active);
            return;
        }

        bool commit=frame.Finished && frame.Commit && _preferences.PrecisionPinchOverview;
        bool live=_gesturePinchLive;
        ForgetPrecisionOverviewGesture();
        if (live)
        {
            if (opening==commit) _overview.SettlePinchOpen();
            else SetOverview(false,focusSearch:false);
        }
        else if (commit)
        {
            if (_fullscreen) SetFullscreen(false);
            SetOverview(opening,focusSearch:false);
        }
        RefreshPrecisionGestureBridge();
    }

    private void ForgetPrecisionOverviewGesture()
    {
        if (_gesturePinchRaw is not bool raw) return;
        RetirePinch(raw,_gesturePinchSequence);
        _lastPinchRoute=raw;
        _gesturePinchRaw=null;
        _gesturePinchLive=false;
        _gesturePinchAt=Environment.TickCount64;
    }

    private Action<HistorySwipeFrame>? PreparePrecisionHistory(int x, int y)
    {
        if (!_preferences.PrecisionHistorySwipe || _gestureClosing || _showOverview || _overviewClosing || _suggestions.Visible || _toolbar.IsLoading ||
            ReaderViewIsOpen || PageFindOpen || _active is not { } tab || !(tab.CanGoBack || tab.CanGoForward))
            return null;

        var point=new Point(x,y);
        if (!CoversGesturePoint(_area,point) || CoversGesturePoint(_toolbar,point) ||
            CoversGesturePoint(_tabs,point) || CoversGesturePoint(_sidebar,point) ||
            CoversGesturePoint(_fullscreenEdge,point))
            return null;

        bool start=tab.ShowsSharedStart;
        var page=tab.Page;
        string url=start ? "" : PrecisionHistoryPageCheck.CommittedUrl(page);
        if (start) {
            if (!CoversGesturePoint(_home,point)) return null;
        } else if (page==IntPtr.Zero || !CoversGesturePoint(tab.Host,point) ||
            !Uri.TryCreate(url,UriKind.Absolute,out var address) || address.Scheme is not ("http" or "https"))
            return null;

        Rectangle bounds=start ? _home.RectangleToScreen(_home.ClientRectangle) : tab.Host.RectangleToScreen(tab.Host.ClientRectangle);
        if (bounds.Width<5 || bounds.Height<5) return null;
        double nx=(point.X-bounds.Left)/(double)bounds.Width, ny=(point.Y-bounds.Top)/(double)bounds.Height;
        long revision=++_gestureHistoryRevision;

        HistorySwipeFrame mostRecent=default;
        bool queued=false,probing=false;
        bool? allowed=start?true:null;
        bool Current() => _preferences.PrecisionHistorySwipe && !_gestureClosing &&
            _precisionGestures?.CanUseHistorySwipeNow==true && revision==_gestureHistoryRevision &&
            !_showOverview && !_overviewClosing && !_sidebarMotion.Enabled && !_inNativeSizeMove &&
            !_suggestions.Visible && !_toolbar.IsLoading &&
            _active==tab && tab.Page==page && tab.ShowsSharedStart==start &&
            (start || PrecisionHistoryPageCheck.CommittedUrl(page)==url);
        bool CanMove(HistorySwipeDirection direction)=>direction==HistorySwipeDirection.Back?tab.CanGoBack:
            direction==HistorySwipeDirection.Forward && tab.CanGoForward;
        async void Process(){
            queued=false;
            if(!Current()){CancelHistorySwipe(revision);return;}
            if(allowed is null){
                if(probing || (!mostRecent.Finished && mostRecent.Progress<=0))return;
                if(mostRecent.Finished && !mostRecent.Commit)return;
                probing=true;
                try{allowed=await PrecisionHistoryPageCheck.Allows(page,nx,ny);}
                catch{allowed=false;}
                probing=false;
            }
            var frame=mostRecent;
            if(allowed!=true || !Current()){CancelHistorySwipe(revision);return;}
            if(frame.Finished){
                bool commit=frame.Commit && CanMove(frame.Direction);
                SettleHistorySwipe(revision,commit,frame.Direction,Current,()=>MoveHistory(frame.Direction==HistorySwipeDirection.Forward));
            }else if(CanMove(frame.Direction) && frame.Progress>0 && GlassMotion.Enabled && !SystemInformation.HighContrast){
                TrackHistorySwipe(revision,tab,frame.Direction,frame.Progress,Current);
            }else CancelHistorySwipe(revision,animate:true);
        }
        return frame=>{
            if(_gestureClosing || IsDisposed || !IsHandleCreated)return;
            mostRecent=frame;
            if(queued || probing)return;
            queued=true;
            try{BeginInvoke((Action)Process);}
            catch(InvalidOperationException){queued=false;}
        };
    }
}

internal static class PrecisionHistoryPageCheck
{
    [DllImport("WebKit2.dll")] private static extern nuint WKGetTypeID(IntPtr value);
    [DllImport("WebKit2.dll")] private static extern nuint WKStringGetTypeID();

    [DllImport("WebKit2.dll")] private static extern IntPtr WKPageCopyCommittedURL(IntPtr page);

    internal static string CommittedUrl(IntPtr page)
    {
        if (page==IntPtr.Zero) return "";
        var url=WKPageCopyCommittedURL(page);
        if (url==IntPtr.Zero) return "";
        try { return Kit.ConsumeString(Kit.WKURLCopyString(url)); }
        finally { Kit.Release(url); }
    }

    // UI-thread-only callbacks; only a boolean decision, not DOM or gesture data, crosses back.
    private static readonly Dictionary<nint,TaskCompletionSource<bool?>> Pending=[];
    private static nint _serial;
    private static readonly Kit.ScriptResult Completed=(value,error,info) => {
        if (!Pending.Remove(info,out var completion)) return;
        try {
            string reply=error==IntPtr.Zero && value!=IntPtr.Zero && WKGetTypeID(value)==WKStringGetTypeID() ?
                Kit.ReadString(value,32) : "";
            completion.TrySetResult(reply switch { "yes"=>true, "no"=>false, _=>null });
        } catch { completion.TrySetResult(null); }
    };

    internal static async Task<bool> Allows(IntPtr page, double x, double y) =>
        await Probe(page,x,y,TimeSpan.FromMilliseconds(350)) == true;

    internal static Task<bool?> ProbeForFixture(IntPtr page,double x,double y) =>
        Probe(page,x,y,TimeSpan.FromSeconds(4));

    private static async Task<bool?> Probe(IntPtr page,double x,double y,TimeSpan timeout)
    {
        if (page==IntPtr.Zero || !double.IsFinite(x+y) || x is <0 or >=1 || y is <0 or >=1) return null;
        string js=Script.Replace("__X__",x.ToString("R",CultureInfo.InvariantCulture))
            .Replace("__Y__",y.ToString("R",CultureInfo.InvariantCulture));
        IntPtr script=Kit.WKStringCreateWithUTF8CString(js);
        if (script==IntPtr.Zero) return null;
        nint token=++_serial;
        var completion=new TaskCompletionSource<bool?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Pending.Add(token,completion);
        try { Kit.CallScriptWithoutUserGesture(page,script,token,Completed); }
        catch { Pending.Remove(token); return null; }
        finally { Kit.Release(script); }

        try { return await completion.Task.WaitAsync(timeout); }
        catch (TimeoutException) { return null; }
        finally { Pending.Remove(token); }
    }

    // Match Meridian: horizontal-scroll containers, embedded content and editable controls own their gesture.
    private const string Script="""
        if (document.visibilityState !== "visible") return "no";
        const x = innerWidth * __X__, y = innerHeight * __Y__;
        let target = document.elementFromPoint(x, y);
        if (!target) return "no";
        for (let i = 0; i < 8 && target.shadowRoot; i++) {
            const child = target.shadowRoot.elementFromPoint(x, y);
            if (!child || child === target) break;
            target = child;
        }
        let node=target;
        for (let hops = 0; node && hops < 128; hops++) {
            if (node.matches('iframe,frame,embed,object,canvas,input,textarea,select,[role="slider"]') ||
                node.isContentEditable) return "no";
            const style = getComputedStyle(node);
            if (style.overscrollBehaviorX === 'none' || style.overscrollBehaviorX === 'contain') return "no";
            if (/^(auto|scroll|overlay)$/.test(style.overflowX) &&
                node.scrollWidth > node.clientWidth + 2) return "no";
            node = node.parentElement || node.getRootNode().host;
        }
        const layout = document.scrollingElement;
        return !node && layout && layout.scrollWidth <= layout.clientWidth + 2 ? "yes" : "no";
        """;
}

internal static class PrecisionGestureFixture
{
    internal static bool Verify()
    {
        var frames=new List<TouchpadPinchFrame>();
        var tracked=new PrecisionPinchRecognizer(frames.Add);
        // A vertical pan with an uneven lift must stay a scroll.
        tracked.Update(1,2,100,0,1100,0,TouchpadOverviewMode.Open);
        tracked.Update(1,2,102,100,1095,90,TouchpadOverviewMode.None);
        tracked.Update(1,2,300,120,900,110,TouchpadOverviewMode.None);
        if(tracked.ContactCountChanged(0)!=TouchpadOverviewMode.None || frames.Count!=0)return false;
        void Replay(double left,double right) => tracked.Update(1,2,left,0,right,0,TouchpadOverviewMode.None);
        tracked.Update(1,2,100,0,1100,0,TouchpadOverviewMode.Open);
        Replay(164,1036); Replay(244,956); Replay(177,1023);
        if (frames.Count!=3 || !(frames[0].Progress < frames[1].Progress && frames[1].Progress > frames[2].Progress) ||
            frames.Any(f=>f.Finished)) return false;
        tracked.ContactCountChanged(1); tracked.ContactCountChanged(0);
        if (frames.Count!=4 || !frames[^1].Finished || frames[^1].Commit) return false;
        frames.Clear();
        tracked.Update(1,2,100,0,1100,0,TouchpadOverviewMode.Close);
        Replay(-77,1277); tracked.ContactCountChanged(1); tracked.ContactCountChanged(0);
        if (frames.Count!=2 || frames[0].Mode!=TouchpadOverviewMode.Close || !frames[^1].Finished || !frames[^1].Commit) return false;
        frames.Clear();
        tracked.Update(1,2,100,0,1100,0,TouchpadOverviewMode.Open);
        Replay(246,954); tracked.ContactCountChanged(3); tracked.ContactCountChanged(0);
        if (frames.Count!=2 || !frames[^1].Finished || frames[^1].Commit) return false;
        var pinch=new PrecisionPinchRecognizer();
        void Start(TouchpadOverviewMode mode) => pinch.Update(1,2,100,0,1100,0,mode);
        void Sample(double x1,double y1,double x2,double y2,uint id=2) =>
            pinch.Update(1,id,x1,y1,x2,y2,TouchpadOverviewMode.None);
        Start(TouchpadOverviewMode.Open); Sample(270,0,930,0);
        if (pinch.ContactCountChanged(0)!=TouchpadOverviewMode.None) return false; // 89.7%, below snap threshold
        Start(TouchpadOverviewMode.Open); Sample(277,0,923,0);
        if (pinch.ContactCountChanged(1)!=TouchpadOverviewMode.Open || pinch.ContactCountChanged(0)!=TouchpadOverviewMode.None) return false;
        Start(TouchpadOverviewMode.Close); Sample(-100,0,1300,0);
        if (pinch.ContactCountChanged(0)!=TouchpadOverviewMode.Close) return false;
        Start(TouchpadOverviewMode.Open); Sample(800,0,1600,0);
        if (pinch.ContactCountChanged(0)!=TouchpadOverviewMode.None) return false;
        Start(TouchpadOverviewMode.Open); Sample(270,0,930,0,3);
        if (pinch.ContactCountChanged(0)!=TouchpadOverviewMode.None) return false;
        Start(TouchpadOverviewMode.Open); Sample(270,0,930,0); pinch.ContactCountChanged(3);
        if (pinch.ContactCountChanged(0)!=TouchpadOverviewMode.None) return false;
        Start(TouchpadOverviewMode.Close); Sample(270,0,930,0);
        return pinch.ContactCountChanged(0)==TouchpadOverviewMode.None && PrecisionHistorySwipeRecognizer.VerifyFixture() && HistorySwipeVisual.CheckFixture();
    }
}
