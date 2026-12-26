using System.Runtime.InteropServices;

internal sealed partial class SearchCompatibility
{
    private Func<Uri,bool,Action<bool>,bool>? _httpReceiver;
    private readonly HashSet<nint> _pendingHttpPolicies=new();

    internal void SetHttpWarningReceiver(Func<Uri,bool,Action<bool>,bool>? receiver)=>_httpReceiver=receiver;

    private bool TryDeferHttpAction(nint action,nint listener)
    {
        if(_httpReceiver is null)return false;
        nint frame=0,request=0,url=0;
        try {
            frame=WKNavigationActionCopyTargetFrameInfo(action);
            if(frame==0 || !WKFrameInfoGetIsMainFrame(frame))return false;
            request=WKNavigationActionCopyRequest(action);
            if(request==0)return false;
            url=WKURLRequestCopyURL(request);
            return TryDeferHttp(url,listener,afterRequest:false,
                download:WKNavigationActionShouldPerformDownload(action) && WKNavigationActionHasUnconsumedUserGesture(action));
        } finally {Kit.Release(url);Kit.Release(request);Kit.Release(frame);}
    }

    private bool TryDeferHttpResponse(nint response,nint listener)
    {
        if(_httpReceiver is null)return false;
        nint frame=0,native=0,url=0;
        try {
            frame=WKNavigationResponseCopyFrameInfo(response);
            if(frame==0 || !WKFrameInfoGetIsMainFrame(frame))return false;
            native=WKNavigationResponseCopyResponse(response);
            if(native==0)return false;
            url=WKURLResponseCopyURL(native);
            return TryDeferHttp(url,listener,afterRequest:true,download:WKURLResponseHTTPStatusCode(native) is >=200 and <300 &&
                (WKURLResponseIsAttachment(native) || !WKNavigationResponseCanShowMIMEType(response)));
        } finally {Kit.Release(url);Kit.Release(native);Kit.Release(frame);}
    }

    private bool TryDeferHttp(nint url,nint listener,bool afterRequest,bool download)
    {
        if(url==0 || listener==0 || _httpReceiver is null ||
            !Uri.TryCreate(Kit.ConsumeString(Kit.WKURLCopyString(url)),UriKind.Absolute,out var uri) ||
            !HttpSecurityNavigation.IsHttp(uri))return false;

        // The policy listener supports asynchronous completion. Retaining it means Continue
        // resumes the exact intercepted request, including POSTs, rather than issuing a new GET.
        if(!_pendingHttpPolicies.Add(listener))return true;
        WKRetain(listener);
        void Complete(bool allow)
        {
            if(!_pendingHttpPolicies.Remove(listener))return;
            try{
                if(!allow){WKFramePolicyListenerIgnore(listener);EndPageLoad();}
                else if(download){Apply(false);WKFramePolicyListenerDownload(listener);}
                else {Apply(false);WKFramePolicyListenerUse(listener);}
            }finally{Kit.Release(listener);}
        }
        try {
            if(_httpReceiver(uri,afterRequest,Complete))return true;
        }catch(Exception){
            Complete(false);
            return true;
        }
        if(_pendingHttpPolicies.Remove(listener))Kit.Release(listener);
        return false;
    }

    private void ResolvePendingSecurityPolicies()
    {
        foreach(var listener in _pendingHttpPolicies.ToArray()){
            if(!_pendingHttpPolicies.Remove(listener))continue;
            try{WKFramePolicyListenerIgnore(listener);}
            finally{Kit.Release(listener);}
        }
    }

    [DllImport("WebKit2.dll")] private static extern nint WKURLResponseCopyURL(nint response);
    [DllImport("WebKit2.dll")] private static extern nint WKRetain(nint value);
}