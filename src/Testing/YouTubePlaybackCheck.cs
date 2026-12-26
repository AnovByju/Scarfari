using System.Runtime.InteropServices;

internal sealed class YouTubePlaybackCheck
{
    private const string PublicVideo = "https://www.youtube.com/watch?v=aqz-KE-bpKQ";
    internal bool Accelerated { get; }
    internal bool MiniBrowserMedia { get; }
    internal YouTubePlaybackCheck(bool accelerated, bool miniBrowserMedia)
    {
        Accelerated = accelerated;
        MiniBrowserMedia = miniBrowserMedia;
    }
    private readonly System.Diagnostics.Stopwatch _clock = new();
    private long? _firstDocument, _firstPlayer, _firstFrame;
    private long _lastSample;
    private int _maxUiGap;
    private static string FormatTiming(long? value) => value is long ms ? $"{ms}ms" : "not observed";
    private string Report() => $"Rendering request: {(Accelerated ? "accelerated" : "stable")}; " +
        $"MiniBrowser media={MiniBrowserMedia}; first document sample={FormatTiming(_firstDocument)}; " +
        $"first video element={FormatTiming(_firstPlayer)}; " +
        $"first decoded video data={FormatTiming(_firstFrame)}; " +
        $"max shell timer gap={_maxUiGap}ms; changed viewport samples={_changedPixels}/240; debug panel={_panelFps??"off"}{Environment.NewLine}Live YouTube status: {_lastState}";
    private readonly int _height = int.TryParse(Environment.GetEnvironmentVariable("SCARFARI_CHECK_YOUTUBE_HEIGHT"),out var height) &&
        height is 144 or 240 or 360 or 480 or 720 or 1080 or 1440 or 2160 ? height : 0;
    private int _changedPixels=-1;
    private Color[]? _priorPixels;
    private void SamplePlayer(Tab tab,string title)
    {
        // Two small grids from the QA player bounds, never the desktop or a browsing tab.
        if (_changedPixels>=0 || _height==0 || (_priorPixels is not null && !Passed) ||
            !title.Contains($"|viewportVideoHeight={_height}|") ||
            !title.Contains("|advanced=true|")) return;
        var bounds=title.Split("|rect=").Last().Split('|')[0].Split(',');
        if(bounds.Length!=4 || !bounds.All(value=>int.TryParse(value,out var n)&&n>=0&&n<=1000))return;
        var box=Array.ConvertAll(bounds,int.Parse);
        if(box[2]-box[0]<100 || box[3]-box[1]<100)return;
        using var image=tab.CaptureResizeFrame();
        if(image is null)return;
        var pixels=new Color[240];
        int changed=0;
        for(int i=0;i<pixels.Length;i++){
            int x=(int)(image.Width*(box[0]+(box[2]-box[0])*(.15+.7*(i%20)/19))/1000);
            int y=(int)(image.Height*(box[1]+(box[3]-box[1])*(.15+.7*(i/20)/11))/1000);
            Color c=pixels[i]=image.GetPixel(x,y);
            if(_priorPixels is {} prior && Math.Abs(c.R-prior[i].R)+Math.Abs(c.G-prior[i].G)+Math.Abs(c.B-prior[i].B)>36)changed++;
        }
        if(_priorPixels is not null)_changedPixels=changed;
        _priorPixels=pixels;
    }
    private readonly int _sampleSeconds = int.TryParse(Environment.GetEnvironmentVariable("SCARFARI_CHECK_YOUTUBE_SECONDS"), out var seconds) ? Math.Clamp(seconds, 4, 60) : 4;
    private bool Passed => (Environment.GetEnvironmentVariable("SCARFARI_QA_YOUTUBE_AD_FILTER")!="1" || _lastState.Contains("|filterActive=true|")) && (_height == 0 ? _lastState.Contains("advanced=true") && _lastState.Contains("|naturalSample=true|") : _lastState.Contains("|verifiedHeight=" + _height + "|", StringComparison.Ordinal));
    private bool _loaded;
    private string _lastState = "No player result";
    private string? _panelFps;
    private int _ticks;
    internal (string Text, int Exit)? Tick(Tab tab, string? panelFps)
    {
        if (!_loaded) {
            _loaded=true;
            _clock.Start();
            var clip=Environment.GetEnvironmentVariable("SCARFARI_QA_YOUTUBE_VIDEO_ID");
            tab.Load(clip is { Length: 11 } && clip.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_')
                ? "https://www.youtube.com/watch?v="+clip
                : Environment.GetEnvironmentVariable("SCARFARI_QA_YOUTUBE_CLIP")=="corridor" ? "https://www.youtube.com/watch?v=GZVfNMVYYRY" : PublicVideo);
            return null;
        }
        if(panelFps is not null)_panelFps=panelFps;
        long now = _clock.ElapsedMilliseconds;
        if (!Passed) QaPlaybackActivity.Report(_height == 0 ? "YouTube playback" : "YouTube "+_height+"p playback", _firstFrame is null ? "Waiting for the first decoded frame" : "Measuring decoded resolution and frame count");
        _maxUiGap = Math.Max(_maxUiGap, (int)(now - _lastSample));
        _lastSample = now;
        var address = Kit.ReadUrl(tab.Page);
        if (Uri.TryCreate(address,UriKind.Absolute,out var uri) &&
            uri.Host is "consent.youtube.com" or "consent.google.com" or "accounts.google.com")
            return ("Inconclusive: YouTube routed the clean browser to consent or sign-in. No account or consent action taken.",3);
        if (now >= (47000 + (_sampleSeconds - 4) * 1000))
            return (Report(), Passed ? 0 : 3);
        if (++_ticks % 4 != 0 || !Uri.TryCreate(address,UriKind.Absolute,out var watch) ||
            watch.Host != "www.youtube.com" || watch.AbsolutePath != "/watch") return null;
        string title=Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page));
        if (title.StartsWith("SCARFARI-YT|",StringComparison.Ordinal)) {
            _lastState=title;
            _firstDocument ??= now;
            if (title.Contains("|ready=", StringComparison.Ordinal)) _firstPlayer ??= now;
            if (title.Contains("|frame=true", StringComparison.Ordinal)) _firstFrame ??= now;
            SamplePlayer(tab,title);
            if (title.Contains("blocked=") || Passed) return (Report(), title.Contains("blocked=") ? 3 : 0);
        }
        var script=Kit.WKStringCreateWithUTF8CString(Probe.Replace("TARGET_HEIGHT", _height.ToString(System.Globalization.CultureInfo.InvariantCulture)).Replace("SAMPLE_SECONDS", _sampleSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)).Replace("CHECK_AD_FILTER",Environment.GetEnvironmentVariable("SCARFARI_QA_YOUTUBE_AD_FILTER")=="1"?"true":"false"));
        try { WKPageEvaluateJavaScriptInMainFrame(tab.Page,script,IntPtr.Zero,s_js); }
        finally { Kit.Release(script); }
        return null;
    }

    private const string Probe = """
    (() => {
        let filter = '';
        if(CHECK_AD_FILTER){
            try {
                const sample=JSON.parse('{"videoDetails":{"videoId":"fixture"},"playabilityStatus":{"status":"OK"},"adSlots":[1],"streamingData":{"formats":[1]}}');
                filter='|filterActive='+(!Object.prototype.hasOwnProperty.call(sample,'adSlots') && sample.streamingData.formats[0]===1)+'|';
            } catch { filter='|filterActive=false|'; }
        }
        const p = document.getElementById('movie_player');
        const v = p?.querySelector('video.html5-main-video, video');
        const message = (p?.querySelector('.ytp-error-content-wrap, .yt-playability-error-supported-renderers')?.innerText || '').trim();
        if (document.querySelector('iframe[src*="recaptcha"]') || /sign in|not a bot|unavailable|try again later/i.test(message)) {
            document.title='SCARFARI-YT'+filter+'|blocked='+(message||'challenge').replace(/\s+/g,' ').slice(0,130);
            return;
        }
        if (!p || !v) { document.title='SCARFARI-YT'+filter+'|player-not-ready|doc='+document.readyState; return; }
        if (p.classList.contains('ad-showing') || p.classList.contains('ad-interrupting')) {
            v.muted = true;
            if (v.paused) v.play().catch(()=>{});
            document.title='SCARFARI-YT'+filter+'|waiting-for-ad';
            return;
        }
        v.muted = true;
        if (!window.__scarfariPressedPlay && v.paused) {
            const button=p.querySelector('.ytp-large-play-button, .ytp-play-button');
            if (button) { window.__scarfariPressedPlay=true; button.click(); }
        }
        if (v.paused && !v.ended) v.play().catch(e=>{ window.__scarfariPlayError=e.name; });
        const advanced = v.currentTime >= 1.2;
        const nav = performance.getEntriesByType('navigation')[0];
        const q = v.getVideoPlaybackQuality?.();
        const settings=p.querySelector('.ytp-settings-button');
        if (TARGET_HEIGHT && settings && !window.__scarfariOpenedSettings) {
            window.__scarfariOpenedSettings=true;
            if(settings.getAttribute('aria-expanded')!=='true') settings.click();
        }
        const menu = p.querySelector('.ytp-settings-menu');
        const quality = Array.from(menu?.querySelectorAll('.ytp-menuitem') || []).find(item =>
            /^quality$/i.test(item.querySelector('.ytp-menuitem-label')?.textContent?.trim() || ''));
        if (quality && !window.__scarfariRequestedHeight) quality.click();
        const choices = Array.from(menu?.querySelectorAll('.ytp-menuitem-label') || [])
            .map(x=>x.textContent.trim()).filter(x=>/^\d{3,4}p|^auto$/i.test(x)).slice(0,12);
        const available = typeof p.getAvailableQualityLevels === 'function' ? (p.getAvailableQualityLevels() || []) : [];
        const target=TARGET_HEIGHT;
        let verified=0, sampleFrames='n/a', sampleDrop='n/a', sampleWall='n/a';
        const b=v.getBoundingClientRect();
        const rect=[b.left/innerWidth,b.top/innerHeight,b.right/innerWidth,b.bottom/innerHeight].map(n=>Math.round(n*1000));
        if(target) {
            const option=Array.from(menu?.querySelectorAll('.ytp-menuitem') || []).find(item =>
                (item.querySelector('.ytp-menuitem-label')?.textContent?.trim() || '').startsWith(target+'p'));
            if(option && !window.__scarfariRequestedHeight) {
                window.__scarfariRequestedHeight=target;
                option.click();
            }
            if(window.__scarfariRequestedHeight===target && v.videoHeight===target && v.readyState>=2 && !v.seeking) {
                const point={media:v.currentTime,wall:performance.now(),frames:q?.totalVideoFrames,drop:q?.droppedVideoFrames};
                const first=window.__scarfariQualitySample ??= point;
                if(first===point && v.requestVideoFrameCallback) {
                    first.callbacks=0; first.maxGap=0; first.gaps=0; first.skews=[];
                    v.requestVideoFrameCallback(function measure(now,meta) {
                        if(first!==window.__scarfariQualitySample)return;
                        const gap=now-(first.last??now);
                        first.maxGap=Math.max(first.maxGap,gap);
                        if(gap>100)first.gaps++;
                        first.last=now; first.callbacks++;
                        if(Number.isFinite(meta?.mediaTime) && first.skews.length<4096)
                            first.skews.push(Math.abs(v.currentTime-meta.mediaTime)*1000);
                        v.requestVideoFrameCallback(measure);
                    });
                }
                // A seek or playback clock correction must not shorten the wall-clock sample.
                if(point.wall-first.wall>=1000*SAMPLE_SECONDS && point.media-first.media>=SAMPLE_SECONDS &&
                   point.frames>first.frames && !v.paused && !v.ended) {
                    verified=target;
                    sampleFrames=point.frames-first.frames;
                    sampleDrop=point.drop-first.drop;
                    sampleWall=((point.wall-first.wall)/1000).toFixed(2);
                }
            } else if(v.seeking || v.videoHeight!==target) window.__scarfariQualitySample=null;
        }
        let naturalSample=false;
        if(!target && v.readyState>=2 && !v.paused && !v.seeking && v.videoWidth>0){
            const point={media:v.currentTime,wall:performance.now(),frames:q?.totalVideoFrames};
            const first=window.__scarfariNaturalSample??=point;
            naturalSample=point.wall-first.wall>=SAMPLE_SECONDS*1000 &&
                point.media-first.media>=SAMPLE_SECONDS && point.frames>first.frames;
            sampleFrames=point.frames-first.frames; sampleWall=((point.wall-first.wall)/1000).toFixed(2);
        }
        const s=window.__scarfariQualitySample;
        const skews=verified && s?.skews?.length ? [...s.skews].sort((a,b)=>a-b) : [];
        document.title='SCARFARI-YT'+filter+'|verifiedHeight='+verified+'|requested='+(window.__scarfariRequestedHeight||0)+'|sampleFrames='+sampleFrames+'|sampleDrop='+sampleDrop+'|sampleWall='+sampleWall+'|advanced='+advanced+'|viewportVideoHeight='+v.videoHeight+
            '|naturalSample='+naturalSample+'|rect='+rect+'|callbacks='+(s?.callbacks??'n/a')+'|maxGapMs='+Math.round(s?.maxGap??0)+'|gapsOver100ms='+(s?.gaps??'n/a')+
            '|mediaDeltaP95Ms='+(skews.length?Math.round(skews[Math.floor(skews.length*.95)]):'n/a')+
                        '|frame='+(v.readyState>=2 && v.videoWidth>0)+'|time='+v.currentTime.toFixed(2)+
            '|ttfbMs='+Math.round(nav?.responseStart||0)+'|domMs='+Math.round(nav?.domContentLoadedEventEnd||0)+
            '|loadMs='+Math.round(nav?.loadEventEnd||0)+'|mse='+typeof MediaSource+
            '|mediaCapabilities='+typeof navigator.mediaCapabilities+'|frames='+(q?.totalVideoFrames??'n/a')+'|dropped='+(q?.droppedVideoFrames??'n/a')+
            '|menuReady='+choices.some(x=>/^\d{3,4}p/.test(x))+'|choices='+choices.join(',')+
            '|playerQualities='+available.join(',')+'|playError='+(window.__scarfariPlayError||'none')+
            '|ready='+v.readyState+'|network='+v.networkState+'|playerState='+(p.getPlayerState?.()??'unknown')+'|error='+(v.error?.code??'none');
    })();
    """;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void JsCallback(IntPtr result,IntPtr error,IntPtr info);
    private static readonly JsCallback s_js = (_,_,_) => { };
    [DllImport("WebKit2.dll")] private static extern void WKPageEvaluateJavaScriptInMainFrame(IntPtr page,
        IntPtr script,IntPtr context,JsCallback callback);
}
