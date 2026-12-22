using System.Globalization;
using System.Runtime.InteropServices;

internal sealed partial class Browser
{
    private PrecisionTouchpadOverview? _precisionGestures;
    private long _gestureHistoryRevision;
    private long _gesturePinchAt;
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
        // Keep the delegate rooted if Windows still has a subclass installed.
        if (_precisionGestures?.Detach() == true) _precisionGestures=null;
    }

    private bool CoversGesturePoint(Control control, Point screenPoint) =>
        control.Visible && control.IsHandleCreated && control.RectangleToScreen(control.ClientRectangle).Contains(screenPoint);

    private TouchpadOverviewMode PrecisionOverviewTarget(int x, int y)
    {
        if (!_preferences.PrecisionPinchOverview || _gestureClosing || IsDisposed || !IsHandleCreated || _overviewClosing || _items.Count==0 ||
            ReaderViewIsOpen || PageFindOpen || _suggestions.Visible || !RectangleToScreen(ClientRectangle).Contains(x,y))
            return TouchpadOverviewMode.None;
        // A separate WebView2 video fallback retains its native input behavior.
        if (!_showOverview && ActiveVideo is not null) return TouchpadOverviewMode.None;
        return _showOverview ? TouchpadOverviewMode.Close : TouchpadOverviewMode.Open;
    }

    private void QueueOverviewGesture(TouchpadOverviewMode mode)
    {
        if (_gestureClosing || IsDisposed || !IsHandleCreated) return;
        BeginInvoke((Action)(() => {
            if (!_preferences.PrecisionPinchOverview || _gestureClosing || IsDisposed || _overviewClosing || _suggestions.Visible || _items.Count==0 ||
                (mode==TouchpadOverviewMode.Open && _showOverview) ||
                (mode==TouchpadOverviewMode.Close && !_showOverview) || mode==TouchpadOverviewMode.None)
                return;
            long now=Environment.TickCount64;
            // A gesture may also appear as both native frames and an OS-translated pinch.
            if (now-_gesturePinchAt < 240) return;
            _gesturePinchAt=now;
            if(_fullscreen) SetFullscreen(false);
            SetOverview(!_showOverview,focusSearch:false);
            RefreshPrecisionGestureBridge();
        }));
    }

    private Action<HistorySwipeDirection>? PreparePrecisionHistory(int x, int y)
    {
        if (!_preferences.PrecisionHistorySwipe || _gestureClosing || _showOverview || _overviewClosing || _suggestions.Visible || _toolbar.IsLoading ||
            ReaderViewIsOpen || PageFindOpen || ActiveVideo is not null || _active is not { } tab || !(tab.CanGoBack || tab.CanGoForward))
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

        return direction => {
            if (_gestureClosing || IsDisposed || !IsHandleCreated) return;
            BeginInvoke((Action)(async () => {
                try {
                    long now=Environment.TickCount64;
                    bool Current() => _preferences.PrecisionHistorySwipe && !_gestureClosing && _precisionGestures?.CanUseHistorySwipeNow==true &&
                        revision==_gestureHistoryRevision && !_showOverview && !_overviewClosing && ActiveVideo is null &&
                        !_suggestions.Visible && !_toolbar.IsLoading && _active==tab && tab.Page==page &&
                        tab.ShowsSharedStart==start && (start || PrecisionHistoryPageCheck.CommittedUrl(page)==url) &&
                        (direction==HistorySwipeDirection.Back ? tab.CanGoBack : direction==HistorySwipeDirection.Forward && tab.CanGoForward);

                    if (!Current() || (!start && !await PrecisionHistoryPageCheck.Allows(page,nx,ny))) return;
                    if (Current() && Environment.TickCount64-now <= 350)
                        MoveHistory(direction==HistorySwipeDirection.Forward);
                } catch {
                    // Keep the original page and native scrolling if probing cannot complete.
                }
            }));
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
        var pinch=new PrecisionPinchRecognizer();
        void Start(TouchpadOverviewMode mode) => pinch.Update(1,2,100,0,1100,0,mode);
        void Sample(double x1,double y1,double x2,double y2,uint id=2) =>
            pinch.Update(1,id,x1,y1,x2,y2,TouchpadOverviewMode.None);
        Start(TouchpadOverviewMode.Open); Sample(270,0,930,0);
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
        return pinch.ContactCountChanged(0)==TouchpadOverviewMode.None && PrecisionHistorySwipeRecognizer.VerifyFixture();
    }
}
