using System.Net;
using System.Net.Sockets;
using System.Text;

internal sealed class MediaPresentationFixtureServer : IDisposable
{
    private readonly TcpListener _server=new(IPAddress.Loopback,0);
    private readonly byte[] _video; private readonly bool _mse;
    internal MediaPresentationFixtureServer(string path,bool mse=false){_mse=mse;_video=File.ReadAllBytes(path);_server.Start();_=Task.Run(Listen);}
    internal string Url=>$"http://127.0.0.1:{((IPEndPoint)_server.LocalEndpoint).Port}/video";
    internal string SoakUrl=>Url+"?soak=1";
    internal string Blank=>$"http://127.0.0.1:{((IPEndPoint)_server.LocalEndpoint).Port}/blank";
    private const string Html="""
        <!doctype html><meta charset=utf-8><title>pip-loading</title>
        <style>body{background:#18283a;color:white;margin:0} video{width:360px;height:208px;margin:25px;display:block}body{min-width:150vw;min-height:200vh}p{margin:20px} .player-shell{position:relative;transform:translateZ(0);overflow:hidden;contain:paint;width:430px;height:270px} #siteChrome{position:fixed;z-index:2147483647;right:0;top:0;width:22vw;height:100vh;background:#f000f0;visibility:visible!important} #siteChrome::after{content:"Recommendations";visibility:visible!important;background:red}</style>
        <p>Local silent WebKit video fixture</p><aside id="siteChrome">Site recommendations</aside><div class="player-shell"><video id="v" muted autoplay loop playsinline preload="auto" src="/clip.mp4"></video></div>
        <script>
        window.fixtureVideo=v;
        const report=()=>document.title=['pip',v.paused?'paused':'playing',v.currentTime.toFixed(2),v.controls?'controls':'site',v.hasAttribute('data-scarfari-video-focus')?'focused':'normal',window.fixtureVideo===v?'same':'changed'].join('|');
        setInterval(report,100);if(location.search==='?soak=1')setInterval(()=>{if(v.paused&&v.readyState>=2)v.play().catch(()=>{});},500);v.addEventListener('loadeddata',()=>{v.play().catch(()=>{});report();});report();
        </script>
        """;
    private async Task Listen(){
        try{while(true){var client=await _server.AcceptTcpClientAsync();_=Handle(client);}}
        catch(SocketException){}catch(ObjectDisposedException){}
    }
    private async Task Handle(TcpClient client){
        using(client)try{
            using var stream=client.GetStream();using var ct=new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var reader=new StreamReader(stream,Encoding.ASCII,false,1024,true);
            string request=await reader.ReadLineAsync(ct.Token)??"";string range="";
            while(await reader.ReadLineAsync(ct.Token) is {Length:>0} line)if(line.StartsWith("Range:",StringComparison.OrdinalIgnoreCase))range=line[6..].Trim();
            if(request.StartsWith("GET /clip.mp4 ")||request.StartsWith("HEAD /clip.mp4 ")){
                int start=0,end=_video.Length-1;bool partial=false;
                if(range.StartsWith("bytes=")&&int.TryParse(range[6..].Split('-')[0],out int a)&&a>=0&&a<=end){
                    start=a;partial=true;var parts=range[6..].Split('-');if(parts.Length==2&&int.TryParse(parts[1],out int b)&&b>=a)end=Math.Min(end,b);
                }
                var response=$"HTTP/1.1 {(partial?"206 Partial Content":"200 OK")}\r\nContent-Type: video/mp4\r\nAccept-Ranges: bytes\r\nContent-Length: {end-start+1}\r\n"+(partial?$"Content-Range: bytes {start}-{end}/{_video.Length}\r\n":"")+"Connection: close\r\nCache-Control: no-store\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(response),ct.Token);
                if(!request.StartsWith("HEAD"))await stream.WriteAsync(_video.AsMemory(start,end-start+1),ct.Token);
            }else{
                                string videoHtml=Html;
                if(_mse){
                    int avcc=_video.AsSpan().IndexOf("avcC"u8);
                    if(avcc<0||avcc+8>=_video.Length)throw new IOException("fixture missing AVC codec");
                    string codec="avc1."+Convert.ToHexString(_video.AsSpan(avcc+5,3)).ToLowerInvariant();
                    videoHtml=Html.Replace(" src=\"/clip.mp4\"","").Replace("window.fixtureVideo=v;","window.fixtureVideo=v;const ms=new MediaSource();v.src=URL.createObjectURL(ms);ms.addEventListener('sourceopen',async()=>{try{const sb=ms.addSourceBuffer('video/mp4; codecs=\""+codec+"\"');const data=await (await fetch('/clip.mp4')).arrayBuffer();sb.addEventListener('updateend',()=>{ms.endOfStream();v.play().catch(()=>{});},{once:true});sb.appendBuffer(data);}catch(e){document.title='mse-error-'+e.name;}} ,{once:true});");
                }
                string text=(request.StartsWith("GET /video ")||request.StartsWith("GET /video?soak=1 "))?videoHtml:request.StartsWith("GET /blank ")?"<!doctype html><title>pip-other-tab</title><body>Other local tab</body>":"";
                byte[] body=Encoding.UTF8.GetBytes(text);
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nContent-Length: {body.Length}\r\nConnection: close\r\nCache-Control:no-store\r\n\r\n"),ct.Token);
                await stream.WriteAsync(body,ct.Token);
            }
        }catch(IOException){}catch(OperationCanceledException){}catch(SocketException){}
    }
    public void Dispose()=>_server.Stop();
}

