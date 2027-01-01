using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

internal sealed class AdaptiveVideoCheck : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback,0);
    private readonly Dictionary<string, byte[]> _clips;
    private readonly string _page;
    private readonly DateTime _deadline = DateTime.UtcNow.AddSeconds(65);
    private readonly int _expectedHeight;
    private bool _loaded;
    internal AdaptiveVideoCheck(string reportPath)
    {
        var dir=Path.Combine(Path.GetDirectoryName(reportPath)!,"video-fixtures");
        _clips = new(StringComparer.Ordinal) {
            ["/progressive720.mp4"]=File.ReadAllBytes(Path.Combine(dir,"progressive720.mp4")),
            ["/adaptive-video.mp4"]=File.ReadAllBytes(Path.Combine(dir,"adaptive-video.mp4")),
            ["/adaptive-audio.mp4"]=File.ReadAllBytes(Path.Combine(dir,"adaptive-audio.mp4"))
        };
        var fragment = _clips["/adaptive-video.mp4"].AsSpan();
        int config = fragment.IndexOf("avcC"u8);
        if (config < 0 || config + 8 > fragment.Length || fragment[config + 4] != 1)
            throw new InvalidDataException("Missing H.264 configuration in the local adaptive video fixture.");
        bool fourK = File.Exists(Path.Combine(dir, "4k60.marker"));
        _expectedHeight = fourK ? 2160 : 720;
        bool sustain = fourK && Environment.GetEnvironmentVariable("SCARFARI_QA_SUSTAIN") == "1";
        if (sustain)
            _deadline = DateTime.UtcNow.AddSeconds(125);
        _page = ProbePage.Replace("AVC_CODEC", "avc1." + Convert.ToHexString(fragment.Slice(config + 5, 3)).ToLowerInvariant())
            .Replace("EXPECTED_HEIGHT", fourK ? "2160" : "720")
            .Replace("EXPECTED_WIDTH", fourK ? "3840" : "1280")
            .Replace("PLAY_SECONDS", fourK ? "6.0" : "1.2")
            .Replace("SUSTAIN_MSE", sustain ? "true" : "false")
            .Replace("FIT_VIDEO", Environment.GetEnvironmentVariable("SCARFARI_QA_FIT_VIDEO") == "1" ? "true" : "false")
            .Replace("EXPECTED_FPS", fourK ? "60" : "30").Replace("CANVAS_CHECK", Environment.GetEnvironmentVariable("SCARFARI_CHECK_CANVAS") == "1" ? "true" : "false");
        if(Environment.GetEnvironmentVariable("SCARFARI_QA_MUTE_RATE")=="1")_page=_page.Replace("ms.endOfStream();","ms.endOfStream();v.muted=true;v.playbackRate=1.25;").Replace("const audioEnd=audioBuffer.buffered.length","if(!v.muted)throw new Error('initial-mute-lost');v.playbackRate=1;await new Promise(r=>setTimeout(r,250));if(!v.muted)throw new Error('rate-change-mute-lost');v.muted=false;await new Promise(r=>setTimeout(r,250));if(v.muted)throw new Error('could-not-unmute');v.muted=true;await new Promise(r=>setTimeout(r,250));if(!v.muted)throw new Error('could-not-remute');adaptive+=';mute-dom=passed';const audioEnd=audioBuffer.buffered.length");
        LocalOriginPolicy.StartFixture(_listener);
        _=Listen();
    }
    internal (string Text, int Exit)? Tick(Tab tab)
    {
        if (!_loaded) {
            tab.Load($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/");
            _loaded=true;
        }
        var title=Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page));
        const string statusPrefix = "adaptive-progress|";
        string label = _expectedHeight == 2160 ? "Local 4K playback" : "Local 720p playback";
        string stage = title.StartsWith(statusPrefix, StringComparison.Ordinal) ? title[statusPrefix.Length..] : "Waiting for native playback page";
        if (!title.StartsWith("video-check|", StringComparison.Ordinal))
            QaPlaybackActivity.Report(label, stage);
        else
            QaPlaybackActivity.Report(label, "Test result written", finished:true);
        if (title.StartsWith("video-check|", StringComparison.Ordinal))
            return (title, title.Contains($"adaptive=played-{_expectedHeight}") && title.Contains($"progressive=played-{_expectedHeight}") ? 0 : 2);
        return DateTime.UtcNow >= _deadline ? ($"Playback timed out. Last stage: {title}",1) : null;
    }
    private async Task Listen()
    {
        try {
            while (true) {
                var client=await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
                _=Reply(client);
            }
        } catch (SocketException) { } catch (ObjectDisposedException) { }
    }
    private async Task Reply(TcpClient client)
    {
        using (client)
        try {
            using var stream=client.GetStream();
            using var reader=new StreamReader(stream,Encoding.ASCII,false,1024,true);
            var request=(await reader.ReadLineAsync().ConfigureAwait(false) ?? "").Split(' ');
            string? range=null;
            while (await reader.ReadLineAsync().ConfigureAwait(false) is { Length:>0 } header)
                if (header.StartsWith("Range:",StringComparison.OrdinalIgnoreCase)) range=header[6..].Trim();
            if (request.Length < 2 || request[0] is not ("GET" or "HEAD")) return;
            string path=request[1];
            string status="200 OK", contentType="text/html; charset=utf-8", rangeHeader="";
            byte[] data;
            if (path=="/") data=Encoding.UTF8.GetBytes(_page);
            else if (_clips.TryGetValue(path,out var clip)) { data=clip; contentType="video/mp4"; }
            else { data=[]; status="404 Not Found"; }
            int first=0,last=data.Length-1;
            if (range is not null && data.Length > 0 && range.StartsWith("bytes=",StringComparison.OrdinalIgnoreCase)) {
                var bounds=range[6..].Split('-',2);
                if (bounds.Length != 2 || !int.TryParse(bounds[0],NumberStyles.None,CultureInfo.InvariantCulture,out first) ||
                    first<0 || first>last || (bounds[1].Length>0 && (!int.TryParse(bounds[1],out last) || last<first))) {
                    status="416 Range Not Satisfiable"; rangeHeader=$"Content-Range: bytes */{data.Length}\r\n";
                    first=0; last=-1;
                } else {
                    last=Math.Min(last,data.Length-1);
                    status="206 Partial Content"; rangeHeader=$"Content-Range: bytes {first}-{last}/{data.Length}\r\n";
                }
            }
            int count=Math.Max(0,last-first+1);
            string response=$"HTTP/1.1 {status}\r\nContent-Type: {contentType}\r\n{rangeHeader}Accept-Ranges: bytes\r\nContent-Length: {count}\r\nConnection: close\r\nCache-Control: no-store\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(response)).ConfigureAwait(false);
            if (request[0]=="GET" && count>0) await stream.WriteAsync(data.AsMemory(first,count)).ConfigureAwait(false);
        } catch(IOException) { } catch(SocketException) { } catch(ObjectDisposedException) { }
    }

    private const string ProbePage = """
    <!doctype html><meta charset=utf-8><title>loading playback test</title>
    <video id="probe" width="EXPECTED_WIDTH" height="EXPECTED_HEIGHT" muted playsinline preload=auto></video>
    <script>
    const v = document.getElementById('probe');
    const limit = (promise, ms=7500) => new Promise((pass, fail) => {
        const timer=setTimeout(()=>fail(new Error('timeout')),ms);
        Promise.resolve(promise).then(x=>{clearTimeout(timer);pass(x);},e=>{clearTimeout(timer);fail(e);});
    });
    function event(obj, name, failName="error") { return new Promise((resolve,reject)=>{
        const done=()=>{ obj.removeEventListener(failName, fail); resolve(); };
        const fail=()=>{ obj.removeEventListener(name, done); reject(new Error(name+':'+(obj.error?.code ?? 'error'))); };
        obj.addEventListener(name,done,{once:true}); obj.addEventListener(failName,fail,{once:true});
    }); }
    if (FIT_VIDEO) {
        document.body.style.cssText='margin:0;background:#111;display:grid;place-items:center;height:100vh';
        v.style.cssText='width:min(100vw, 177.778vh);height:auto';
    }
    async function observe(sustained=false, progressive=false) {
        const expectedHeight=EXPECTED_HEIGHT, expectedWidth=EXPECTED_WIDTH, seconds=sustained ? 35 : PLAY_SECONDS;
        const start=performance.now();
        let callbackId, first, last, callbacks=0;
        const hasCallback=typeof v.requestVideoFrameCallback==='function' && typeof v.cancelVideoFrameCallback==='function';
        if(hasCallback) {
            const onFrame=(wall, meta)=>{
                const sample={wall, frames:meta.presentedFrames, media:meta.mediaTime};
                if(!first) first=sample;
                last=sample;
                callbacks++;
                callbackId=v.requestVideoFrameCallback(onFrame);
            };
            callbackId=v.requestVideoFrameCallback(onFrame);
        }
        // Startup and playback have separate budgets. Keep late startup visible
        // even when the fixture eventually plays its full observation window.
        const milestones=new Map();
        const mark=e=>{if(!milestones.has(e.type)) milestones.set(e.type,Math.round(performance.now()-start));};
        const events=['loadstart','loadedmetadata','loadeddata','canplay','playing','stalled'];
        for(const name of events) v.addEventListener(name,mark);
        const startupTrace=()=>Array.from(milestones,([k,t])=>';'+k+'Ms='+t).join('')+
            ';readyState='+v.readyState+';networkState='+v.networkState;
        let playing=false, waits=0;
        const wait=()=>{ if(playing) waits++; };
        v.addEventListener('waiting',wait);
        try {
            try {
                await limit(v.play(),progressive ? 20000 : 7500);
            } catch(e) {
                return 'failed:startup-'+e.message+';startupMs='+Math.round(performance.now()-start)+
                    startupTrace()+';mediaError='+(v.error?.code ?? 'none');
            }
            const startup=performance.now()-start;
            playing=true;
            const playbackStart=performance.now();
            while(v.currentTime<seconds && !v.ended && performance.now()-playbackStart<(sustained ? 60000 : 11000)) {
                if(v.error) throw new Error('media-error-'+v.error.code);
                await new Promise(resolve=>setTimeout(resolve,100));
            }
            const q=v.getVideoPlaybackQuality?.();
            const valid=Number.isFinite(q?.totalVideoFrames) && q.totalVideoFrames>0 &&
                Number.isFinite(q?.droppedVideoFrames) && q.droppedVideoFrames>=0 &&
                q.droppedVideoFrames<=q.totalVideoFrames;
            const wall=(last?.wall-first?.wall)/1000, span=last?.media-first?.media;
            const n=last?.frames-first?.frames;
            const sampled=n>0 && wall>0 && span>0;
            const played=v.videoHeight===expectedHeight && v.videoWidth===expectedWidth && v.currentTime>=seconds;
            return (played ? 'played-'+expectedHeight : 'incomplete')+
                ';width='+v.videoWidth+';height='+v.videoHeight+';seconds='+v.currentTime.toFixed(2)+
                ';sourceFps='+EXPECTED_FPS+';wallMs='+Math.round(performance.now()-start)+
                ';startupMs='+Math.round(startup)+';waitsAfterStart='+waits+
                (progressive ? ';metadataMs='+(milestones.get('loadedmetadata') ?? 'missing')+
                    ';dataMs='+(milestones.get('loadeddata') ?? 'missing')+
                    ';canPlayMs='+(milestones.get('canplay') ?? 'missing') : '')+
                ';playbackWallMs='+Math.round(performance.now()-playbackStart)+
                (progressive && !valid && !sampled ? '' :
                ';frames='+(valid?q.totalVideoFrames:'unreported')+
                ';dropped='+(valid?q.droppedVideoFrames:'unreported')+
                ';visibility='+document.visibilityState+';callbacks='+(hasCallback?callbacks:'unavailable')+
                ';presentedDelta='+(sampled?n:'unreported')+
                ';presentedWallFps='+(sampled?(n/wall).toFixed(1):'unreported')+
                ';sampleWallSeconds='+(sampled?wall.toFixed(2):'unreported')+
                ';sampleMediaSeconds='+(sampled?span.toFixed(2):'unreported'));
        } finally {
            if(hasCallback) v.cancelVideoFrameCallback(callbackId);
            v.removeEventListener('waiting',wait);
            for(const name of events) v.removeEventListener(name,mark);
        }
    }
    async function append(source, file) {
        const res=await fetch(file);
        if(!res.ok) throw new Error('fixture-fetch-'+res.status);
        const ready=event(source,'updateend');
        source.appendBuffer(await res.arrayBuffer());
        await limit(ready);
    }
    function sampleCanvas() {
        const canvas=document.createElement('canvas');
        canvas.width=32; canvas.height=18;
        const ctx=canvas.getContext('2d', {willReadFrequently:true});
        if (!ctx) return 'no-2d-context';
        ctx.fillStyle='#f3002a'; ctx.fillRect(0,0,32,18);
        const control=ctx.getImageData(0,0,1,1).data;
        ctx.clearRect(0,0,32,18);
        ctx.drawImage(v,0,0,32,18);
        const pixels=ctx.getImageData(0,0,32,18).data;
        let opaque=0, colored=0, lit=0;
        for(let i=0;i<pixels.length;i+=4) {
            const high=Math.max(pixels[i],pixels[i+1],pixels[i+2]);
            const low=Math.min(pixels[i],pixels[i+1],pixels[i+2]);
            if(pixels[i+3]===255) { opaque++; if(high>30) lit++; if(high-low>30) colored++; }
        }
        return [control[0]===243 && control[1]===0 && control[2]===42 && control[3]===255?'control-pass':'control-fail',
            'state='+v.readyState,'opaque='+opaque,'lit='+lit,'colored='+colored].join(',');
    }
    function safeCanvasSample() { try { return sampleCanvas(); } catch(e) { return 'error:'+e.name; } }
    const progress = msg => { document.title="adaptive-progress|"+msg; };
    async function run() {
        let progressive, adaptive;
        progress('Testing ordinary MP4 playback'); try { v.src='/progressive720.mp4'; progressive=await observe(false,true); if (CANVAS_CHECK) progressive+=';canvasControl='+safeCanvasSample(); }
        catch(e) { progressive='failed:'+e.message; }
        v.pause(); v.removeAttribute('src'); v.load();
        if(typeof MediaSource!=='function') adaptive='unavailable-no-MSE';
        else {
            let href;
            try {
                const vt='video/mp4; codecs="AVC_CODEC"', at='audio/mp4; codecs="mp4a.40.2"';
                if(!MediaSource.isTypeSupported(vt) || !MediaSource.isTypeSupported(at)) throw new Error('unsupported-H264-AAC');
                progress("Opening separate audio and video buffers");
                const ms=new MediaSource();
                const opened=event(ms,'sourceopen');
                href=URL.createObjectURL(ms); v.src=href;
                await limit(opened);
                const videoBuffer=ms.addSourceBuffer(vt);
                const audioBuffer=ms.addSourceBuffer(at);
                progress("Appending local video and audio segments");
                await append(videoBuffer,'/adaptive-video.mp4');
                await append(audioBuffer,'/adaptive-audio.mp4');
                if (SUSTAIN_MSE) {
                    // Repeat the same fMP4 bytes without seeking or restarting playback.
                    const period=videoBuffer.buffered.end(0);
                    if (Math.abs(period-8)>0.002 || Math.abs(audioBuffer.buffered.end(0)-period)>0.002)
                        throw new Error("unexpected-fixture-duration");
                    for(let i=1;i<5;i++) {
                        videoBuffer.timestampOffset=audioBuffer.timestampOffset=i*period;
                        await append(videoBuffer,'/adaptive-video.mp4');
                        await append(audioBuffer,'/adaptive-audio.mp4');
                    }
                    for(const b of [videoBuffer,audioBuffer])
                        if(b.buffered.length!==1 || b.buffered.start(0)>0.05 || b.buffered.end(0)<39.9)
                            throw new Error("discontinuous-extended-buffer");
                }
                ms.endOfStream();
                progress("Counting frames in the segmented video");
                adaptive=await observe(SUSTAIN_MSE); if (CANVAS_CHECK) adaptive+=';beforeSeekCanvas='+safeCanvasSample();
                const audioEnd=audioBuffer.buffered.length ? audioBuffer.buffered.end(audioBuffer.buffered.length-1) : NaN;
                const videoEnd=videoBuffer.buffered.length ? videoBuffer.buffered.end(videoBuffer.buffered.length-1) : NaN;
                adaptive+=';bufferEndGapMs='+(Number.isFinite(audioEnd-videoEnd)?Math.round(Math.abs(audioEnd-videoEnd)*1000):'unreported');
                try {
                    progress("Seeking backward and checking new frames");
                    v.pause();
                    const prior=v.getVideoPlaybackQuality?.();
                    const seeked=event(v,'seeked');
                    v.currentTime=0.5;
                    await limit(seeked,4500);
                    const landed=v.currentTime;
                    await limit(v.play(),4500);
                    const checkStart=performance.now();
                    while(v.currentTime<landed+0.75 && performance.now()-checkStart<4500) {
                        if(v.error) throw new Error('media-error-'+v.error.code);
                        await new Promise(resolve=>setTimeout(resolve,70));
                    }
                    if (FIT_VIDEO) {
                        progress("Checking video resumed after seek");
                        await new Promise(resolve=>setTimeout(resolve,1300));
                    }
                    const quality=v.getVideoPlaybackQuality?.();
                    const seekFrames=quality?.totalVideoFrames-prior?.totalVideoFrames;
                    adaptive+=';seek='+(Math.abs(landed-0.5)<=0.12 && v.currentTime>=landed+0.75 && seekFrames>0 ? 'passed' : 'inconclusive')+
                        ';seekLanded='+landed.toFixed(2)+';seekPlayback='+v.currentTime.toFixed(2)+
                        ';seekFrames='+(Number.isFinite(seekFrames)?seekFrames:'unreported');
                    if (CANVAS_CHECK) {
                        progress("Reading the rendered video pixels");
                        const canvas=document.createElement('canvas');
                        canvas.width=32; canvas.height=18;
                        const ctx=canvas.getContext('2d', {willReadFrequently:true});
                        let readable=false, nonGray=0, draws=0;
                        for(let i=0; i<6; i++) {
                            await new Promise(resolve=>setTimeout(resolve,100));
                            ctx.drawImage(v,0,0,32,18);
                            const rgba=ctx.getImageData(0,0,32,18).data;
                            draws++;
                            let colors=0;
                            for(let j=0; j<rgba.length; j+=4)
                                if(rgba[j+3]===255 && Math.max(rgba[j],rgba[j+1],rgba[j+2])-Math.min(rgba[j],rgba[j+1],rgba[j+2])>30)
                                    colors++;
                            nonGray=Math.max(nonGray,colors);
                            readable ||= colors>15;
                        }
                        adaptive+=';afterSeekCanvas='+safeCanvasSample()+';canvas='+(readable?'passed':'inconclusive')+';canvasDraws='+draws+';coloredPixels='+nonGray;
                    }
                } catch(e) { adaptive+=';seek=failed:'+e.message; }
            } catch(e) { adaptive='failed:'+e.message; }
            finally { if(href) URL.revokeObjectURL(href); }
        }
        const webcodecs='VideoDecoder:' + typeof VideoDecoder + ',AudioDecoder:' + typeof AudioDecoder;
        // Keep both canvas samples and seek metrics within the 1000-character title limit.
        let report='video-check|progressive='+progressive+'|adaptive='+adaptive+'|webcodecs='+webcodecs;
        if(report.length>990) report=report.replace(/;[a-zA-Z]+=(?:unreported|unavailable)(?=[;|])/g,'');
        if(report.length>990) report=report.replace(/;(?:dataMs|canPlayMs|visibility|playbackWallMs|sourceFps)=[^;|]*/g,'');
        document.title=report.length<=990 ? report : 'video-check|progressive=failed:report-overflow|adaptive=failed:report-overflow';
    }
    run();
    </script>
    """;
    public void Dispose() => _listener.Stop();
}
