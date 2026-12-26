using System.Runtime.InteropServices;

internal sealed partial class NavigationVisualCheck
{
    internal bool ScrollFixture=>Environment.GetEnvironmentVariable("SCARFARI_QA_NATIVE_SCROLL")=="1";
    private readonly System.Windows.Forms.Timer _scrollFixtureTimer=new(){Interval=17};
    private int _scrollFixtureSent,_scrollFixtureDeferred,_scrollFixtureLed;
    private long _wheelAt;
    private double _scrollFixtureReadbackMs;
    private const string NativeWheelFixtureHtml="""
      <!doctype html><title>Native wheel ready</title><style>
      html,body{margin:0;height:100%;background:#202122;overflow:hidden;color:white;font:17px system-ui}
      main{height:100%;overflow:auto} header{position:sticky;top:0;padding:18px;background:#28303aae;backdrop-filter:blur(7px)}
      article{height:58px;border-bottom:1px solid #444;background:linear-gradient(105deg,#384652,#262832);padding:11px}
      </style><main><header>Native wheel fixture</header><section></section></main>
      <script>
      const main=document.querySelector('main'),list=document.querySelector('section');
      const fragment=document.createDocumentFragment();
      for(let i=0;i<900;i++){const row=document.createElement('article');row.textContent='Scrollable synthetic row '+i;fragment.append(row);}
      list.append(fragment);
      let wheels=0,scrolls=0,first=0,prev=0,values=[];
      main.addEventListener('wheel',()=>{wheels++;if(!first)first=performance.now()},{passive:true});
      main.addEventListener('scroll',()=>scrolls++,{passive:true});
      function tick(now){
        if(first){if(prev)values.push(now-prev);prev=now;}
        if(first&&now-first>4250){
          values.sort((a,b)=>a-b);const p=n=>Number((values[Math.min(values.length-1,Math.floor(values.length*n))]||0).toFixed(1));
          document.title='wheel-done:'+JSON.stringify({wheels,scrolls,top:main.scrollTop,p50:p(.50),p95:p(.95),max:p(1),over35:values.filter(x=>x>35).length,visible:!document.hidden}); return;
        }
        requestAnimationFrame(tick);
      }
      requestAnimationFrame(tick);
      </script>
      """;

    internal (string Text,int Code)? CheckWheelScroll(Browser browser,Tab current,Action<Tab,string> navigate)
    {
        long now=Environment.TickCount64;
        if(_phase==0){_phase=1;_until=now+18000;navigate(current,UriFor("wheel"));return null;}
        string title=current.Page==0?"":Kit.ConsumeString(Kit.WKPageCopyTitle(current.Page));
        if(now>_until||current.RendererStopped){_scrollFixtureTimer.Dispose();return ($"FAIL: native wheel fixture stalled; title={title} sent={_scrollFixtureSent} native={browser.ObservedNativeScrollCount}",1);}
        if(_phase==1 && title=="Native wheel ready" && current.Window!=0) {
            _phase=2;_wheelAt=now;
            var point=current.Host.PointToScreen(new Point(current.Host.Width/2,current.Host.Height/2));
            var packed=new nint(((point.Y&65535)<<16)|(point.X&65535));
            _scrollFixtureTimer.Tick+=(_,_)=>{
                if(current.RendererStopped||Environment.TickCount64-_wheelAt>3300){_scrollFixtureTimer.Stop();return;}
                // App-owned HWND only. Never simulate system input or move the mouse.
                if(SubmitWheelFixtureInput(current.Window,0x020A,unchecked((nuint)((uint)(ushort)(short)-120 <<16)),packed))_scrollFixtureSent++;
            };
            _scrollFixtureTimer.Start();
        }
        if(_phase==2 && current.Page!=0 && !current.RendererStopped) {
            browser.ScrollFixturePollChrome(current);
            if(_scrollFixtureLed==0 && now-_wheelAt>=700) {
                if(browser.NativePageScrollIsHot())_scrollFixtureDeferred++;
                else {
                    long began=System.Diagnostics.Stopwatch.GetTimestamp();
                    using var image=current.CaptureResizeFrame();
                    _scrollFixtureReadbackMs=System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds;
                    if(image is not null)_scrollFixtureLed++;
                }
            }
        }
        if(!title.StartsWith("wheel-done:",StringComparison.Ordinal))return null;
        _scrollFixtureTimer.Dispose();
        using var data=System.Text.Json.JsonDocument.Parse(title.AsSpan(11).ToString());
        int Count(string name)=>data.RootElement.GetProperty(name).GetInt32();
        bool baseline=Environment.GetEnvironmentVariable("SCARFARI_SCROLL_QUIET_DISABLE")=="1";
        bool ok=_scrollFixtureSent>=50 && Count("wheels")>=30 && Count("scrolls")>=20 && Count("top")>500 &&
            browser.ObservedNativeScrollCount>=50 && (baseline?_scrollFixtureDeferred==0:_scrollFixtureDeferred>=5) && _scrollFixtureLed==1;
        return ($"{(ok?"PASS":"FAIL")}: native wheel input, nested scroller, no cursor moves; baseline={baseline}; posted={_scrollFixtureSent}; nativeSeen={browser.ObservedNativeScrollCount}; optional viewport capture={_scrollFixtureLed} ({_scrollFixtureReadbackMs:F1} ms), deferred opportunities={_scrollFixtureDeferred}; DOM rAF (not display cadence): {title[11..]}",ok?0:1);
    }

    [DllImport("user32.dll",EntryPoint="PostMessageW")] private static extern bool SubmitWheelFixtureInput(nint hwnd,uint message,nuint wParam,nint lParam);
}
