using System.Runtime.InteropServices;
using System.Text.Json;

// Native WinCairo does not implement the platform PiP presentation API.
// Present the SAME WebKit view/HTML video, never decode, copy, fetch or replace
// a media resource. Browser commands only, opt-in and reversible.
internal static partial class PageMediaPresentation
{
    [DllImport("WebKit2.dll")] private static extern nuint WKGetTypeID(nint value);
    [DllImport("WebKit2.dll")] private static extern nuint WKStringGetTypeID();
    private static readonly Dictionary<nint,(Action<string> callback,int max)> Pending=[];
    private static nint _serial;
    private static readonly Kit.ScriptResult Completed=(value,error,info)=>{
        if(!Pending.Remove(info,out var pending))return;
        try{pending.callback(error==0&&value!=0&&WKGetTypeID(value)==WKStringGetTypeID()?Kit.ReadString(value,pending.max):"");}
        catch(Exception){/* renderer/view can disappear before callback */}
    };
    internal static nint Run(nint page,string script,Action<string> result,int max=16384){
        var id=++_serial;Pending.Add(id,(result,max));
        nint value=0;
        try{value=Kit.WKStringCreateWithUTF8CString(script);Kit.CallScriptWithoutUserGesture(page,value,id,Completed);}
        catch{Pending.Remove(id);throw;}
        finally{Kit.Release(value);}
        return id;
    }
    internal static void Cancel(nint id)=>Pending.Remove(id);
    internal static int PendingCountForFixture=>Pending.Count;
    internal static void RunDetached(nint page,string script){
        nint value=0;
        try{value=Kit.WKStringCreateWithUTF8CString(script);Kit.CallScriptWithoutUserGesture(page,value,0,Completed);}
        finally{Kit.Release(value);}
    }