internal sealed partial class Browser
{
    private MediaPresentationFixtureServer? _mediaFixture;
    private Tab? _mediaFixtureSource,_mediaFixtureOther;
    private nint _mediaFixturePage,_mediaFixtureHwnd;
    private Control? _mediaFixtureParent;
    private int _mediaFixturePhase;
    private long _mediaFixtureDeadline,_mediaFixtureWait;
    private string _mediaFixtureData="",_mediaSeekEvidence=""; private int _pipFrameCount;private uint _pipFrameSignature;
    private int _mediaChurnRound,_mediaLastPhase=-1;private long _mediaChurnStarted,_mediaPhaseDeadline;
    private long MediaChurnDuration=>long.TryParse(Environment.GetEnvironmentVariable("SCARFARI_QA_MEDIA_CHURN_SECONDS"),out var sec)?Math.Clamp(sec,0,1800)*1000:0;
    private readonly List<string> _mediaChurnSamples=[];
    private long _soakCycleStart,_soakPageReady,_soakFullscreenReady,_soakFloatStart,_soakFirstFrame,_soakReturnStart;
    private int _soakFrameCount,_soakBaselineRenderers=-1,_soakBaselineNetwork=-1,_soakBaselineBrowser=-1;private uint _soakFrameSignature;
    private static int FixtureRoleCount(string sample,string name)=>System.Text.RegularExpressions.Regex.Matches(sample,"^"+name+@" \d+ ",System.Text.RegularExpressions.RegexOptions.Multiline).Count;
    private void AssertFixtureClosedRoles(string sample){
        int renderers=FixtureRoleCount(sample,"WebKitWebProcess"),network=FixtureRoleCount(sample,"WebKitNetworkProcess"),browser=FixtureRoleCount(sample,"Scarfari"),gpu=FixtureRoleCount(sample,"WebKitGPUProcess");
        if(_soakBaselineRenderers<0){_soakBaselineRenderers=renderers;_soakBaselineNetwork=network;_soakBaselineBrowser=browser;if(browser!=1||renderers!=1||network!=1)throw new InvalidOperationException($"unexpected isolated baseline browser={browser}, renderers={renderers}, network={network}");}
        // Native PiP starts one shared GPU process which may intentionally remain warm.
        // Source-tab renderer teardown must still return exactly the original role counts.
        if(browser!=_soakBaselineBrowser||renderers!=_soakBaselineRenderers||network!=_soakBaselineNetwork||gpu>1)throw new InvalidOperationException($"owned process roles failed to recover: browser={browser}, renderer={renderers}, network={network}, GPU={gpu}");
    }

