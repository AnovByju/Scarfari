using System.Runtime.InteropServices;

internal sealed partial class SearchCompatibility : IDisposable
{
    private readonly IntPtr _page;
    private readonly string _searchAgent;
    private readonly Func<Uri, bool>? _testOrigin;
    private bool _applied;
    private readonly bool _nativeUserAgent;
    internal string? LastFailure { get; private set; }
    internal uint? TerminationReason { get; private set; }
    internal long DocumentCommitEpoch { get; private set; }
    private long _loadingSince;
    internal bool InitialLoadPending => _loadingSince != 0 && Environment.TickCount64-_loadingSince < 4000;
    internal void BeginPageLoad() => _loadingSince=Environment.TickCount64;
    internal void EndPageLoad() => _loadingSince=0;
    internal void ResetFailure() { LastFailure = null; TerminationReason = null; }
    private readonly Func<string,bool>? _routeVideo;
    private readonly Func<string,bool>? _routeMiddle;

    internal SearchCompatibility(IntPtr page, Func<Uri, bool>? testOrigin = null, Func<string,bool>? routeVideo = null, bool nativeUserAgent = false, Func<string,bool>? routeMiddle = null)
    {
        _page = page;
        _testOrigin = testOrigin;
        _nativeUserAgent = nativeUserAgent;
        _routeVideo = routeVideo;
        _routeMiddle = routeMiddle;
        _searchAgent = Kit.ConsumeString(Kit.WKPageCopyUserAgent(page)) + " Safari/605.1.15 Scarfari/0.1";
        // WKPageNavigationClientV1 adds the reason-bearing web process callback.
        var client = new NavigationClient {
            Version = 1,
            Terminated = Marshal.GetFunctionPointerForDelegate(s_terminated),
            Action = Marshal.GetFunctionPointerForDelegate(s_action),
            Response = Marshal.GetFunctionPointerForDelegate(s_response),
            Commit = Marshal.GetFunctionPointerForDelegate(s_commit),
            Start = Marshal.GetFunctionPointerForDelegate(s_started),
            Finish = Marshal.GetFunctionPointerForDelegate(s_finished),
            FailProvisional = Marshal.GetFunctionPointerForDelegate(s_fail),
            Fail = Marshal.GetFunctionPointerForDelegate(s_fail)
        };
        _self = GCHandle.Alloc(this);
        client.Context = GCHandle.ToIntPtr(_self);
        WKPageSetPageNavigationClient(page, ref client);
    }

    internal static bool MatchesSearch(Uri url) =>
        url.IsAbsoluteUri && url.Scheme == "https" && url.IsDefaultPort &&
        string.IsNullOrEmpty(url.UserInfo) && url.IdnHost == "www.google.com" &&
        url.AbsolutePath is "/" or "/search";

    private void Apply(bool enable)
    {
        if (_applied == enable) return;
        var ua = Kit.WKStringCreateWithUTF8CString(enable ? _searchAgent : "");
        try { WKPageSetCustomUserAgent(_page, ua); _applied = enable; }
        finally { Kit.Release(ua); }
    }

    private bool NavigationAction(IntPtr action)
    {
        var frame = WKNavigationActionCopyTargetFrameInfo(action);
        try { if (frame == IntPtr.Zero || !WKFrameInfoGetIsMainFrame(frame)) return false; }
        finally { Kit.Release(frame); }
        var request = WKNavigationActionCopyRequest(action);
        try {
            if (request == IntPtr.Zero) { Apply(false); return false; }
            var url = WKURLRequestCopyURL(request);
            try {
                bool webUrl = url != IntPtr.Zero &&
                    Uri.TryCreate(Kit.ConsumeString(Kit.WKURLCopyString(url)), UriKind.Absolute, out var parsed) &&
                    parsed.Scheme is "https" or "http";
                if (webUrl && _routeVideo is not null &&
                    Kit.ConsumeString(WKURLRequestCopyHTTPMethod(request)) == "GET" &&
                    !WKNavigationActionShouldPerformDownload(action) &&
                    _routeVideo(Kit.ConsumeString(Kit.WKURLCopyString(url)))) return true;
                Apply(!_nativeUserAgent && webUrl &&
                    Kit.ConsumeString(WKURLRequestCopyHTTPMethod(request)) == "GET" &&
                    !WKNavigationActionShouldPerformDownload(action) &&
                    Uri.TryCreate(Kit.ConsumeString(Kit.WKURLCopyString(url)), UriKind.Absolute, out var target) &&
                    (MatchesSearch(target) || (_testOrigin?.Invoke(target) ?? false)));
                return false;
            } finally { Kit.Release(url); }
        } finally { Kit.Release(request); }
    }