    // No iframe/shadow traversal and no media URL, content pixels or metadata
    // exported. Respect explicit opt-out and encrypted media keys.
    private const string Choose = """
        const eligible=v=>v instanceof HTMLVideoElement && !v.disablePictureInPicture &&
          !v.hasAttribute('disablepictureinpicture') && !v.mediaKeys &&
          !document.fullscreenElement&&!document.webkitFullscreenElement && !v.webkitDisplayingFullscreen &&
          v.isConnected && v.readyState>=2 && !v.ended && v.videoWidth>0 && v.videoHeight>0;
        const area=v=>{const r=v.getBoundingClientRect();return Math.max(0,Math.min(innerWidth,r.right)-Math.max(0,r.left))*Math.max(0,Math.min(innerHeight,r.bottom)-Math.max(0,r.top));};
        const choose=()=>Array.from(document.querySelectorAll('video')).filter(v=>eligible(v)&&area(v)>400&&getComputedStyle(v).visibility!=='hidden').sort((a,b)=>Number(a.paused)-Number(b.paused)||area(b)-area(a))[0];
        """;
    private const string StyleSupport = """
        const installStyle=css=>{
          try{if(typeof CSSStyleSheet==='function'&&'adoptedStyleSheets' in document){const sheet=new CSSStyleSheet();sheet.replaceSync(css);document.adoptedStyleSheets=[...document.adoptedStyleSheets,sheet];return ()=>{document.adoptedStyleSheets=document.adoptedStyleSheets.filter(x=>x!==sheet);};}}catch(_){}
          const element=document.createElement('style');element.textContent=css;document.documentElement.appendChild(element);return ()=>element.remove();
        };
        """;
    internal const string Probe=Choose+"""
        const v=choose();return v?(v.paused?'paused':'playing'):'none';
        """;
    internal static string Start(string token)=>Choose+StyleSupport+$$$"""
        const v=choose();if(!v)return 'no-video';
        const key={{{JsonSerializer.Serialize(token)}}};
        const marker='data-scarfari-video-focus';
        if(v.hasAttribute(marker))return 'unavailable';
        const oldControls=v.controls;const oldScroll=[window.scrollX,window.scrollY];const ancestorMarker='data-scarfari-media-ancestor';const ancestors=[];let ancestor=v.parentElement;while(ancestor&&ancestor!==document.documentElement){if(ancestor.hasAttribute(ancestorMarker))return 'layout-unavailable';ancestors.push(ancestor);ancestor=ancestor.parentElement;}
        let style='';
        style='video['+marker+'="'+key+'"]{position:fixed!important;inset:0!important;left:0!important;top:0!important;width:100vw!important;height:100vh!important;max-width:none!important;max-height:none!important;margin:0!important;padding:0!important;transform:none!important;object-fit:contain!important;background:#000!important;z-index:2147483647!important;visibility:visible!important;display:block!important;border-radius:0!important;}';
        // Preserve the site's DOM and layout, but isolate the video from the
        // site's surrounding chrome. A fixed video alone can remain below
        // unrelated stacking contexts (YouTube recommendations, comments, etc.).
        // Visibility is inherited yet can be overridden on the selected video
        // and the separate controls, unlike display:none or ancestor opacity.
        const root=':root:not(#scar-media-isolation-a):not(#scar-media-isolation-b):not(#scar-media-isolation-c)';
        const videoSelector='video['+marker+'="'+key+'"]';
        const overlaySelector='[data-scarfari-media-overlay="'+key+'"]';
        const others=root+' *:not('+videoSelector+'):not('+overlaySelector+')';
        style+=root+','+root+' body{background:#000!important;overflow:hidden!important;overscroll-behavior:none!important;scrollbar-width:none!important;}'+root+'::-webkit-scrollbar,'+root+' body::-webkit-scrollbar,'+root+' *::-webkit-scrollbar{display:none!important;width:0!important;height:0!important;}'+
          others+'{visibility:hidden!important;}'+
          others+'::before,'+others+'::after,'+root+'::before,'+root+'::after{visibility:hidden!important;}'+
          root+' '+videoSelector+','+root+' '+overlaySelector+'{visibility:visible!important;pointer-events:auto!important;}'+root+' ['+ancestorMarker+'="'+key+'"]{transform:none!important;translate:none!important;rotate:none!important;scale:none!important;perspective:none!important;filter:none!important;backdrop-filter:none!important;contain:none!important;container-type:normal!important;will-change:auto!important;overflow:visible!important;clip-path:none!important;opacity:1!important;isolation:auto!important;z-index:auto!important;position:static!important;}';
        for(const a of ancestors)a.setAttribute(ancestorMarker,key);v.setAttribute(marker,key);v.controls=false;const removeStyle=installStyle(style);
        const state={video:v,oldControls,marker,key};
        window[key]=state;
        function restore(){try{if(v.getAttribute(marker)===key){v.removeAttribute(marker);if(v.controls===false)v.controls=oldControls;}removeStyle();for(const a of ancestors)if(a.getAttribute(ancestorMarker)===key)a.removeAttribute(ancestorMarker);if(window.scrollX!==oldScroll[0]||window.scrollY!==oldScroll[1])window.scrollTo(oldScroll[0],oldScroll[1]);state.cleanup?.();}finally{delete window[key];}}
        state.restore=restore;
        const r=v.getBoundingClientRect(),hit=document.elementFromPoint(innerWidth/2,innerHeight/2);
        if(Math.abs(r.left)>4||Math.abs(r.top)>4||Math.abs(r.width-innerWidth)>6||Math.abs(r.height-innerHeight)>6||hit!==v){
          restore();return 'layout-unavailable';
        }
        const overlay=document.createElement('div');
        overlay.setAttribute('data-scarfari-media-overlay',key);overlay.style.cssText='position:fixed!important;inset:0!important;z-index:2147483647!important;pointer-events:none!important;display:block!important;';
        const shadow=overlay.attachShadow({mode:'open'});
        shadow.innerHTML=`<style>
        :host{font:14px -apple-system,BlinkMacSystemFont,"Segoe UI",sans-serif;color:#f5f5f7}
        .panel{position:absolute;bottom:clamp(10px,2.1vw,30px);left:clamp(10px,2.1vw,30px);right:clamp(10px,2.1vw,30px);box-sizing:border-box;background:linear-gradient(180deg,rgba(70,72,76,.42),rgba(20,21,24,.66));border:1px solid rgba(255,255,255,.26);border-radius:32px;padding:10px 14px;box-shadow:0 6px 26px rgba(0,0,0,.38),inset 0 1px 0 rgba(255,255,255,.10),inset 0 -1px 0 rgba(255,255,255,.05);-webkit-backdrop-filter:blur(25px) saturate(125%);backdrop-filter:blur(25px) saturate(125%);opacity:1;transition:opacity .18s;pointer-events:auto}
        .panel.hidden{opacity:0;pointer-events:none}
        .bar{display:flex;align-items:center;gap:clamp(7px,1vw,14px);min-width:0}.transport,.options{display:flex;align-items:center;gap:6px;flex:none}.heading{display:none}.title{display:none}
        button{display:flex;align-items:center;justify-content:center;flex:none;font:inherit;color:#fff;background:linear-gradient(180deg,rgba(255,255,255,.15),rgba(255,255,255,.055));border:1px solid rgba(255,255,255,.22);box-shadow:inset 0 1px 0 rgba(255,255,255,.07);border-radius:50%;width:38px;height:38px;padding:0;cursor:pointer;line-height:1;box-sizing:border-box}
        button:hover{background:rgba(255,255,255,.2)}button:focus-visible,input:focus-visible{outline:2px solid #8dc7ff;outline-offset:2px}
        .play{font-size:20px;width:44px;height:44px;background:rgba(255,255,255,.18)}.small{font-size:19px}.small svg{width:22px;height:22px;display:block;pointer-events:none;filter:drop-shadow(0 1px 2px rgba(0,0,0,.6))}.small .muted-mark,.small[data-muted="true"] .sound-waves{display:none}.small[data-muted="true"] .muted-mark{display:block}.return{font-size:18px}
        .time{font-variant-numeric:tabular-nums;color:#eee;font-size:14px;font-weight:600;min-width:45px;white-space:nowrap}.duration{text-align:right}
        input[type=range]{-webkit-appearance:none;appearance:none;--progress:0%;width:100%;height:32px;margin:0;background:transparent;cursor:pointer;min-width:0}
        input[type=range]::-webkit-slider-runnable-track{height:7px;border-radius:99px;background:linear-gradient(90deg,#f4f4f5 0%,#f4f4f5 var(--progress),#77777c var(--progress),#77777c 100%);box-shadow:inset 0 1px 2px rgba(0,0,0,.24)}
        input[type=range]::-webkit-slider-thumb{-webkit-appearance:none;appearance:none;width:14px;height:14px;border-radius:50%;background:#fff;margin-top:-3.5px;border:0;box-shadow:0 1px 3px rgba(0,0,0,.35)}
        input[type=range]:disabled{opacity:.6;cursor:default}
        .seek{flex:1;min-width:36px}.volume{width:clamp(48px,7vw,115px)}.volume input{height:32px}
        .speed{position:absolute;bottom:calc(100% + 8px);right:0;padding:9px;width:165px;box-sizing:border-box;background:rgba(31,31,34,.96);border:1px solid rgba(255,255,255,.16);border-radius:16px;box-shadow:0 10px 22px rgba(0,0,0,.35);backdrop-filter:blur(20px) saturate(108%)}
        .speed[hidden]{display:none}.speed h3{font-size:12px;font-weight:600;color:#ddd;margin:6px 8px}.speed button{display:flex;justify-content:space-between;align-items:center;width:100%;height:32px;border:0;border-radius:8px;background:transparent;text-align:left;padding:0 8px}.speed button:hover{background:rgba(255,255,255,.16)}
        @media(max-width:700px){.panel{padding:8px 9px;border-radius:16px}.bar,.transport,.options{gap:5px}button{width:30px;height:30px}.play{width:36px;height:36px}.time{font-size:12px;min-width:34px}.volume{width:50px}}
        @media(max-width:450px){.volume{display:none}.transport button:not(.play){display:none}.time{min-width:25px}.bar{gap:4px}.panel{left:5px;right:5px;bottom:5px}}
        @media(prefers-reduced-motion:reduce){.panel{transition:none}}@media(prefers-reduced-transparency:reduce){.panel,.speed{background:#202024;-webkit-backdrop-filter:none;backdrop-filter:none}}
        </style>
        <section class="panel" aria-label="Video playback controls">
        <div class="heading"><div class="eyebrow">Now Playing</div><div class="title"></div></div>
        <div class="bar">
          <div class="transport"><button data-action="back" aria-label="Back 10 seconds" title="Back 10 seconds">↶10</button><button data-action="play" class="play" aria-label="Pause" title="Pause">Ⅱ</button><button data-action="forward" aria-label="Forward 10 seconds" title="Forward 10 seconds">10↷</button></div>
          <span class="time" data-role="elapsed">0:00</span><input class="seek" aria-label="Playback position" data-role="seek" type="range" min="0" max="1000" step="1" value="0"><span class="time duration" data-role="duration">0:00</span>
          <div class="options"><button data-action="mute" aria-label="Mute" title="Mute" class="small"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M3 9h4l5-4v14l-5-4H3z" fill="currentColor" stroke="none"/><path class="sound-waves" d="M15.5 9a4.2 4.2 0 0 1 0 6m2.5-8.5a7.7 7.7 0 0 1 0 11"/><path class="muted-mark" d="m16 9 5 6m0-6-5 6"/></svg></button><div class="volume"><input aria-label="Volume" data-role="volume" type="range" min="0" max="1" step=".01"></div>
          <button data-action="speed" class="return" aria-label="Playback speed" title="Playback speed" aria-expanded="false">⚙</button><button data-action="return" class="return" aria-label="Exit fullscreen player" title="Exit fullscreen player (Esc)">↗</button></div>
        </div><div class="speed" hidden><h3>Playback Speed</h3><button data-rate="2">2x <span></span></button><button data-rate="1.5">1.5x <span></span></button><button data-rate="1.25">1.25x <span></span></button><button data-rate="1">1x <span></span></button><button data-rate=".5">0.5x <span></span></button></div></section>`;
        const panel=shadow.querySelector('.panel'),seek=shadow.querySelector('[data-role=seek]'),volume=shadow.querySelector('[data-role=volume]'),play=shadow.querySelector('[data-action=play]'),mute=shadow.querySelector('[data-action=mute]');
        const speed=shadow.querySelector('.speed'),gear=shadow.querySelector('[data-action=speed]');
        shadow.querySelector('.title').textContent=(document.title||'Video').trim().slice(0,140);
        let timer=0,seekTimer=0,scrubbing=false,hover=false,desiredSeek=null;
        const duration=()=>Number.isFinite(v.duration)&&v.duration>0?v.duration:0;
        const fmt=n=>{n=Math.max(0,Math.floor(Number.isFinite(n)?n:0));return Math.floor(n/60)+':'+String(n%60).padStart(2,'0');};
        const show=()=>{panel.classList.remove('hidden');clearTimeout(timer);if(!v.paused&&!hover&&!scrubbing&&speed.hidden&&!shadow.activeElement)timer=setTimeout(()=>panel.classList.add('hidden'),2800);};
        const update=()=>{const d=duration();play.textContent=v.paused?'▶':'Ⅱ';play.setAttribute('aria-label',v.paused?'Play':'Pause');play.title=play.getAttribute('aria-label');const silent=v.muted||v.volume===0;mute.dataset.muted=String(silent);mute.setAttribute('aria-label',silent?'Unmute':'Mute');mute.title=mute.getAttribute('aria-label');mute.setAttribute('aria-pressed',String(silent));volume.value=v.muted?0:v.volume;seek.disabled=!d;const position=desiredSeek===null?v.currentTime:desiredSeek;if(!scrubbing)seek.value=d?Math.round(position/d*1000):0;seek.style.setProperty('--progress',(Number(seek.value)/10)+'%');volume.style.setProperty('--progress',(Number(volume.value)*100)+'%');shadow.querySelector('[data-role=elapsed]').textContent=fmt(position);shadow.querySelector('[data-role=duration]').textContent=d?'-'+fmt(d-position):'Live';for(const b of speed.querySelectorAll('[data-rate]'))b.querySelector('span').textContent=Number(b.dataset.rate)===v.playbackRate?'✓':'';};
        const events=['timeupdate','durationchange','volumechange','ratechange','play','pause','ended','seeked'];
        function eventUpdate(e){if(!scrubbing&&desiredSeek!==null&&!v.seeking&&Math.abs(v.currentTime-desiredSeek)<.15&&(e.type==='seeked'||e.type==='timeupdate')){clearTimeout(seekTimer);desiredSeek=null;}update();if(e.type==='play'||e.type==='pause'||e.type==='ended')show();}
        for(const e of events)v.addEventListener(e,eventUpdate);
        const skip=n=>{if(duration())v.currentTime=Math.max(0,Math.min(duration(),v.currentTime+n));};
        shadow.addEventListener('click',e=>{const b=e.target.closest('button');if(!b)return;const a=b.dataset.action;if(b.dataset.rate){v.playbackRate=Number(b.dataset.rate);speed.hidden=true;gear.setAttribute('aria-expanded','false');update();show();return;}if(!a)return;e.stopPropagation();switch(a){case 'play':v.paused?v.play().catch(()=>{}):v.pause();break;case 'back':skip(-10);break;case 'forward':skip(10);break;case 'mute':if(v.volume===0){v.volume=.5;v.muted=false;}else v.muted=!v.muted;break;case 'speed':speed.hidden=!speed.hidden;gear.setAttribute('aria-expanded',String(!speed.hidden));break;case 'return':if(e.isTrusted){state.returnRequested=true;return;}break;}update();show();});
        const commitSeek=()=>{if(desiredSeek===null)return;clearTimeout(seekTimer);try{v.currentTime=desiredSeek;}catch(_){desiredSeek=null;}seekTimer=setTimeout(()=>{if(!scrubbing){desiredSeek=null;update();}},3000);update();show();};
        seek.addEventListener('pointerdown',()=>{scrubbing=true;clearTimeout(seekTimer);show();});
        seek.addEventListener('input',()=>{if(duration()){desiredSeek=Number(seek.value)*duration()/1000;update();if(!scrubbing)commitSeek();}});
        const finishSeek=()=>{if(scrubbing){scrubbing=false;commitSeek();}show();};
        seek.addEventListener('change',finishSeek);seek.addEventListener('pointerup',finishSeek);
        seek.addEventListener('pointercancel',()=>{scrubbing=false;desiredSeek=null;update();show();});
        volume.addEventListener('input',()=>{v.muted=false;v.volume=Number(volume.value);update();show();});
        panel.addEventListener('pointerenter',()=>{hover=true;show();});panel.addEventListener('pointerleave',()=>{hover=false;show();});
        shadow.addEventListener('focusin',show);shadow.addEventListener('focusout',()=>setTimeout(show,0));
        v.addEventListener('pointermove',show);v.addEventListener('pointerdown',show);document.addEventListener('keydown',show,true);
        state.cleanup=()=>{clearTimeout(timer);clearTimeout(seekTimer);for(const e of events)v.removeEventListener(e,eventUpdate);v.removeEventListener('pointermove',show);v.removeEventListener('pointerdown',show);document.removeEventListener('keydown',show,true);overlay.remove();};
        state.overlay=overlay;document.documentElement.appendChild(overlay);update();show();
        return 'ready';
        """;
    internal static string Restore(string token)=>$$$"""
        const key={{{JsonSerializer.Serialize(token)}}};
        const state=window[key];
        if(state&&typeof state.restore==='function')state.restore();
        return 'restored';
        """;
    internal static string Check(string token)=>$$$"""
        const state=window[{{{JsonSerializer.Serialize(token)}}}],v=state?.video;
        if(!(v instanceof HTMLVideoElement)||!v.isConnected||v.ownerDocument!==document||v.mediaKeys||v.disablePictureInPicture||v.hasAttribute('disablepictureinpicture')||v.getAttribute(state.marker)!==state.key)return 'lost';
        if(state.returnRequested)return 'return-requested';return v.paused||v.ended?'paused':'playing';
        """;
}

