using System.Runtime.InteropServices;

internal static class WebsiteAppearance
{
    // The pinned Win port exposes native dark preference separately. This
    // launcher installs an early fallback for visibly light websites only.
    private static readonly Lazy<string> YouTubeAdFilter = new(() => {
        using var stream = typeof(WebsiteAppearance).Assembly.GetManifestResourceStream("Scarfari.YouTubeAdFilter.js");
        if (stream is null) return "";
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });
    internal static void Configure(IntPtr pageConfig, bool youtubeAdFilter=false)
    {
        // In the isolated browsing build, keep the site's own colors instead
        // of repainting every document through a full-window inversion layer.
        var nativeColors = SystemInformation.HighContrast || Environment.GetEnvironmentVariable("SCARFARI_QA_SKIP_FORCED_PAGE_FILTER") == "1" ||
            Environment.GetEnvironmentVariable("SCARFARI_ISOLATED_PREVIEW") == "1" &&
            Environment.GetEnvironmentVariable("SCARFARI_QA_FORCE_PAGE_FILTER") != "1";
        var lightVideo = Environment.GetEnvironmentVariable("SCARFARI_WIN_LIGHT_VIDEO") == "1";
        var slimScrollbars = !SystemInformation.HighContrast;
        var fullscreenCursor = WebsiteFullscreenBridge.CursorHidingEnabled;
        var controller = WKUserContentControllerCreate();
        if (controller == IntPtr.Zero) return;
        var source = Kit.WKStringCreateWithUTF8CString((slimScrollbars ? RootScrollbarStyle : "") + (fullscreenCursor ? FullscreenCursorStyle : "") + (youtubeAdFilter ? YouTubeAdFilter.Value + "\n" : "") + (lightVideo ? VideoStyle : "") + (nativeColors ? "" : Script));
        var script = IntPtr.Zero;
        try {
            if (source == IntPtr.Zero) return;
            script = WKUserScriptCreateWithSource(source,0,true);
            if (script == IntPtr.Zero) return;
            WKUserContentControllerAddUserScript(controller,script);
            WKPageConfigurationSetUserContentController(pageConfig,controller);
        } finally {
            Kit.Release(script);
            Kit.Release(source);
            Kit.Release(controller);
        }
    }

    [DllImport("WebKit2.dll")] private static extern IntPtr WKUserContentControllerCreate();
    [DllImport("WebKit2.dll")] private static extern void WKPageConfigurationSetUserContentController(IntPtr config,IntPtr controller);
    [DllImport("WebKit2.dll")] private static extern IntPtr WKUserScriptCreateWithSource(IntPtr source,int injectionTime,
        [MarshalAs(UnmanagedType.I1)] bool mainFrameOnly);
    [DllImport("WebKit2.dll")] private static extern void WKUserContentControllerAddUserScript(IntPtr controller,IntPtr script);

    // Style only the document viewport. Leave nested scroll panes and inputs
    // to the site, keep native scrolling/dragging, and honor forced colors.
    private const string RootScrollbarStyle = """
        (() => {
            if (!['http:', 'https:'].includes(location.protocol)) return;
            // YouTube styles the viewport through body and can use a theme
            // independent of Windows. Keep the rules off nested elements.
            const youtube=['youtube.com','www.youtube.com','m.youtube.com'].includes(location.hostname);
            const css = `
                @media (forced-colors: none) {
                    :root { scrollbar-width:auto !important; scrollbar-color:auto !important; }
                    :root {
                        --sc-viewport-rail:#ececef;
                        --sc-viewport-thumb:rgba(53,63,82,.48);
                        --sc-viewport-thumb-active:rgba(37,48,70,.68);
                    }
                    ${youtube?'@media all':'@media (prefers-color-scheme: dark)'} {
                        ${youtube?':root[dark]':':root'} {
                            --sc-viewport-rail:#232326;
                            --sc-viewport-thumb:rgba(229,233,245,.47);
                            --sc-viewport-thumb-active:rgba(241,245,255,.70);
                        }
                    }
                    :root::-webkit-scrollbar, :root::-webkit-scrollbar-corner {
                        width:9px !important; height:9px !important;
                        background:var(--sc-viewport-rail) !important;
                    }
                    :root::-webkit-scrollbar-track, :root::-webkit-scrollbar-track-piece {
                        background:var(--sc-viewport-rail) !important; border:0 !important;
                        box-shadow:none !important;
                    }
                    :root::-webkit-scrollbar-button { display:none !important; }
                    :root::-webkit-scrollbar-thumb {
                        background:var(--sc-viewport-thumb) !important; border:2px solid transparent !important;
                        background-clip:padding-box !important; border-radius:10px !important;
                        min-height:20px; min-width:20px;
                    }
                    :root::-webkit-scrollbar-thumb:hover, :root::-webkit-scrollbar-thumb:active {
                        background-color:var(--sc-viewport-thumb-active) !important;
                    }
                }`;
            function install() {
                if(!document.head) return false;
                const style=document.createElement('style');
                style.textContent=youtube ? css.replaceAll(':root::-webkit-',':is(html:root,html:root > body)::-webkit-') : css;
                document.head.appendChild(style);
                return true;
            }
            if(!install()){
                const observer=new MutationObserver(()=>{if(install())observer.disconnect();});
                observer.observe(document,{childList:true,subtree:true});
                document.addEventListener('DOMContentLoaded',()=>observer.disconnect(),{once:true});
            }
        })();
        """;