    private bool TryRouteMiddleLink(nint action)
    {
        // Native link click enum is zero. Other gestures, scripts, redirects,
        // form submissions and explicit downloads retain normal WebKit policy.
        if(_routeMiddle is null || WKNavigationActionGetNavigationType(action)!=0 ||
            !WKNavigationActionHasUnconsumedUserGesture(action) || WKNavigationActionShouldPerformDownload(action))return false;
        nint frame=0,request=0,url=0;
        try {
            frame=WKNavigationActionCopyTargetFrameInfo(action);
            if(frame==0 || !WKFrameInfoGetIsMainFrame(frame))return false;
            request=WKNavigationActionCopyRequest(action);
            if(request==0 || Kit.ConsumeString(WKURLRequestCopyHTTPMethod(request))!="GET")return false;
            url=WKURLRequestCopyURL(request);
            return url!=0 && WebLinkHit.SafeAddress(Kit.ConsumeString(Kit.WKURLCopyString(url)),out var address) && _routeMiddle(address);
        } finally {Kit.Release(url);Kit.Release(request);Kit.Release(frame);}
    }
    [DllImport(Dll)] private static extern uint WKNavigationActionGetNavigationType(nint action);

    private GCHandle _self;
    private static SearchCompatibility From(IntPtr context) =>
        (SearchCompatibility)GCHandle.FromIntPtr(context).Target!;
    private static readonly ActionCallback s_action = (_, action, listener, _, info) => {
        var policy = From(info);
        try { if(policy.TryRouteMiddleLink(action)) {WKFramePolicyListenerIgnore(listener);return;} if(policy.TryDeferHttpAction(action,listener))return; } catch(Exception) { WKFramePolicyListenerIgnore(listener); return; }
        bool ignore = false;
        bool download = false;
        try { download = WKNavigationActionShouldPerformDownload(action) && WKNavigationActionHasUnconsumedUserGesture(action); if (!download) ignore = policy.NavigationAction(action); }
        catch (Exception) { policy.Apply(false); }
        finally {
            if (download) WKFramePolicyListenerDownload(listener);
            else if (ignore) WKFramePolicyListenerIgnore(listener);
            else WKFramePolicyListenerUse(listener);
        }
    };
    // Reset before WebKit starts parsing the main response and schedules its resources.
    private static readonly ActionCallback s_response = (_, response, listener, _, info) => {
        try { if(From(info).TryDeferHttpResponse(response,listener))return; } catch(Exception) { WKFramePolicyListenerIgnore(listener); return; }
        IntPtr frame = IntPtr.Zero, native = IntPtr.Zero;
        bool download = false;
        try {
            frame = WKNavigationResponseCopyFrameInfo(response);
            if (frame != IntPtr.Zero && WKFrameInfoGetIsMainFrame(frame)) {
                From(info).Apply(false);
                native = WKNavigationResponseCopyResponse(response);
                download = native != IntPtr.Zero && WKURLResponseHTTPStatusCode(native) is >= 200 and < 300 &&
                    (WKURLResponseIsAttachment(native) || !WKNavigationResponseCanShowMIMEType(response));
            }
        } catch (Exception) { download = false; }
        finally {
            Kit.Release(native);
            Kit.Release(frame);
            if (download) WKFramePolicyListenerDownload(listener);
            else WKFramePolicyListenerUse(listener);
        }
    };
    [DllImport("WebKit2.dll")] private static extern IntPtr WKNavigationResponseCopyFrameInfo(IntPtr response);
    [DllImport("WebKit2.dll")] private static extern IntPtr WKNavigationResponseCopyResponse(IntPtr response);
    [DllImport("WebKit2.dll")] private static extern int WKURLResponseHTTPStatusCode(IntPtr response);
    [DllImport("WebKit2.dll")] [return: MarshalAs(UnmanagedType.I1)] private static extern bool WKURLResponseIsAttachment(IntPtr response);
    [DllImport("WebKit2.dll")] [return: MarshalAs(UnmanagedType.I1)] private static extern bool WKNavigationResponseCanShowMIMEType(IntPtr response);
    [DllImport("WebKit2.dll")] [return: MarshalAs(UnmanagedType.I1)] private static extern bool WKNavigationActionHasUnconsumedUserGesture(IntPtr action);
    [DllImport("WebKit2.dll")] private static extern void WKFramePolicyListenerDownload(IntPtr listener);
    private static readonly CommitCallback s_started = (_, _, _, info) => From(info).BeginPageLoad();
    private static readonly CommitCallback s_finished = (_, _, _, info) => From(info).EndPageLoad();
    private static readonly CommitCallback s_commit = (_, _, _, info) => { var navigation=From(info); navigation.DocumentCommitEpoch++;navigation.Apply(false); };
    private static readonly FailCallback s_fail = (_, _, error, _, info) => {
        var policy = From(info);
        if (error != IntPtr.Zero)
            policy.LastFailure = Kit.ConsumeString(WKErrorCopyDomain(error)) + "/" + WKErrorGetErrorCode(error);
        policy.Apply(false);
        policy.EndPageLoad();
    };
    [DllImport("WebKit2.dll")] private static extern IntPtr WKErrorCopyDomain(IntPtr error);
    [DllImport("WebKit2.dll")] private static extern int WKErrorGetErrorCode(IntPtr error);