internal sealed partial class Tab
{
    internal bool MediaDetached{get;private set;}
    internal long MediaDocumentEpoch=>_searchCompatibility?.DocumentCommitEpoch??0;
    internal Action? BeforeMediaViewRelease;
    internal void DetachMediaHost(Control target){
        MediaDetached=true;
        Host.Parent=target;Host.Dock=DockStyle.Fill;Host.Visible=true;
        Kit.WKViewWindowAncestryDidChange(View);Kit.WKViewSetIsInWindow(View,true);Kit.ShowWindow(Window,8);
        SyncViewport(true);
    }
    internal void RestoreMediaHost(Control target,DockStyle dock,Rectangle bounds){
        MediaDetached=false;
        if(Host.IsDisposed||target.IsDisposed)return;
        Host.Parent=target;Host.Dock=dock;if(dock==DockStyle.None)Host.Bounds=bounds;
        if(View!=0){
            Kit.WKViewWindowAncestryDidChange(View);
            bool present=_presented==true;_presented=null;SetPresented(present);
        }
    }
}

internal sealed partial class Browser
{
    private sealed class MediaSession(Tab tab,nint page,int generation,string url,string token){
        internal readonly Tab Tab=tab;internal readonly nint Page=page;
        internal readonly int Generation=generation;internal readonly long DocumentEpoch=tab.MediaDocumentEpoch;internal readonly string Url=url,Token=token;
        internal MediaFloatingWindow? Window;
        internal bool VideoOnly,OwnsFullscreen,Ending;
        internal nint StartRequest;internal bool Starting=true;internal readonly long StartDeadline=Environment.TickCount64+5000;
    }
    private MediaSession? _mediaSession;
    private Tab? _mediaProbeTab;
    private nint _mediaRequest;
    private long _mediaNext,_mediaRequestDeadline;
    private bool _mediaPlaying;

