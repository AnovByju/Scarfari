using System.Runtime.InteropServices;

internal sealed class PublicVideoCheck
{
    private readonly string _name;
    private readonly Uri _url;
    private long _start;
    private string _last = "waiting for document";
    private int _poll;
    internal PublicVideoCheck()
    {
        (_name,_url) = Environment.GetEnvironmentVariable("SCARFARI_PUBLIC_VIDEO") == "vimeo"
            ? ("Vimeo",new Uri("https://player.vimeo.com/video/1084537"))
            : ("MDN progressive MP4",new Uri("https://interactive-examples.mdn.mozilla.net/media/cc0-videos/flower.mp4"));
    }
    internal (string Text,int Exit)? Tick(Tab tab)
    {
        if (_start == 0) {
            _start=Environment.TickCount64;
            tab.Load(_url.AbsoluteUri);
            return null;
        }
        var elapsed=Environment.TickCount64-_start;
        if(elapsed >= 26000) return ($"{_name}: no confirmed playback after {elapsed}ms. {_last}",3);
        if(++_poll%3!=0 || !Uri.TryCreate(Kit.ReadUrl(tab.Page),UriKind.Absolute,out var current) ||
            current.Scheme!="https" || current.IdnHost!=_url.IdnHost) return null;
        var title=Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page));
        if(title.StartsWith("sc-public-video|",StringComparison.Ordinal)) {
            _last=title;
            if(title.Contains("|advanced=true|",StringComparison.Ordinal))
                return ($"{_name}: reproduced playback within {elapsed}ms. {title}",0);
            if(title.Contains("|limited=",StringComparison.Ordinal))
                return ($"{_name}: {_last}",3);
        }
        var js=Kit.WKStringCreateWithUTF8CString(Probe);
        try { WKPageEvaluateJavaScriptInMainFrame(tab.Page,js,IntPtr.Zero,Done); }
        finally { Kit.Release(js); }
        return null;
    }
    private const string Probe="""
        (() => {
            if (document.querySelector('iframe[src*="captcha" i]') ||
                /verify you are human|just a moment/.test(document.title.toLowerCase())) {
                document.title='sc-public-video|limited=verification'; return;
            }
            const v=document.querySelector('video');
            const nav=performance.getEntriesByType('navigation')?.[0];
            const page='|mse='+typeof MediaSource+'|loadMs='+Math.round(nav?.loadEventEnd||0);
            if (!v) { document.title='sc-public-video|video=not-found'+page; return; }
            if (!window.__scarfariVideoObservation) {
                const o=window.__scarfariVideoObservation={waiting:0,stalled:0,shownFrames:0,playError:''};
                v.addEventListener('waiting',()=>o.waiting++);
                v.addEventListener('stalled',()=>o.stalled++);
                if (typeof v.requestVideoFrameCallback==='function') {
                    const observe=()=>{o.shownFrames++;v.requestVideoFrameCallback(observe);};
                    v.requestVideoFrameCallback(observe);
                }
                v.muted=true;
                const control=document.querySelector('button[aria-label="Play"],button[aria-label="Play video"]');
                if (control && v.paused) control.click();
                v.play().catch(e=>{o.playError=e.name;});
            }
            const o=window.__scarfariVideoObservation;
            const q=v.getVideoPlaybackQuality?.();
            const started=v.currentTime>=2 && v.videoHeight>0 && v.readyState>=2;
            document.title='sc-public-video|advanced='+started+'|size='+v.videoWidth+'x'+v.videoHeight+
                '|seconds='+v.currentTime.toFixed(2)+'|ready='+v.readyState+'|network='+v.networkState+
                '|waiting='+o.waiting+'|stalled='+o.stalled+'|presented='+o.shownFrames+
                '|frames='+(q?.totalVideoFrames??'n/a')+'|dropped='+(q?.droppedVideoFrames??'n/a')+
                '|play='+o.playError+'|error='+(v.error?.code??'none')+page;
        })();
        """;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Callback(IntPtr v,IntPtr e,IntPtr c);
    private static readonly Callback Done=(_,_,_)=>{};
    [DllImport("WebKit2.dll")] private static extern void WKPageEvaluateJavaScriptInMainFrame(IntPtr page,IntPtr script,IntPtr context,Callback callback);
}