    private bool MediaChurnFixture=>Environment.GetEnvironmentVariable("SCARFARI_QA_MEDIA_CHURN")=="1";
    private void CheckMediaPresentationFixture(NavigationVisualCheck navigation,Tab current)
    {
        string Title(Tab? t)=>t?.Page is nint p&&p!=0?Kit.ConsumeString(Kit.WKPageCopyTitle(p)):"";
        string title=Title(_mediaFixtureSource);
        void Done(string msg,int code){_mediaFixture?.Dispose();EndMediaPresentation(false);FinishSmoke(msg,code);}
        bool MenuClick(string text){
            using var menu=CreatePageMenu(_mediaFixtureSource!);
            var item=menu.Items.OfType<ToolStripMenuItem>().FirstOrDefault(i=>i.Text==text);
            if(item==null||!item.Enabled)return false;
            item.PerformClick();return true;
        }
        void Script(string script)=>PageMediaPresentation.Run(_mediaFixturePage,script,result=>_mediaFixtureData=result);
        bool Original()=>_mediaFixtureSource!.Page==_mediaFixturePage&&_mediaFixtureSource.Window==_mediaFixtureHwnd&&_mediaFixtureSource.Host.Parent==_mediaFixtureParent;
        try{
            if(_mediaFixturePhase==0){
                if(_toolbar.MediaButtonForFixture)throw new InvalidOperationException("media icon visible on Start Page");
                _mediaFixtureDeadline=Environment.TickCount64+(MediaChurnFixture?Math.Max(180000,MediaChurnDuration+180000):60000);
                _mediaFixture=new MediaPresentationFixtureServer(Path.Combine(Path.GetDirectoryName(_smoke!)!,"video-fixtures",MediaChurnFixture?"media-presentation-long.mp4":Environment.GetEnvironmentVariable("SCARFARI_QA_MEDIA_MSE")=="1"?"media-presentation-fragmented.mp4":"media-presentation-long.mp4"),Environment.GetEnvironmentVariable("SCARFARI_QA_MEDIA_MSE")=="1");
                if(MediaChurnFixture){
                    _mediaFixtureOther=current;NavigateTab(current,_mediaFixture.Blank);
                    _mediaChurnStarted=Environment.TickCount64;_mediaFixturePhase=13;_mediaFixtureWait=Environment.TickCount64+3000;return;
                }
                _mediaFixtureSource=current;NavigateTab(current,_mediaFixture.Url);_mediaFixturePhase=1;return;
            }
            if(_mediaFixturePhase!=_mediaLastPhase){_mediaLastPhase=_mediaFixturePhase;_mediaPhaseDeadline=Environment.TickCount64+45000;File.WriteAllText(_smoke+".phase.txt",$"round {_mediaChurnRound} phase {_mediaFixturePhase} title {title} state {_mediaFixtureData} elapsed {(Environment.TickCount64-(_mediaChurnStarted==0?_mediaFixtureDeadline-60000:_mediaChurnStarted))/1000d:F1}s");}
            if(Environment.TickCount64>_mediaFixtureDeadline||Environment.TickCount64>_mediaPhaseDeadline)throw new InvalidOperationException($"phase={_mediaFixturePhase}; title={title}; state={_mediaFixtureData}");
            if(_mediaFixturePhase==1&&title.StartsWith("pip|playing|")&&_toolbar.MediaButtonForFixture){
                _mediaFixturePage=current.Page;_mediaFixtureHwnd=current.Window;_mediaFixtureParent=current.Host.Parent;
                if(!MenuClick("Use Scarfari video player"))throw new InvalidOperationException("custom page menu item missing");
                _mediaFixturePhase=2;return;
            }
            if(_mediaFixturePhase==2&&_mediaSession is {Starting:false,Window:null}&&_fullscreen&&!MediaCurtainAnimating&&title.Contains("|site|focused|same")){
                if(!Original())throw new InvalidOperationException("custom player did not retain original view");
                if(!Kit.GetClientRect(current.Window,out var videoViewport)||videoViewport.Right!=current.Host.ClientSize.Width||videoViewport.Bottom!=current.Host.ClientSize.Height)throw new InvalidOperationException("fullscreen renderer does not fill its native viewport");
                using(var full=current.CaptureResizeFrame()){if(full!=null)full.Save(_smoke+".fullscreen.png");}
                Script("const controls=document.querySelector('[data-scarfari-media-overlay]').shadowRoot;return controls.querySelector('[data-action=float]')?'untrusted float present':getComputedStyle(document.getElementById('siteChrome')).visibility==='hidden'&&getComputedStyle(document.getElementById('siteChrome'),'::after').visibility==='hidden'&&getComputedStyle(window.fixtureVideo).visibility==='visible'&&getComputedStyle(document.querySelector('[data-scarfari-media-overlay]')).visibility==='visible'&&getComputedStyle(document.documentElement).overflow==='hidden'&&document.documentElement.clientWidth===innerWidth&&document.documentElement.clientHeight===innerHeight&&controls.querySelector('.seek').getBoundingClientRect().width>100&&controls.querySelector('.seek').style.getPropertyValue('--progress').length>0&&controls.querySelector('[data-action=mute] svg .muted-mark')&&controls.querySelector('[data-action=mute] svg .sound-waves')?'native-only':'page-chrome-visible';");
                _mediaFixturePhase=21;return;
            }
            if(_mediaFixturePhase==21&&_mediaFixtureData=="native-only"&&_fullscreen){
                if(Environment.GetEnvironmentVariable("SCARFARI_QA_MEDIA_MSE")=="1"){
                    Script("window.fixtureVideo.dispatchEvent(new Event('pointermove'));const b=document.querySelector('[data-scarfari-media-overlay]').shadowRoot.querySelector('[data-action=return]'),r=b.getBoundingClientRect();return 'return-point|'+Math.round(r.left+r.width/2)+'|'+Math.round(r.top+r.height/2);");
                    _mediaFixturePhase=25;return;
                }
                HandleBrowserKey(Keys.Escape);_mediaFixturePhase=24;return;
            }
            if(_mediaFixturePhase==25&&_mediaFixtureData.StartsWith("return-point|")){var parts=_mediaFixtureData.Split('|');FixtureClick(_mediaFixtureSource!,int.Parse(parts[1]),int.Parse(parts[2]));_mediaFixturePhase=24;return;}
            if(_mediaFixturePhase==24&&_mediaSession==null&&!_fullscreen&&!MediaCurtainAnimating&&title.Contains("|site|normal|same")&&_toolbar.MediaButtonForFixture){_toolbar.ClickMediaForFixture();_mediaFixturePhase=22;return;}
            if(_mediaFixturePhase==22&&_mediaSession is {Starting:false,Window:not null} converted&&converted.Window.FrameCount>=2){
                if(!Original()||converted.Tab.MediaDetached||!converted.Window.CheckDesignForFixture()||!converted.Window.AspectMatchesFrameForFixture()||!converted.Window.CheckWideAspectForFixture())throw new InvalidOperationException("PiP borderless hit test, controls, rounded shape or source identity failed");
                using(var shot=new Bitmap(converted.Window.ClientSize.Width,converted.Window.ClientSize.Height)){converted.Window.DrawToBitmap(shot,new Rectangle(Point.Empty,shot.Size));shot.Save(_smoke+".pip.png");}
                Script("const p=document.querySelector('[data-scarfari-pip-placeholder]');return p&&getComputedStyle(document.getElementById('siteChrome')).visibility==='visible'&&getComputedStyle(window.fixtureVideo).filter.includes('brightness')?'page-usable':'page-hidden';");
                _mediaFixturePhase=23;return;
            }
            if(_mediaFixturePhase==23&&_mediaFixtureData=="page-usable"){
                _mediaSession!.Window!.ClickReturnForFixture();_mediaFixturePhase=3;return;
            }
            if(_mediaFixturePhase==3&&_mediaSession==null&&title.Contains("|site|normal|same")&&_toolbar.MediaButtonForFixture){
                _toolbar.ClickMediaForFixture();_mediaFixturePhase=4;return;
            }
            if(_mediaFixturePhase==4&&_mediaSession is {Starting:false,Window:not null} s&&title.Contains("|site|focused|same")&&s.Window.FrameCount>=3){
                if(!Original()||s.Tab.MediaDetached||!s.Window.Visible)throw new InvalidOperationException("PiP did not retain the live source webpage");
                _pipFrameCount=s.Window.FrameCount;_pipFrameSignature=s.Window.FrameSignature;
                AddTab(true,_mediaFixture!.Blank);_mediaFixtureOther=_active;_mediaFixturePhase=5;return;
            }
            if(_mediaFixturePhase==5&&Title(_mediaFixtureOther)=="pip-other-tab"&&_mediaSession?.Window is {} mini&&mini.FrameCount>=_pipFrameCount+2&&mini.FrameSignature!=_pipFrameSignature){
                if(!mini.Visible||_active!=_mediaFixtureOther||_mediaFixtureSource?.Host.Parent!=_mediaFixtureParent)throw new InvalidOperationException("other tab failed during PiP");
                mini.ClickPlayForFixture();_mediaFixturePhase=6;return;
            }
            if(_mediaFixturePhase==6&&title.StartsWith("pip|paused|")){
                _mediaFixtureData="";Script("const v=window.fixtureVideo;const before=v.currentTime;v.currentTime=1;const end=performance.now()+6000;while(performance.now()<end&&(v.seeking||Math.abs(v.currentTime-1)>.12))await new Promise(r=>setTimeout(r,100));return 'seek-sample|'+v.currentTime.toFixed(3)+'|start='+before.toFixed(3)+'|seeking='+v.seeking;");
                _mediaFixturePhase=62;return;
            }
            if(_mediaFixturePhase==62&&_mediaFixtureData.StartsWith("seek-sample|")&&_mediaFixtureData.Contains("seeking=false")&&title.StartsWith("pip|paused|")&&_mediaSession?.Window is {} pausedMini){
                _mediaSeekEvidence=_mediaFixtureData;
                _pipFrameCount=pausedMini.FrameCount;_pipFrameSignature=pausedMini.FrameSignature;
                pausedMini.ClickPlayForFixture();_mediaFixturePhase=7;return;
            }
            if(_mediaFixturePhase==7&&title.StartsWith("pip|playing|")&&_mediaSession?.Window is {} playingMini&&playingMini.FrameCount>=_pipFrameCount+2&&playingMini.FrameSignature!=_pipFrameSignature){
                _mediaSeekEvidence+="\r\nNative floating surface decoded changing frames after resume: "+playingMini.FrameCount;
                playingMini.ClickReturnForFixture();_mediaFixturePhase=8;return;
            }
            if(_mediaFixturePhase==8&&_mediaSession==null&&title.StartsWith("pip|playing|")&&title.Contains("|site|normal|same")){
                if(!Original()||_active!=_mediaFixtureSource)throw new InvalidOperationException("return did not restore same native page/tab");
                Script("if(getComputedStyle(document.getElementById('siteChrome')).visibility!=='visible'||document.querySelector('[data-scarfari-pip-placeholder]')||getComputedStyle(document.querySelector('.player-shell')).transform==='none')return 'restore-failed';window.fixtureVideo.disablePictureInPicture=true;return 'disabled';");
                _mediaFixturePhase=9;return;
            }
            if(_mediaFixturePhase==9&&_mediaFixtureData=="disabled"&&!_toolbar.MediaButtonForFixture){
                if(!Original())throw new InvalidOperationException("view identity changed");
                _mediaFixtureData="";Script("window.fixtureVideo.disablePictureInPicture=false;window.fixtureVideo.currentTime=0.5;await window.fixtureVideo.play();return 'enabled';");
                _mediaFixturePhase=10;return;
            }
            if(_mediaFixturePhase==10&&_mediaFixtureData=="enabled"&&_toolbar.MediaButtonForFixture){
                _toolbar.ClickMediaForFixture();_mediaFixturePhase=11;return;
            }
            if(_mediaFixturePhase==11&&_mediaSession is {Starting:false,Window:not null}){
                NavigateTab(_mediaFixtureSource!,_mediaFixture!.Blank);_mediaFixturePhase=12;return;
            }
            if(_mediaFixturePhase==12&&_mediaSession==null&&title=="pip-other-tab"){
                if(_mediaFixtureSource!.MediaDetached||_mediaFixtureSource.Host.Parent!=_mediaFixtureParent)throw new InvalidOperationException("navigation did not restore view");
                if(MediaChurnFixture){
                    CloseTab(_mediaFixtureSource);_mediaFixtureSource=null;_mediaChurnStarted=Environment.TickCount64;_mediaFixtureWait=Environment.TickCount64+3000;_mediaFixturePhase=13;return;
                }
                Done(_mediaSeekEvidence+"\r\nPASS: silent synthetic WebKit video, eligible video icon, custom player fullscreen via real page menu and animated Escape restoration, borderless draggable video-only live floating surface, source page and visible site chrome retained, PiP kept producing changing frames across other tab navigation, native pause/play, seek, restoration and disabled PiP hidden. No media URLs extracted or frames persisted.",0);
            }
            if(_mediaFixturePhase==13&&Environment.TickCount64>=_mediaFixtureWait&&Title(_mediaFixtureOther)=="pip-other-tab"){
                if(_mediaSession!=null||_items.Count!=1||_fullscreen||MediaCurtainAnimating||Application.OpenForms.OfType<MediaFloatingWindow>().Any()||PageMediaPresentation.PendingCountForFixture>1)throw new InvalidOperationException("closed floating view/window/fullscreen/callback retained");
                string closed=PerformanceCheck.Memory();
                AssertFixtureClosedRoles(closed);
                _mediaChurnSamples.Add($"after close {_mediaChurnRound}: "+closed);
                File.WriteAllLines(_smoke+".partial.txt",_mediaChurnSamples);
                if(_mediaChurnRound>=8&&Environment.TickCount64-_mediaChurnStarted>=MediaChurnDuration){
                    if(_mediaFixtureWait!=long.MaxValue&&_mediaFixturePhase==13){_mediaFixtureWait=Environment.TickCount64+20000;_mediaFixturePhase=17;return;}
                }
                _soakCycleStart=Environment.TickCount64;_soakFullscreenReady=0;AddTab(true,_mediaFixture!.SoakUrl);_mediaFixtureSource=_active;
                _mediaFixturePhase=14;return;
            }
            if(_mediaFixturePhase==14&&title.StartsWith("pip|playing|")&&_toolbar.MediaButtonForFixture){
                _mediaFixturePage=_mediaFixtureSource!.Page;_mediaFixtureHwnd=_mediaFixtureSource.Window;_mediaFixtureParent=_mediaFixtureSource.Host.Parent;_soakPageReady=Environment.TickCount64;
                if(_mediaChurnRound%3==0){
                    if(!MenuClick("Use Scarfari video player"))throw new InvalidOperationException("custom player menu unavailable");
                    _mediaFixturePhase=18;
                }else{_soakFloatStart=Environment.TickCount64;_toolbar.ClickMediaForFixture();_mediaFixturePhase=15;}
                return;
            }
            if(_mediaFixturePhase==18&&_mediaSession is {Starting:false,Window:null}&&_fullscreen&&!MediaCurtainAnimating){
                _soakFullscreenReady=Environment.TickCount64;_soakFloatStart=_soakFullscreenReady;ToggleMediaPictureInPicture();_mediaFixturePhase=15;return;
            }
            if(_mediaFixturePhase==15&&_mediaSession is {Starting:false,Window:not null} floating &&title.StartsWith("pip|playing|")&&title.Contains("|site|focused|same")&&floating.Window!.FrameCount>=1){
                if(floating.Tab.MediaDetached||!Original()||floating.Window!.FrameCount<1)throw new InvalidOperationException("floating native view identity changed");
                _soakFirstFrame=Environment.TickCount64;_soakFrameCount=floating.Window.FrameCount;_soakFrameSignature=floating.Window.FrameSignature;
                _mediaChurnSamples.Add($"floating {_mediaChurnRound+1}: "+PerformanceCheck.Memory());
                _mediaFixtureWait=Environment.TickCount64+1800;_mediaFixturePhase=19;return;
            }
            if(_mediaFixturePhase==19&&Environment.TickCount64>=_mediaFixtureWait&&_mediaSession?.Window is {} currentFloat&&currentFloat.FrameCount>=_soakFrameCount+2&&currentFloat.FrameSignature!=_soakFrameSignature){
                long now=Environment.TickCount64,frameMs=now-_soakFirstFrame;int frames=currentFloat.FrameCount-_soakFrameCount;
                _mediaChurnSamples.Add(System.FormattableString.Invariant($"cycle {_mediaChurnRound+1}: pageReadyMs={_soakPageReady-_soakCycleStart} fullscreenReadyMs={(_soakFullscreenReady==0?0:_soakFullscreenReady-_soakPageReady)} firstFrameMs={_soakFirstFrame-_soakFloatStart} frameSampleMs={frameMs} frameCount={frames} receivedFramesPerSec={frames*1000d/Math.Max(frameMs,1):F2}"));
                _soakReturnStart=now;currentFloat.ClickReturnForFixture();_mediaFixturePhase=16;return;
            }
            if(_mediaFixturePhase==16&&_mediaSession==null&&!_fullscreen&&!MediaCurtainAnimating&&title.StartsWith("pip|playing|")&&title.Contains("|site|normal|same")){
                if(!Original())throw new InvalidOperationException("native view not restored");
                _mediaChurnSamples.Add($"return {_mediaChurnRound+1}: returnMs={Environment.TickCount64-_soakReturnStart} cycleMs={Environment.TickCount64-_soakCycleStart}");
                CloseTab(_mediaFixtureSource!);_mediaFixtureSource=null;_mediaChurnRound++;_mediaFixtureWait=Environment.TickCount64+3000;_mediaFixturePhase=13;return;
            }
            if(_mediaFixturePhase==17&&Environment.TickCount64>=_mediaFixtureWait){
                if(PageMediaPresentation.PendingCountForFixture>1||Application.OpenForms.OfType<MediaFloatingWindow>().Any()||_mediaSession!=null||_fullscreen||MediaCurtainAnimating)throw new InvalidOperationException("retained callback or floating window");
                string recovery=PerformanceCheck.Memory();AssertFixtureClosedRoles(recovery);
                _mediaChurnSamples.Add("after 20s natural recovery: "+recovery);
                Done(string.Join(Environment.NewLine,_mediaChurnSamples)+$"\r\nPASS {_mediaChurnRound} floating-video create/play/return/close cycles; elapsed={(Environment.TickCount64-_mediaChurnStarted)/1000d:F1}s; source views released, no floating window retained.",0);
            }
        }catch(Exception e){Done(string.Join(Environment.NewLine,_mediaChurnSamples)+"\r\nFAIL: media presentation "+e,1);}
    }
}