    private static readonly TerminatedCallback s_terminated = (_, reason, info) => {
        var policy=From(info);
        policy.TerminationReason=reason;
        // Client-requested fixture/recovery shutdowns are normal. Queue only the
        // numeric reason for a genuine exit; never record a page, URL or history.
        if (reason != 2 && CrashDiagnostics.Enabled)
            ThreadPool.QueueUserWorkItem(static kind => CrashDiagnostics.Record(CrashDiagnostics.Area.WebContent,rendererKind:kind),(int)reason,preferLocal:false);
        policy.EndPageLoad();
    };
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void TerminatedCallback(IntPtr page,uint reason,IntPtr info);

    public void Dispose()
    {
        if (!_self.IsAllocated) return;
        ResolvePendingSecurityPolicies();
        WKPageClearPageNavigationClient(_page, IntPtr.Zero);
        _self.Free();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NavigationClient
    {
        public int Version;
        public IntPtr Context, Action, Response, Plugin, Start, Redirect, FailProvisional, Commit, Finish,
            Fail, FailSubframe, Document, SameDocument, Render, CanAuth, Auth, Crash, Crypto,
            GestureStart, GestureWillEnd, GestureEnd, RemoveSnapshot, Terminated;
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void ActionCallback(IntPtr page, IntPtr action, IntPtr listener, IntPtr data, IntPtr info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void CommitCallback(IntPtr page, IntPtr navigation, IntPtr data, IntPtr info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void FailCallback(IntPtr page, IntPtr navigation, IntPtr error, IntPtr data, IntPtr info);

    private const string Dll = "WebKit2.dll";
    [DllImport(Dll)] private static extern void WKPageSetPageNavigationClient(IntPtr page, ref NavigationClient client);
    [DllImport(Dll, EntryPoint="WKPageSetPageNavigationClient")] private static extern void WKPageClearPageNavigationClient(IntPtr page, IntPtr client);
    [DllImport(Dll)] private static extern void WKPageSetCustomUserAgent(IntPtr page, IntPtr text);
    [DllImport(Dll)] private static extern IntPtr WKNavigationActionCopyTargetFrameInfo(IntPtr action);
    [DllImport(Dll)] [return: MarshalAs(UnmanagedType.I1)] private static extern bool WKFrameInfoGetIsMainFrame(IntPtr frame);
    [DllImport(Dll)] [return: MarshalAs(UnmanagedType.I1)] private static extern bool WKNavigationActionShouldPerformDownload(IntPtr action);
    [DllImport(Dll)] private static extern IntPtr WKNavigationActionCopyRequest(IntPtr action);
    [DllImport(Dll)] private static extern IntPtr WKURLRequestCopyURL(IntPtr request);
    [DllImport(Dll)] private static extern IntPtr WKURLRequestCopyHTTPMethod(IntPtr request);
    [DllImport(Dll)] private static extern void WKFramePolicyListenerUse(IntPtr listener);
    [DllImport(Dll)] private static extern void WKFramePolicyListenerIgnore(IntPtr listener);
}