    private bool MediaCurrent(MediaSession s)=>!_closing&&!IsDisposed&&_items.Contains(s.Tab)&&s.Tab.Page==s.Page&&s.Tab.ViewGeneration==s.Generation&&s.Tab.MediaDocumentEpoch==s.DocumentEpoch&&!s.Tab.RendererStopped;
    private bool EligiblePageMedia(Tab? tab)=>tab!=null&&!tab.ShowsSharedStart&&tab.Page!=0&&!tab.RendererStopped&&ActiveVideo is null&&!ReaderViewIsOpen&&!_showOverview&&_websiteFullscreen is null;
    private bool MediaAvailable(Tab tab)=>_mediaProbeTab==tab&&_mediaPlaying&&EligiblePageMedia(tab);
    private bool MediaOpen(Tab tab)=>_mediaSession?.Tab==tab;
    private void UpdateMediaPresentation(){
        try{UpdateMediaPresentationCore();}
        catch(Exception){
            PageMediaPresentation.Cancel(_mediaRequest);_mediaRequest=0;_mediaNext=Environment.TickCount64+1300;
            if(_mediaSession!=null){try{EndMediaPresentation(false);}catch(Exception){}}
            _mediaPlaying=false;_toolbar.SetMediaAvailable(false);
        }
    }
    private void UpdateMediaPresentationCore()
    {
        if(_mediaSession is {} session && (!MediaCurrent(session)||(session.Starting&&Environment.TickCount64>=session.StartDeadline)||(session.Window==null&&session.Tab!=_active))){EndMediaPresentation();return;}
        if(_mediaSession is {Ending:true})return;
        var tab=_active;
        if(!EligiblePageMedia(tab) || tab!=_mediaProbeTab){
            PageMediaPresentation.Cancel(_mediaRequest);_mediaRequest=0;_mediaPlaying=false;_mediaProbeTab=EligiblePageMedia(tab)?tab:null;_mediaNext=0;
            _toolbar.SetMediaAvailable(false);
        }
        if(_mediaRequest!=0&&Environment.TickCount64>=_mediaRequestDeadline){PageMediaPresentation.Cancel(_mediaRequest);_mediaRequest=0;}
        if(_mediaSession is {VideoOnly:true,Starting:false}){if(tab==_mediaSession.Tab)_toolbar.SetMediaAvailable(true);return;}
        if(_mediaRequest!=0 || Environment.TickCount64<_mediaNext)return;
        _mediaNext=Environment.TickCount64+(_mediaSession is {VideoOnly:false,Starting:false}?200:1300);
        var target=_mediaSession?.Tab??_mediaProbeTab;
        if(target is null || target.Page==0 || NativePageScrollIsHot())return;
        nint page=target.Page;int generation=target.ViewGeneration;
        var existing=_mediaSession;
        if(existing?.Starting==true)return;
        _mediaRequestDeadline=Environment.TickCount64+3500;
        _mediaRequest=PageMediaPresentation.Run(page,existing!=null?PageMediaPresentation.Check(existing.Token):PageMediaPresentation.Probe,raw=>{
            _mediaRequest=0;
            if(IsDisposed||_closing||target.Page!=page||target.ViewGeneration!=generation)return;
            if(existing!=null && ReferenceEquals(_mediaSession,existing)){
                if(raw=="return-requested"){RequestEndMediaPresentation();return;}if(raw=="lost"||raw==""){RequestEndMediaPresentation();return;}
            }
            if(target==_active && target==_mediaProbeTab){_mediaPlaying=raw is "playing" or "paused";_toolbar.SetMediaAvailable(_mediaPlaying);}
        });
    }
    private void ToggleMediaPictureInPicture(){
        if(_mediaSession is {} session){
            if(!session.Starting&&session.Window==null&&session.Tab==_active){var source=session.Tab;RequestEndMediaPresentation(()=>StartMediaPresentation(source,true,true));}
            else EndMediaPresentation();
            return;
        }
        if(_active is {} tab && MediaAvailable(tab))StartMediaPresentation(tab,floating:true);
    }
    private void ToggleCustomMediaPlayer(Tab tab){
        if(_mediaSession?.Tab==tab){RequestEndMediaPresentation();return;}
        if(MediaAvailable(tab))StartMediaPresentation(tab,floating:false);
    }
    private void StartMediaPresentation(Tab tab,bool floating,bool transition=false)
    {
        if(_mediaSession!=null)EndMediaPresentation();
        if((!transition&&!MediaAvailable(tab))||tab!=_active||!EligiblePageMedia(tab))return;
        string url=Kit.ReadUrl(tab.Page);
        var s=new MediaSession(tab,tab.Page,tab.ViewGeneration,url,"scarMedia"+Guid.NewGuid().ToString("N"));
        _mediaSession=s;s.VideoOnly=floating;
        tab.BeforeMediaViewRelease=()=>{if(ReferenceEquals(_mediaSession,s))EndMediaPresentation(false);};
        void BeginPlayer(){if(!ReferenceEquals(_mediaSession,s)||!MediaCurrent(s)||tab!=_active){EndMediaPresentation();return;}
        try{s.StartRequest=PageMediaPresentation.Run(s.Page,(floating?PageMediaPresentation.StartPip(s.Token):PageMediaPresentation.Start(s.Token)),raw=>{
            s.StartRequest=0;
            if(!ReferenceEquals(_mediaSession,s)||!MediaCurrent(s)||tab!=_active||raw!="ready"){
                if(ReferenceEquals(_mediaSession,s)){EndMediaPresentation();if(!Program.IsAutomatedFixture&&tab==_active&&MediaCurrent(s)){var reason=raw switch{"frame-access-unavailable"=>"This video does not allow picture-in-picture frame access.","layout-unavailable"=>"The website player layout cannot be isolated safely.","no-video"=>"No supported video is available on this page.",_=>"The video player could not start. Try playing the video before opening it."};BeginInvoke((Action)(()=>ScarfariDialog.Notice(this,reason,"Video player")));}}return;
            }
            s.Starting=false;
            if(floating)FloatMediaSession(s);else EnterDedicatedFullscreen(s);
        });}catch(Exception){EndMediaPresentation();}}
        if(floating)BeginPlayer();else CoverMediaCurtain(BeginPlayer);
    }
    private void FloatMediaSession(MediaSession s){
        if(!ReferenceEquals(_mediaSession,s)||!MediaCurrent(s)||s.Window!=null)return;
        try{
            var w=new MediaFloatingWindow(()=>EndMediaPresentation(true),()=>EndMediaPresentation(true,selectSource:true),command=>SendPipCommand(s,command));s.Window=w;
            w.FormClosing+=(_,e)=>{if(ReferenceEquals(_mediaSession,s)){e.Cancel=true;BeginInvoke((Action)EndMediaPresentation);}};
            w.StartPosition=FormStartPosition.Manual;
            var screen=Screen.FromControl(this).WorkingArea;
            w.Location=Program.IsAutomatedFixture?new Point(SystemInformation.VirtualScreen.Right+4096,SystemInformation.VirtualScreen.Top):new Point(screen.Right-w.Width-16,screen.Bottom-w.Height-16);
            w.Show();
            StartPipFrames(s);
        }catch{EndMediaPresentation();}
    }
    private void EndMediaForTab(Tab tab){if(_mediaSession?.Tab==tab)EndMediaPresentation(false);if(_mediaProbeTab==tab){PageMediaPresentation.Cancel(_mediaRequest);_mediaRequest=0;_mediaProbeTab=null;_mediaPlaying=false;_mediaNext=0;_toolbar.SetMediaAvailable(false);}}
    private void EndMediaPresentation()=>EndMediaPresentation(true);
    private void EndMediaPresentation(bool refresh,bool selectSource=false,bool keepCurtain=false)
    {
        if(_mediaSession is not {} s)return;
        if(!keepCurtain)CancelMediaCurtain();
        _mediaSession=null;s.Tab.BeforeMediaViewRelease=null;PageMediaPresentation.Cancel(s.StartRequest);s.StartRequest=0;
        if(selectSource&&refresh&&!_closing&&!IsDisposed&&_active!=s.Tab&&_items.Contains(s.Tab))SelectTab(s.Tab);
        PageMediaPresentation.Cancel(_mediaRequest);_mediaRequest=0;_mediaNext=0;
        if(s.Tab.Page==s.Page&&s.Tab.ViewGeneration==s.Generation&&s.Page!=0&&!s.Tab.RendererStopped){
            try{PageMediaPresentation.RunDetached(s.Page,PageMediaPresentation.Restore(s.Token));}catch{}
        }
        StopPipFrames();if(s.Window is {} w){w.Close();w.Dispose();}
        if(!s.VideoOnly&&!_closing&&!IsDisposed&&_fullscreen){if(s.OwnsFullscreen)SetFullscreen(false);else ApplyFullscreenChrome(false);}

        _mediaPlaying=false;_toolbar.SetMediaAvailable(false);
        if(refresh&&!_closing&&!IsDisposed){if(selectSource&&_active!=s.Tab&&_items.Contains(s.Tab))SelectTab(s.Tab);else UpdatePagePresentation();}
    }
    private void UpdateMediaPlaceholder(){ /* Video-only placeholder is in the source document. */ }
}
