using System.Runtime.InteropServices;
using System.Diagnostics;

internal sealed partial class Browser
{
    private readonly string[] _pageLoadTargets=(Environment.GetEnvironmentVariable("SCARFARI_QA_PAGE_URLS")??
        "https://example.com/;https://www.apple.com/;https://en.wikipedia.org/wiki/WebKit;https://github.com/;https://www.reddit.com/").Split(';',StringSplitOptions.RemoveEmptyEntries);
    private readonly List<string> _pageLoadReports=[];
    private int _pageLoadTarget;
    private long _pageLoadStarted,_pageLoadPoll;
    private string _pageLoadObservation="";
    private const string LoadProbe="""
        (() => {
          if (!document.body) return;
          const nav=performance.getEntriesByType('navigation')[0];
          const images=[...document.images];
          const entries=performance.getEntriesByType('resource'), count=entries.length;
          const seen=new Set(entries.map(r=>r.name));
          const pending=[...document.querySelectorAll('script[src],link[rel=stylesheet],img:not([loading=lazy])')].filter(e=>{
            const url=e.currentSrc||e.src||e.href;
            return url && /^https?:/.test(url) && !seen.has(url) && (e.tagName!=='IMG'||!e.complete);
          }).slice(0,18).map(e=>{const u=new URL(e.currentSrc||e.src||e.href);return e.tagName+':'+u.host+u.pathname.slice(0,75)});
          const protocols=entries.reduce((a,r)=>(a[r.nextHopProtocol||'unknown']=(a[r.nextHopProtocol||'unknown']||0)+1,a),{});
          const original=window.__scPageLoadTitle||(window.__scPageLoadTitle=document.title);
          document.title='sc-load|'+JSON.stringify({host:location.host, state:document.readyState,
             title:original.slice(0,100), body:document.body.innerText.length,
             dom:Math.round(nav?.domContentLoadedEventEnd||0),load:Math.round(nav?.loadEventEnd||0),
             ttfb:Math.round(nav?.responseStart||0),resources:count,protocol:nav?.nextHopProtocol,protocols,pending,
             img:images.length,imgLoaded:images.filter(i=>i.complete&&i.naturalWidth>0).length,
             imgFailed:images.filter(i=>i.complete&&!i.naturalWidth).length,
             challenge:/verify you are human|just a moment|attention required|access denied|captcha/i.test(original)});
        })();
        """;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void LoadJsDone(nint result,nint error,nint context);
    private static readonly LoadJsDone LoadJsCallback=(_,_,_)=>{};
    [DllImport("WebKit2.dll")] private static extern void WKPageEvaluateJavaScriptInMainFrame(nint page,nint script,nint context,LoadJsDone callback);
    private void CheckPublicPageLoads(Tab tab)
    {
        long now=Environment.TickCount64;
        if(_pageLoadTarget>=_pageLoadTargets.Length) {
            FinishSmoke(string.Join(Environment.NewLine,_pageLoadReports),_pageLoadReports.Any(r=>r.StartsWith("FAIL"))?1:0);
            return;
        }
        if(_pageLoadStarted==0) {
            _pageLoadStarted=now;_pageLoadPoll=now+500;
            _pageLoadObservation="";
            NavigateTab(tab,_pageLoadTargets[_pageLoadTarget]);return;
        }
        if(tab.Page==0)return;
        var title=Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page));
        double progress=Kit.WKPageGetEstimatedProgress(tab.Page);
        if(title.StartsWith("sc-load|") && Uri.TryCreate(Kit.ReadUrl(tab.Page),UriKind.Absolute,out var observed)
            && title.Contains("\"host\":\""+observed.Authority+"\"",StringComparison.Ordinal)){
           _pageLoadObservation=title[8..];
        }
        bool complete=progress>=.999 && _pageLoadObservation.Contains("\"state\":\"complete\"",StringComparison.Ordinal)
            && !_pageLoadObservation.Contains("\"load\":0,",StringComparison.Ordinal);
        // Wait briefly for progressive resources after native load completes.
        if((complete && now-_pageLoadStarted>=1500) || now-_pageLoadStarted>= (int.TryParse(Environment.GetEnvironmentVariable("SCARFARI_QA_PAGE_TIMEOUT_MS"),out int timeout)?Math.Clamp(timeout,10000,90000):22000) ||tab.RendererStopped) {
            string status=complete?"PASS":"FAIL";
            string line=$"{status} {_pageLoadTargets[_pageLoadTarget]} totalMs={now-_pageLoadStarted} progress={progress:F3} error={tab.NavigationFailure??"none"} rendererStopped={tab.RendererStopped} {_pageLoadObservation}";
            _pageLoadReports.Add(line);
            File.AppendAllText(_smoke+".progress",line+Environment.NewLine);
            _pageLoadTarget++;_pageLoadStarted=0;return;
        }
        if(now>=_pageLoadPoll && progress>0.05){
            _pageLoadPoll=now+650;
            var js=Kit.WKStringCreateWithUTF8CString(LoadProbe);
            try{WKPageEvaluateJavaScriptInMainFrame(tab.Page,js,0,LoadJsCallback);}
            finally{Kit.Release(js);}
        }
    }
}