    // Match Meridian: hide only over a playing fullscreen video after two
    // seconds, and reveal on real input, pause, exit or focus loss.
    private const string FullscreenCursorStyle = """
        (() => {
            if (!['http:', 'https:'].includes(location.protocol)) return;
            const attr='data-scarfari-fullscreen-cursor-idle';
            const selectors=[':fullscreen',':-webkit-full-screen'];
            let timer=0, hidden=null, playing=null, style=null, last=0, point=null;
            const target=()=>document.fullscreenElement||document.webkitFullscreenElement;
            function reveal(){
                if(hidden)hidden.removeAttribute(attr);
                hidden=null;
            }
            function install(){
                if(style?.isConnected)return true;
                if(!document.head)return false;
                style=document.createElement('style');
                style.textContent=selectors.map(p=>{
                    const scope=p+'['+attr+']:is(*,#sc-cursor#sc-cursor#sc-cursor)';
                    return scope+','+scope+' * {cursor:none !important;}';
                }).join('\n');
                document.head.appendChild(style);
                return true;
            }
            const isPlaying=v=>!v.paused&&!v.ended&&v.readyState>=2&&v.videoWidth>0;
            function reconcile(){
                const fs=target();
                if(!fs||document.hidden||!document.hasFocus()){reset();return;}
                if(timer)clearTimeout(timer);timer=0;
                const video=fs.localName==='video' ? (isPlaying(fs)?fs:null) :
                    Array.from(fs.querySelectorAll('video')).find(v=>isPlaying(v)&&v.clientWidth>0&&v.clientHeight>0);
                const now=performance.now();
                if(playing!==video){playing=video;last=now;}
                if(!video){reveal();return;}
                const remaining=2000-(now-last);
                if(remaining>0){reveal();timer=setTimeout(reconcile,Math.ceil(remaining));return;}
                if(hidden!==fs&&install()){reveal();fs.setAttribute(attr,'');hidden=fs;}
            }
            function reset(){reveal();playing=null;point=null;if(timer)clearTimeout(timer);timer=0;}
            function activity(){last=performance.now();reveal();reconcile();}
            function onInput(e){
                if(!e.isTrusted||!target())return;
                if(e.type==='pointermove'||e.type==='mousemove'){
                    const next=e.screenX+':'+e.screenY;
                    if(next===point)return;
                    point=next;
                }
                activity();
            }
            for(const event of ['fullscreenchange','webkitfullscreenchange'])
                document.addEventListener(event,()=>{point=null;activity();},true);
            for(const event of ['playing','play','pause','ended','loadeddata','seeked','waiting','emptied'])
                document.addEventListener(event,reconcile,true);
            for(const event of ['pointermove','mousemove','pointerdown','click','wheel','keydown'])
                document.addEventListener(event,onInput,{capture:true,passive:true});
            document.addEventListener('visibilitychange',reconcile);
            window.addEventListener('focus',activity);
            window.addEventListener('blur',reset);
            window.addEventListener('pagehide',reset);
        })();
        """;

