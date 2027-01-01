using System.Net;
using System.Net.Sockets;
using System.Text;

internal sealed class WebsiteAppearanceCheck : IDisposable
{
    private readonly TcpListener _server = new(IPAddress.Loopback,0);
    private int _phase;
    private readonly long _deadline = Environment.TickCount64 + 18000;
    private bool _started;
    internal WebsiteAppearanceCheck()
    {
        LocalOriginPolicy.StartFixture(_server);
        _ = Serve();
    }

    internal (string Text,int Exit)? Tick(Tab tab, Action<string> apply)
    {
        if (SystemInformation.HighContrast) return ("SKIP: Windows high contrast takes precedence.",0);
        if (tab.Page == IntPtr.Zero) return null;
        if (!_started) {
            _started = true;
            apply("Dark");
            tab.Load($"http://127.0.0.1:{((IPEndPoint)_server.LocalEndpoint).Port}/");
            return null;
        }
        var title = Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page));
        bool dark = _phase != 1;
        if (title.StartsWith(dark ? "sc-mode:dark:none:" : "sc-mode:light:none:") && Kit.WKPageGetEstimatedProgress(tab.Page)>=.98) {
            using var bitmap=tab.CaptureResizeFrame();
            if(bitmap is not null) {
                var c=bitmap.GetPixel(bitmap.Width*3/4,bitmap.Height*3/4);
                var sample=bitmap.GetPixel(22,22);
                bool clear=sample.R>180 && sample.G<45 && sample.B<45;
                bool slim=title.Contains(":scrollbar=9,scroll=true,inner=15",StringComparison.Ordinal) && title.EndsWith(dark ? "rail=#232326" : "rail=#ececef",StringComparison.Ordinal);
                if(clear && slim && (dark ? c.R<60 && c.G<65 && c.B<70 : c.R>225 && c.G>225 && c.B>225)) {
                    if(++_phase==3) return ($"PASS: Dark, light, and dark again on the same live WebKit page; CSS, rendered pixels, a 9 px viewport scrollbar, scroll behavior, and a theme-matched rail and an unchanged nested scrollbar verified. {title}",0);
                    apply(_phase==1 ? "Light" : "Dark");
                }
            }
        }
        return Environment.TickCount64>_deadline ? ($"FAIL: phase={_phase}; {title}; progress={Kit.WKPageGetEstimatedProgress(tab.Page)}",1) : null;
    }

    private async Task Serve()
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        try {
            while (!stop.IsCancellationRequested) {
                using var client = await _server.AcceptTcpClientAsync(stop.Token).ConfigureAwait(false);
                using var stream = client.GetStream();
                using var reader = new StreamReader(stream,Encoding.ASCII,false,1024,true);
                string? line;
                do { line=await reader.ReadLineAsync(stop.Token).ConfigureAwait(false); } while (!string.IsNullOrEmpty(line));
                string html = Markup;
                var body = Encoding.UTF8.GetBytes(html);
                var headers = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(headers,stop.Token).ConfigureAwait(false);
                await stream.WriteAsync(body,stop.Token).ConfigureAwait(false);
            }
        } catch (SocketException) { } catch (IOException) { } catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
    }

    private const string Markup = """
        <!doctype html><title>sc-dark-probe:loading</title>
        <style>html{color-scheme:light dark}body{background:#f1f2f3;min-height:260vh} @media(prefers-color-scheme:dark){body{background:#171d25}}#nested{position:absolute;left:60px;top:10px;width:80px;height:35px;overflow:scroll}#nested::-webkit-scrollbar{width:15px}#nested>div{height:180px}</style>
        <img id="media" width="30" height="30" alt="fixture" src="data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='30' height='30'%3E%3Crect width='30' height='30' fill='red'/%3E%3C/svg%3E">
        <div id="nested"><div></div></div>
        <script>
        const mode=matchMedia('(prefers-color-scheme: dark)');
        const atStart=mode.matches?'dark':'light';
        function sample() {
            document.title = 'sc-mode:'+(mode.matches?'dark':'light')+':'+
                getComputedStyle(document.getElementById('media')).filter+':at-script-start='+atStart;
        }
        const originalSample=sample;
        sample=()=>{
            originalSample();
            const gutter=innerWidth-document.documentElement.clientWidth;
            scrollTo(0,80);
            const moved=scrollY>=70;
            scrollTo(0,0);
            const nest=document.getElementById("nested");
                        document.title+=":scrollbar="+gutter+",scroll="+moved+",inner="+(nest.offsetWidth-nest.clientWidth)+
                ",rail="+getComputedStyle(document.documentElement).getPropertyValue("--sc-viewport-rail").trim();
        };
        mode.addEventListener("change",sample); addEventListener("load",sample); sample();
        </script>
        """;

    public void Dispose() => _server.Stop();
}
