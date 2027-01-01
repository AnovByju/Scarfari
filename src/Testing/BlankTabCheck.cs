using System.Net;
using System.Net.Sockets;
using System.Text;

internal sealed class BlankTabCheck : IDisposable
{
    private readonly TcpListener _server = new(IPAddress.Loopback, 0);
    internal string Address { get; }
    private volatile bool _served;
    private int _requests;
    internal int Requests => Volatile.Read(ref _requests);
    private readonly bool _backgroundOnly = Environment.GetEnvironmentVariable("SCARFARI_CHECK_BACKGROUND") == "1";
    private readonly bool _editorCheck = Environment.GetEnvironmentVariable("SCARFARI_CHECK_HOME_EDITOR") == "1";
    private readonly string? _chromeEdge = Environment.GetEnvironmentVariable("SCARFARI_CHECK_CHROME_EDGE");
    private Color? EdgeColor => _chromeEdge switch {
        "light" => Color.FromArgb(248,248,250), "dark" => Color.FromArgb(20,23,29),
        "white" => Color.White, "gray" => Color.FromArgb(128,128,128), "black" => Color.Black, _ => null,
    };
    internal bool RecoveryCheck { get; } = Environment.GetEnvironmentVariable("SCARFARI_CHECK_HOME_RECOVERY") == "1";
    internal string LastTintResult = "";
    private int _phase;
    private IntPtr _sharedWindow;
    private double _before;
    private readonly DateTime _deadline = DateTime.UtcNow.AddSeconds(25);
    private DateTime _sample;
    private readonly List<string> _result = [];
    internal BlankTabCheck()
    {
        LocalOriginPolicy.StartFixture(_server);
        Address = $"http://127.0.0.1:{((IPEndPoint)_server.LocalEndpoint).Port}/favorite";
        _ = Serve();
    }
    private async Task Serve()
    {
        try {
            while (true) {
                using var client = await _server.AcceptTcpClientAsync().ConfigureAwait(false);
                using var stream = client.GetStream();
                using var reader = new StreamReader(stream,Encoding.ASCII,false,1024,true);
                var request = await reader.ReadLineAsync().ConfigureAwait(false);
                while (await reader.ReadLineAsync().ConfigureAwait(false) is { Length: > 0 }) { }
                if(Environment.GetEnvironmentVariable("SCARFARI_QA_DOWNLOAD_TRANSFER")=="1" && request is not null &&
                    (request.StartsWith("GET /fixture-download ")||request.StartsWith("GET /fixture-cancel "))){
                    bool cancel=request.StartsWith("GET /fixture-cancel ");
                    string name=cancel?"cancel-paint-probe.bin":"download-paint-probe.bin";
                    const int length=4*1024*1024;
                    try{
                        await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Disposition: attachment; filename=\"{name}\"\r\nContent-Length: {length}\r\nConnection: close\r\n\r\n")).ConfigureAwait(false);
                        byte[] data=new byte[256*1024];Array.Fill(data,(byte)0x5A);
                        // A very small first chunk exercises the former GDI arc crash.
                        await stream.WriteAsync(data.AsMemory(0,128)).ConfigureAwait(false);
                        await stream.FlushAsync().ConfigureAwait(false);
                        await Task.Delay(700).ConfigureAwait(false);
                        for(int sent=128;sent<length;){
                            int size=Math.Min(data.Length,length-sent);
                            await stream.WriteAsync(data.AsMemory(0,size)).ConfigureAwait(false);sent+=size;
                            await Task.Delay(cancel?300:85).ConfigureAwait(false);
                        }
                    }catch(IOException){}catch(SocketException){}
                    continue;
                }
                string html = _backgroundOnly ? "<!doctype html><title>Favorite fixture</title><body style='background:#fee8cc'><h1>Favorite fixture</h1></body>" : "<!doctype html><meta name='theme-color' content='#2468ac'><title>Favorite fixture</title><body style='background:#fee8cc'><h1>Favorite fixture</h1></body>";
                if (EdgeColor is { } edge)
                    html = $"<!doctype html><meta name='theme-color' content='{(_chromeEdge=="light" ? "#162231" : "#fff5d8")}'><title>Favorite fixture</title><body style='margin:0;background:{(_chromeEdge=="light" ? "#111b28" : "#fafbfc")}'><nav style='height:44px;background:rgb({edge.R},{edge.G},{edge.B})'>Top bar fixture</nav><h1>Favorite fixture</h1></body>";
                if(request?.Contains("?memory=")==true)html+="<div style='height:4000px'></div>";
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nContent-Length: {html.Length}\r\nConnection: close\r\n\r\n{html}")).ConfigureAwait(false);
                if (request?.StartsWith("GET /favorite ") == true || request?.StartsWith("GET /favorite?tab=") == true) { _served = true; Interlocked.Increment(ref _requests); }
            }
        } catch (SocketException) { } catch (ObjectDisposedException) { }
    }
    internal (string Text,int Code)? Tick(StartSurface shared, Tab active, IReadOnlyList<Tab> items, Action add, Action prev, Action<bool> history, Func<Color?> tint, Func<bool> capture, Func<(ChromePalette Toolbar,ChromePalette? Tabs)> palettes)
    {
        if (DateTime.UtcNow > _deadline) return (string.Join("\n",_result) + $"\nFAIL: timed out at stage {_phase}; served={_served}; title={(active.Page==IntPtr.Zero ? "" : Kit.ConsumeString(Kit.WKPageCopyTitle(active.Page)))}; result={LastTintResult}; parsedColor={tint()}; homeVisible={shared.Visible}",1);
        int expected = (EdgeColor ?? (_backgroundOnly ? Color.FromArgb(0xfe,0xe8,0xcc) : Color.FromArgb(0x24,0x68,0xac))).ToArgb();
        switch (_phase) {
            case 0:
                if (!shared.Visible) break;
                _sharedWindow = shared.Handle;
                _result.Add("One blank tab: " + PerformanceCheck.Memory());
                _before = PerformanceCheck.LastSampleMiB;
                for (int i = 0; i < 5; i++) add();
                _result.Add("Six blank tabs immediately: " + PerformanceCheck.Memory());
                if (!OnlyShared(shared,items) || (!_editorCheck && PerformanceCheck.LastSampleMiB - _before > 100))
                    return (string.Join("\n",_result) + "\nFAIL: opening blank tabs created renderers or exceeded 100 MiB",1);
                _sample = DateTime.UtcNow.AddSeconds(2);
                _phase++;
                break;
            case 1:
                if (DateTime.UtcNow < _sample) break;
                _result.Add("Six blank tabs after 2 s: " + PerformanceCheck.Memory());
                if (!OnlyShared(shared,items) || (!_editorCheck && PerformanceCheck.LastSampleMiB - _before > 100))
                    return (string.Join("\n",_result) + "\nFAIL: delayed blank-tab cost",1);
                prev();
                if (!capture()) return ("FAIL: could not capture the Start Page wallpaper below the toolbar",1);
                if (_editorCheck) {
                    if (!shared.CheckEditor(capture)) return ("FAIL: native editor and wallpaper settings; "+shared.EditorDiagnostic,1);
                    _result.Add("PASS: Edit, section toggle, pink wallpaper, exact toolbar color with no image, restored pastel.");
                }
                _phase++;
                break;
            case 2:
                if (!OnlyShared(shared,items)) return ("FAIL: switching blank tabs changed the Start Page",1);
                shared.Favorite(0).PerformClick();
                _phase++;
                break;
            case 3:
                if (!_served || active.Page == IntPtr.Zero ||
                    Kit.ConsumeString(Kit.WKPageCopyTitle(active.Page)) != "Favorite fixture") break;
                if (items.Count(t => t.View != IntPtr.Zero) != 1 || shared.Visible ||
                    !active.CanGoBack)
                    return (string.Join("\n",_result) + "\nFAIL: favorite isolation or Back history",1);
                if (!SystemInformation.HighContrast && tint()?.ToArgb() != expected) break;
                history(false);
                _phase++;
                break;
            case 4:
                if (!active.ShowsSharedStart || !shared.Visible || !active.CanGoForward || tint() is not null) break;
                if (RecoveryCheck) {
                    shared.Refresh();
                    if (!capture() || !shared.CheckEditor(capture)) return ("FAIL: Start Page repaint or editor after Back",1);
                    _result.Add("PASS: native Start Page repainted and responded after Back, with Forward intact.");
                }
                history(true);
                _phase++;
                break;
            case 5:
                if (active.ShowsSharedStart || Kit.ConsumeString(Kit.WKPageCopyTitle(active.Page)) != "Favorite fixture") break;
                if (SystemInformation.HighContrast) return ("PASS: shared Start Page and Back/Forward; system high contrast preserved.",0);
                if (tint()?.ToArgb() != expected) break;
                if (EdgeColor is { } edge) {
                    var (toolbar,tabs)=palettes();
                    bool light=ChromePalette.Matching(edge).Light;
                    var full=ChromePalette.Window(edge,true,true,"Automatic",100);
                    var zero=ChromePalette.Window(edge,true,true,"Automatic",0);
                    bool correct=toolbar.Light==light && tabs==toolbar && toolbar.Frame.ToArgb()==edge.ToArgb() && full.Frame.ToArgb()==edge.ToArgb() &&
                      zero.Frame!=edge && ChromePalette.Window(edge,true,true,"Dark",100).Light==false &&
                      ChromePalette.Window(edge,true,true,"Light",100).Light;
                    return ($"{(correct ? "PASS" : "FAIL")}: {_chromeEdge} site header #{edge.R:X2}{edge.G:X2}{edge.B:X2}, toolbar={toolbar.Frame}, tab strip={tabs?.Frame}; toolbar and tab strip match the exact page-top RGB.",correct?0:1);
                }
                return (string.Join("\n",_result) +
                    "\nPASS: wallpaper and toolbar separation; " + (_backgroundOnly ? "active site background fallback" : "active site theme-color") +
                    "; shared Start Page isolation and Back/Forward.",0);
        }
        return null;
    }
    private bool OnlyShared(StartSurface shared,IReadOnlyList<Tab> tabs) =>
        shared.Handle == _sharedWindow && shared.Visible && tabs.Count == 6 && tabs.All(t => t.IsFreshStart && t.View == IntPtr.Zero);

    public void Dispose() => _server.Stop();
}