    // Leave player controls, resolution and playback timing to the site.
    // Avoid repainting the blurred thumbnails underneath the moving video.
    private const string VideoStyle = """
        (() => {
            if (location.protocol !== 'https:' || !['www.youtube.com','youtube.com','m.youtube.com'].includes(location.hostname)) return;
            function install() {
                if (!document.head) return false;
                const style = document.createElement('style');
                style.textContent = `
                    #cinematics, #cinematics-container { display:none !important }
                    ytd-watch-flexy #player-container-background-image,
                    ytd-watch-flexy .player-container-background-image,
                    ytd-watch-flexy .contribYtLightShapeStaticWashLight {
                        filter:none !important;
                        visibility:hidden !important;
                    }
                    ytd-watch-flexy ytd-comment-thread-renderer {
                        content-visibility:auto;
                        contain-intrinsic-block-size:auto 112px;
                    }
                    ytd-watch-flexy #related ytd-compact-video-renderer {
                        content-visibility:auto;
                        contain-intrinsic-block-size:auto 100px;
                    }`;
                document.head.appendChild(style);
                return true;
            }
            // Inject before the player is laid out, even on a cold navigation.
            if (!install()) {
                const observer=new MutationObserver(() => {
                    if(install()) observer.disconnect();
                });
                observer.observe(document,{childList:true,subtree:true});
                document.addEventListener('DOMContentLoaded',()=>observer.disconnect(),{once:true});
            }
        })();
        """;

    private const string Script = """
        (() => {
            if (!/^https?:$/.test(location.protocol) || matchMedia('(forced-colors: active)').matches) return;
            // YouTube themes its own player, including SVG controls and captions.
            if (/(^|\.)(youtube\.com|youtube-nocookie\.com)$/.test(location.hostname)) return;
            const inversion = 'invert(1) hue-rotate(180deg)';
            const selector = 'img,video,canvas,svg image,iframe,object,embed';
            const preserved = new Map();
            let fallback = false, queued = false, saved, observer;
            function property(node, key) {
                return [node.style.getPropertyValue(key),node.style.getPropertyPriority(key)];
            }
            function restore(node,key,pair) {
                if (pair[0]) node.style.setProperty(key,...pair);
                else node.style.removeProperty(key);
            }
            function backdrop(node) {
                const c = getComputedStyle(node).backgroundColor;
                const match = c.match(/^rgba?\(\s*([.\d]+),\s*([.\d]+),\s*([.\d]+)(?:,\s*([.\d]+))?\s*\)$/);
                if (!match || (match[4] !== undefined && Number(match[4]) < .55)) return null;
                return .2126*match[1] + .7152*match[2] + .0722*match[3];
            }
            function preserve(node) {
                if (preserved.has(node) || !node.style) return;
                const original = getComputedStyle(node).filter;
                preserved.set(node,property(node,'filter'));
                node.style.setProperty('filter',(original === 'none' ? '' : original+' ')+inversion,'important');
            }
            function preserveNewMedia(records) {
                if (!fallback) return;
                for (const record of records) for (const node of record.addedNodes) {
                    if (!(node instanceof Element)) continue;
                    if (node.matches(selector)) preserve(node);
                    node.querySelectorAll(selector).forEach(preserve);
                }
                for (const node of preserved.keys()) if (!node.isConnected) {
                    restore(node,'filter',preserved.get(node));
                    preserved.delete(node);
                }
            }
            function update() {
                const root=document.documentElement, body=document.body;
                if (!root || !body) return;
                const shade=backdrop(body) ?? backdrop(root) ?? 255;
                const light=matchMedia('(prefers-color-scheme: dark)').matches && shade>159;
                if (light && !fallback) {
                    fallback=true;
                    saved=[property(root,'filter'),property(root,'background-color')];
                    const original=getComputedStyle(root).filter;
                    if (backdrop(root) === null) root.style.setProperty('background-color','#f4f4f4','important');
                    root.style.setProperty('filter',(original==='none'?'':original+' ')+inversion,'important');
                    root.dataset.scarfariDark='fallback';
                    root.querySelectorAll(selector).forEach(preserve);
                    observer=new MutationObserver(preserveNewMedia);
                    observer.observe(body,{childList:true,subtree:true});
                } else if (!light && fallback) {
                    fallback=false;
                    observer.disconnect();
                    restore(root,'filter',saved[0]);
                    restore(root,'background-color',saved[1]);
                    delete root.dataset.scarfariDark;
                    for (const [node,pair] of preserved) restore(node,'filter',pair);
                    preserved.clear();
                }
            }
            function reconsider() {
                if (queued) return;
                queued=true;
                requestAnimationFrame(() => {queued=false;update();});
            }
            function start() {
                reconsider();
                setTimeout(reconsider,450);
                setTimeout(reconsider,1500);
            }
            if (document.readyState === 'loading') addEventListener('DOMContentLoaded',start,{once:true});
            else start();
            addEventListener('load',reconsider,{once:true});
            matchMedia('(prefers-color-scheme: dark)').addEventListener('change',reconsider);
        })();
        """;
}
