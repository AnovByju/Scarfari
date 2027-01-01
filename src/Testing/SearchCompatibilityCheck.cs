using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

internal sealed class SearchCompatibilityCheck : IDisposable
{
    private readonly TcpListener _server = new(IPAddress.Loopback, 0);
    private readonly ConcurrentDictionary<string, string> _seen = new();
    private readonly DateTime _until = DateTime.UtcNow.AddSeconds(38);
    private int _step;
    private string _initialAgent = "";
    private string _liveHome = "not checked", _liveSearch = "not checked";
    private int Port => ((IPEndPoint)_server.LocalEndpoint).Port;
    internal SearchCompatibilityCheck()
    {
        LocalOriginPolicy.StartFixture(_server);
        _ = Serve();
    }
    internal bool Matches(Uri u) => u.Scheme == "http" && u.Host == "127.0.0.1" && u.Port == Port &&
        u.AbsolutePath is "/compat/page" or "/compat/redirect";
    private async Task Serve()
    {
        try {
            while (true) {
                using var connection = await _server.AcceptTcpClientAsync().ConfigureAwait(false);
                using var stream = connection.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen:true);
                string path = (await reader.ReadLineAsync().ConfigureAwait(false) ?? "").Split(' ').ElementAtOrDefault(1) ?? "";
                while (await reader.ReadLineAsync().ConfigureAwait(false) is { Length: > 0 } header)
                    if (header.StartsWith("User-Agent:", StringComparison.OrdinalIgnoreCase))
                        _seen[path] = header[11..].Trim();
                string body = path == "/compat/page"
                    ? $"<!doctype html><title>test source</title><img src='http://localhost:{Port}/asset'><iframe src='http://localhost:{Port}/frame'></iframe>"
                    : "<!doctype html><title>test destination</title>test";
                string move = path == "/compat/redirect" ? $"Location: http://localhost:{Port}/landing\r\n" : "";
                string status = move.Length > 0 ? "302 Found" : "200 OK";
                var bytes = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\n{move}Content-Type: text/html\r\nContent-Length: {body.Length}\r\nConnection: close\r\nCache-Control: no-store\r\n\r\n{body}");
                await stream.WriteAsync(bytes).ConfigureAwait(false);
            }
        } catch (SocketException) { } catch (ObjectDisposedException) { }
    }
    private bool Plain(string path) => _seen.TryGetValue(path, out var agent) && agent == _initialAgent;
    private bool Compat(string path) => _seen.TryGetValue(path, out var agent) &&
        agent == _initialAgent + " Safari/605.1.15 Scarfari/0.1";

    internal (string Text, int Code)? Tick(Tab tab)
    {
        if (_step == 0) {
            _initialAgent = Kit.ConsumeString(Kit.WKPageCopyUserAgent(tab.Page));
            if (!Rules())
                return ("FAIL: production URL rules", 1);
            tab.Load($"http://127.0.0.1:{Port}/compat/page");
            _step++;
        } else if (_step == 1 && _seen.ContainsKey("/asset") && _seen.ContainsKey("/frame")) {
            tab.Load($"http://127.0.0.1:{Port}/compat/redirect");
            _step++;
        } else if (_step == 2 && _seen.ContainsKey("/landing")) {
            if (!LocalPassed()) return (Report(), 1);
            tab.Load("https://www.google.com/");
            _step++;
        } else if (_step == 3 && LoadedGoogle(tab, "/")) {
            string title = Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page));
            if (title.StartsWith("Scarfari-check-home:")) {
                _liveHome = title;
                tab.Load("https://www.google.com/search?q=WebKit+browser+engine");
                _step++;
            } else Evaluate(tab.Page, "document.title='Scarfari-check-home:'+Boolean(document.querySelector('.gLFyf'))+':defaultUA='+!navigator.userAgent.includes('Scarfari/');");
        } else if (_step == 4 && LoadedGoogle(tab, "/search")) {
            string title = Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page));
            if (title.StartsWith("Scarfari-check-search:")) {
                _liveSearch = title;
                return (Report(), _liveHome.Contains("home:true:defaultUA=true") && _liveSearch.Contains("search:true:defaultUA=true") ? 0 : 1);
            }
            Evaluate(tab.Page, "document.title='Scarfari-check-search:'+Boolean(document.querySelector('.gLFyf') && document.querySelector('#search h3, #rso h3'))+':defaultUA='+!navigator.userAgent.includes('Scarfari/');");
        }
        return DateTime.UtcNow > _until ? (Report(), 1) : null;
    }

    private bool LocalPassed() => Compat("/compat/page") && Plain("/asset") && Plain("/frame") &&
        Compat("/compat/redirect") && Plain("/landing");
    private string Report() => $"Loopback: allowed={Compat("/compat/page")}, cross-site asset={Plain("/asset")}, iframe={Plain("/frame")}, redirected from compat={Compat("/compat/redirect")}, redirected to default={Plain("/landing")}\nGoogle homepage: {_liveHome}\nGoogle results: {_liveSearch}\nStage: {_step}";
    private static bool LoadedGoogle(Tab tab, string path) => Kit.WKPageGetEstimatedProgress(tab.Page) >= .98 &&
        Uri.TryCreate(Kit.ReadUrl(tab.Page), UriKind.Absolute, out var current) && SearchCompatibility.MatchesSearch(current) &&
        current.AbsolutePath == path;
    private static bool Rules() => new[] {"https://www.google.com/","https://www.google.com/search?q=x"}.All(u => SearchCompatibility.MatchesSearch(new Uri(u))) &&
        new[] {"http://www.google.com/","https://www.google.com:444/","https://name@www.google.com/","https://www.google.com/sorry/","https://accounts.google.com/","https://www.google.com.example/","https://www.google.com/url"}.All(u => !SearchCompatibility.MatchesSearch(new Uri(u)));

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void JsCallback(IntPtr result, IntPtr error, IntPtr info);
    private static readonly JsCallback s_js = (_, _, _) => { };
    [DllImport("WebKit2.dll")]
    private static extern void WKPageEvaluateJavaScriptInMainFrame(IntPtr page, IntPtr script, IntPtr context, JsCallback callback);
    private static void Evaluate(IntPtr page, string js)
    {
        var script = Kit.WKStringCreateWithUTF8CString(js);
        try { WKPageEvaluateJavaScriptInMainFrame(page,script,IntPtr.Zero,s_js); }
        finally { Kit.Release(script); }
    }
    public void Dispose() => _server.Stop();
}
