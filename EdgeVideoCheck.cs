using System.Text.Json;

internal sealed class EdgeVideoCheck
{
    internal const string Address = "https://www.youtube.com/watch?v=aqz-KE-bpKQ";
    private readonly System.Diagnostics.Stopwatch _timer = System.Diagnostics.Stopwatch.StartNew();
    private Task<string>? _sample;
    private string _last = "No result from video view.";
    private double _firstPosition = -1;
    private int _firstDropped = -1, _firstFrames = -1;
    private int _midDropped, _midFrames = -1;
    private long _firstMs, _firstDecodeMs, _firstProgressMs;
    internal (string Text,int Exit)? Tick(VideoSurface? video)
    {
        if (video is null || _timer.ElapsedMilliseconds > 45000)
            return ($"No verified HD playback. Last sample: {_last}",3);
        if (video.Address.Contains("consent.",StringComparison.Ordinal) || video.Address.Contains("accounts.google.com",StringComparison.Ordinal))
            return ("YouTube asked for consent or sign-in. No choice was made.",3);
        if (_sample is null) { _sample=video.EvaluateForCheck(Probe); return null; }
        if (!_sample.IsCompleted) return null;
        var sample=_sample; _sample=null;
        if (!sample.IsCompletedSuccessfully || sample.Result is "null" or "") return null;
        _last=sample.Result;
        using var doc=JsonDocument.Parse(_last);
        var root=doc.RootElement;
        if (root.TryGetProperty("blocked",out var blocked) && blocked.GetString() is {Length: >0})
            return ($"YouTube requested an interaction: {blocked.GetString()}",3);
        if (!root.TryGetProperty("time",out var time) || !root.TryGetProperty("height",out var height) ||
            !root.TryGetProperty("dropped",out var dropped) || !root.TryGetProperty("frames",out var frames)) return null;
        if (!root.TryGetProperty("ready",out var ready) || ready.GetInt32() < 2 || height.GetInt32() == 0) return null;
        if (_firstDecodeMs == 0) _firstDecodeMs = _timer.ElapsedMilliseconds;
        if (time.GetDouble() > .10 && _firstProgressMs == 0) _firstProgressMs = _timer.ElapsedMilliseconds;
        if (time.GetDouble() <= 0 || height.GetInt32() < 1080) return null;
        if (_firstPosition < 0) {
            _firstPosition=time.GetDouble(); _firstMs=_timer.ElapsedMilliseconds;
            _firstDropped=dropped.GetInt32(); _firstFrames=frames.GetInt32();
        }
        if (time.GetDouble() - _firstPosition < 4 || frames.GetInt32() <= _firstFrames) return null;
        if (_midFrames < 0) {
            _midDropped = dropped.GetInt32();
            _midFrames = frames.GetInt32();
            _firstPosition = time.GetDouble();
            return null;
        }
        if (frames.GetInt32() <= _midFrames) return null;
        return ($"PASS: YouTube decoded and advanced at {height.GetInt32()}p for 8+ seconds. First decoded frame at {_firstDecodeMs} ms, playback advance at {_firstProgressMs} ms, first observed HD at {_firstMs} ms; dropped {_midDropped-_firstDropped}/{_midFrames-_firstFrames} frames in first sample and {dropped.GetInt32()-_midDropped}/{frames.GetInt32()-_midFrames} in second sample. {_last}",0);
    }
    private const string Probe = """
    (() => {
        const p = document.getElementById('movie_player');
        const v = p?.querySelector('video.html5-main-video, video');
        const error = p?.querySelector('.ytp-error-content-wrap,.yt-playability-error-supported-renderers')?.innerText?.trim();
        if(error) return {blocked:error.slice(0,160)};
        if(!v) return {player:!!p,mse:typeof MediaSource==='function',dom:document.readyState};
        if(v.paused && !v.ended) {
            v.muted=true;
            v.play().catch(()=>{});
        }
        if(v.videoHeight && v.videoHeight<1080 && !window.__scarfariHdTest) {
            const settings=p.querySelector('.ytp-settings-button');
            const menu=p.querySelector('.ytp-settings-menu');
            const visible=el=>!!el && el.getClientRects().length>0;
            if(!visible(menu)) settings?.click();
            else {
                const rows=Array.from(menu.querySelectorAll('.ytp-menuitem'));
                const hd=rows.find(e=>/^1080p(?:60)?(?: HD)?$/i.test(e.innerText.trim()) ||
                    /^1080p(?:60)?(?: HD)?$/i.test(e.querySelector('.ytp-menuitem-label')?.innerText.trim()||''));
                const quality=rows.find(e=>e.querySelector('.ytp-menuitem-label')?.innerText.trim()==='Quality');
                if(hd) { hd.click(); window.__scarfariHdTest=true; }
                else if(quality) quality.click();
            }
        }
        const q=v.getVideoPlaybackQuality();
        return {time:v.currentTime,height:v.videoHeight,ready:v.readyState,frames:q.totalVideoFrames,dropped:q.droppedVideoFrames};
    })()
    """;
}
