using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Runtime.InteropServices;

internal sealed partial class NavigationVisualCheck : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly List<string> _results = [];
    private int _phase;
    private readonly bool _streamCheck=Environment.GetEnvironmentVariable("SCARFARI_QA_STREAM_CHAT")=="1";
    private const string StreamingHtml="""
        <!doctype html><html><head><title>Streaming fixture warming</title><style>
        *{box-sizing:border-box} body{margin:0;background:#202123;color:#e1e2e4;font:16px system-ui;display:grid;grid-template-columns:210px 1fr;height:100vh;overflow:hidden}
        aside{background:#151617;padding:1rem;overflow:hidden} aside div{padding:9px 0;border-bottom:1px solid #25272e}
        main{overflow:auto;position:relative;scroll-behavior:auto} header{z-index:1;position:sticky;top:0;padding:1em;background:#202123ae;backdrop-filter:blur(10px);border-bottom:1px solid #32343a}
        article{margin:0 auto;padding:13px 16px;max-width:780px;line-height:1.58;border-bottom:1px solid #303135}
        article:nth-child(even){background:#26272b;box-shadow:0 7px 12px #10101318} code{color:#afeccf}
        pre{padding:1em;border:1px solid #555;background:#151617;border-radius:14px;white-space:pre-wrap}
        </style></head><body><aside id="rail"></aside><main id="scroller"><header>Conversation performance fixture</header><section id="thread"></section></main>
        <script>
        const sample=' This is synthetic conversation text with line wraps and layout work. It makes no requests and stores no data. ';
        for(let i=0;i<36;i++){const row=document.createElement('div');row.textContent='Conversation '+i;rail.append(row);}
        for(let i=0;i<310;i++){const row=document.createElement('article');row.textContent='Message '+i+sample.repeat(2);if(i%8===0){const code=document.createElement('pre');code.textContent=sample.repeat(3);row.append(code);}thread.append(row);}
        const live=document.createElement('article');thread.append(live);scroller.scrollTop=scroller.scrollHeight;
        let frames=[], began=0, previous=0, count=0, warm=0;
        function draw(now) {
         if(!warm)warm=now;
         if(now-warm<900){requestAnimationFrame(draw);return;}
         if(!began)began=now;
         if(previous)frames.push(now-previous);
         previous=now;count++;
         if(count%3===0){live.append(sample.slice(0,28));scroller.scrollTop=scroller.scrollHeight;}
         if(count%18===0){const next=document.createElement('code');next.textContent=sample;live.append(next);}
         if(now-began<5500){requestAnimationFrame(draw);return;}
         frames.sort((a,b)=>a-b);const pct=p=>frames[Math.min(frames.length-1,Math.floor(frames.length*p))].toFixed(1);
         document.title='stream-done:'+JSON.stringify({duration:Math.round(now-began),frames:frames.length,p50:pct(.5),p95:pct(.95),max:pct(1),over34:frames.filter(x=>x>34).length,over50:frames.filter(x=>x>50).length,visible:!document.hidden});
        }
        requestAnimationFrame(draw);
        </script></body></html>
        """;
    private (string Text,int Code)? TickStreaming(Tab current, Action<Tab,string> navigate,Func<string> title)
    {
        if(_phase==0) {
            _cadenceGaps.Clear();
            _lastCadence=Stamp;
            _cadenceTimer.Tick+=(_,_)=>{long now=Stamp;_cadenceGaps.Add(Between(_lastCadence,now));_lastCadence=now;};
            _cadenceTimer.Start();
            _phase=1; _until=Environment.TickCount64+22000;
            navigate(current,UriFor("stream"));
            return null;
        }
        string value=title();
        if(value.StartsWith("stream-done:",StringComparison.Ordinal)) {
            _cadenceTimer.Stop();
            return ($"PASS: local chat-style stream; DOM rAF timing {value[12..]}; native UI Timer {Brief(_cadenceGaps)}. Not monitor refresh or chatgpt.com.",0);
        }
        if(current.RendererStopped || Environment.TickCount64>_until) {
            _cadenceTimer.Stop();
            return ($"FAIL: synthetic stream did not complete: {value}; renderer stopped={current.RendererStopped}; UI Timer {Brief(_cadenceGaps)}",1);
        }
        return null;
    }
    private long _until;
    private long _probeSent;
    private readonly bool _cadenceCheck=Environment.GetEnvironmentVariable("SCARFARI_QA_NAV_CADENCE")=="1";
    private readonly System.Windows.Forms.Timer _cadenceTimer=new() { Interval=15 };
    private readonly List<double> _cadenceGaps=[], _clickReturns=[], _clickQueueGaps=[], _switchGapMax=[];
    private long _lastCadence, _issuedAt, _redRequestAt, _blueRequestAt;
    private int _cadenceBeforeClick, _redTries, _blueTries;
    private bool _identityChecks=true;
    private static long Stamp=>System.Diagnostics.Stopwatch.GetTimestamp();
    private static double Between(long from,long to)=>System.Diagnostics.Stopwatch.GetElapsedTime(from,to).TotalMilliseconds;
    private static string Ms(double value)=>value.ToString("F1",System.Globalization.CultureInfo.InvariantCulture);
    private static string Brief(List<double> values) {
        if(values.Count==0)return "none";
        var sorted=values.OrderBy(v=>v).ToArray();
        return $"n={sorted.Length} median={Ms(sorted[sorted.Length/2])}ms p90={Ms(sorted[(int)Math.Ceiling(sorted.Length*.9)-1])}ms max={Ms(sorted[^1])}ms";
    }

    private (string Text,int Code)? TickCadence(Tab current,Action<string> add,Action<Tab,string> navigate,
        Func<Tab,string> address,Func<string> title,Func<Tab,bool,bool> painted)
    {
        if (_phase>0 && Between(_issuedAt,Stamp)>15000 && _phase<=2)
            return ($"FAIL: local {(_phase==1?"red":"blue")} paint was not verified within 15 s",1);
        switch(_phase) {
        case 0:
            _cadenceTimer.Tick+=(_,_)=>{
                long now=Stamp;
                if(_lastCadence!=0)_cadenceGaps.Add(Between(_lastCadence,now));
                _lastCadence=now;
            };
            _lastCadence=Stamp; _cadenceTimer.Start();
            _first=current; _issuedAt=Stamp;
            navigate(current,UriFor("red"));
            _results.Add($"Red dispatch return={Ms(Between(_issuedAt,Stamp))}ms");
            _phase=1; return null;
        case 1:
            if(title()!="Navigation fixture red" || address(current)!=UriFor("red"))return null;
            _redTries++;
            if(!painted(current,false))return null;
            long red=System.Threading.Interlocked.Read(ref _redRequestAt);
            _results.Add($"Red request={Ms(red==0?0:Between(_issuedAt,red))}ms; verified visual upper bound={Ms(Between(_issuedAt,Stamp))}ms, samples={_redTries}, poll=220ms");
            _issuedAt=Stamp;add(UriFor("blue"));
            _results.Add($"Blue new-tab and dispatch return={Ms(Between(_issuedAt,Stamp))}ms");
            _phase=2; return null;
        case 2:
            if(title()!="Navigation fixture blue" || address(current)!=UriFor("blue"))return null;
            _blueTries++;
            if(!painted(current,true))return null;
            long blue=System.Threading.Interlocked.Read(ref _blueRequestAt);
            _results.Add($"Blue request={Ms(blue==0?0:Between(_issuedAt,blue))}ms; verified visual upper bound={Ms(Between(_issuedAt,Stamp))}ms, samples={_blueTries}, poll=220ms");
            _results.Add("Initial navigation message-loop timer: "+Brief(_cadenceGaps));
            _second=current;
            if (Environment.GetEnvironmentVariable("SCARFARI_QA_NAV_SIDEKICK")=="1") {
                var controls=current.Host.FindForm()?.Controls;
                var toolbar=controls?.OfType<SafariToolbar>().FirstOrDefault();
                var sidekick=controls?.OfType<Sidechick>().FirstOrDefault();
                if(toolbar is null || sidekick is null) return ("FAIL: Sidekick timing controls missing",1);
                if(!sidekick.Visible)toolbar.ClickSidebarForSmoke();
                if(!sidekick.Visible) return ("FAIL: Sidekick did not open",1);
                _results.Add("Sidekick open for tab activation timings");
            }
            _lastCadence=Stamp; _cadenceGaps.Clear();
            _phase=3; return null;
        default:
            if(_phase>=4 && _cadenceGaps.Count>_cadenceBeforeClick)
                _switchGapMax.Add(_cadenceGaps.Skip(_cadenceBeforeClick).Max());
            if(_phase==27) {
                _cadenceTimer.Stop();
                _results.Add($"Real tab activation callback return: {Brief(_clickReturns)}");
                _results.Add($"Next posted UI callback after tab activation: {Brief(_clickQueueGaps)}");
                _results.Add($"Toggle phase message-loop timer: {Brief(_cadenceGaps)}");
                _results.Add($"Worst timer gap per switch: {Brief(_switchGapMax)}");
                _results.Add($"{(_identityChecks?"PASS":"FAIL")}: 24 accessibility-click tab switches matched visible host and address.");
                return (string.Join(Environment.NewLine,_results),_identityChecks?0:1);
            }
            bool redNext=current==_second;
            Tab target=redNext?_first!:_second!;
            if(target.Label is null) return ("FAIL: exposed tab button unavailable",1);
            _cadenceBeforeClick=_cadenceGaps.Count;
            long start=Stamp; target.Label.AccessibilityObject.DoDefaultAction();
            long returned=Stamp; _clickReturns.Add(Between(start,returned));
            _identityChecks &= target.Host.Visible && !current.Host.Visible && address(target)==UriFor(redNext?"red":"blue");
            target.Label.BeginInvoke((Action)(()=>_clickQueueGaps.Add(Between(returned,Stamp))));
            _phase++; return null;
        }
    }
    private Tab? _first, _second;
    private bool _examplePainted, _retriedExample;
    private string? _bridgeTint, _bridgeReader;
    private Task<bool?>? _bridgeGesture;
    private readonly bool _bridgeCheck = Environment.GetEnvironmentVariable("SCARFARI_QA_SCRIPT_BRIDGE") == "1";
    internal NavigationVisualCheck()
    {
        LocalOriginPolicy.StartFixture(_listener);
        _ = Serve();
    }
    private string UriFor(string id) => $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/{id}";
    internal string FaviconFixtureAddress=>UriFor("favicon-fixture");
    private async Task Serve()
    {
        try {
            while (true) {
                using var client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
                using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
                string path = ((await reader.ReadLineAsync().ConfigureAwait(false)) ?? "").Split(' ').ElementAtOrDefault(1) ?? "";
                while (await reader.ReadLineAsync().ConfigureAwait(false) is { Length: > 0 }) { }
                if(path=="/favicon-fixture.png" && Environment.GetEnvironmentVariable("SCARFARI_QA_FAVICONS")=="1"){
                    using var image=new Bitmap(24,24);
                    using(var g=Graphics.FromImage(image))g.Clear(Color.FromArgb(31,151,224));
                    using var bytes=new MemoryStream();image.Save(bytes,System.Drawing.Imaging.ImageFormat.Png);
                    await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: image/png\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n")).ConfigureAwait(false);
                    await stream.WriteAsync(bytes.ToArray()).ConfigureAwait(false);
                    continue;
                }
                string id = path == "/red" ? "red" : "blue";
                if (_cadenceCheck) {
                    if(path=="/red")System.Threading.Interlocked.CompareExchange(ref _redRequestAt,Stamp,0);
                    else if(path=="/blue")System.Threading.Interlocked.CompareExchange(ref _blueRequestAt,Stamp,0);
                }
                var html = $"<!doctype html><title>Navigation fixture {id}</title><body style='margin:0;background:{(id=="red"?"#641c20":"#123b66")};color:white'><h1>Navigation fixture {id}</h1></body>";
                if (_bridgeCheck) html += "<article><p>Scarfari checks this locally generated article without accessing any browsing history. " +
                    "The text is long enough to verify the Reader extracts the visible article from a real page rather than returning a placeholder. " +
                    "The other two checks use the theme color and visible page gesture eligibility.</p></article>" +
                    "<div aria-hidden='true' style='position:fixed;left:56%;top:0;width:44%;height:100%;background:#2862aa'></div>";
                if(path=="/stream" && _streamCheck)html=StreamingHtml;
                if(path=="/wheel" && ScrollFixture)html=NativeWheelFixtureHtml;
                if(path=="/favicon-fixture")html="<!doctype html><title>Favicon fixture</title><link rel='icon' href='/favicon-fixture.png'><body>Local favicon check</body>";
                var data = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nContent-Length: {html.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n{html}");
                await stream.WriteAsync(data).ConfigureAwait(false);
            }
        } catch (SocketException) { } catch (ObjectDisposedException) { } catch (IOException) { }
    }
    internal (string Text, int Code)? Tick(Tab current, Action<string> add, Action<Tab> select, Action<Tab,string> navigate, Func<Tab,string> address, Action reload)
    {
        string title() => current.Page == IntPtr.Zero ? "" : Kit.ConsumeString(Kit.WKPageCopyTitle(current.Page));
        bool painted(Tab tab, bool blue)
        {
            using var frame = tab.CaptureResizeFrame();
            if (frame is null) return false;
            var pixel = frame.GetPixel(frame.Width / 2, frame.Height / 2);
            return blue ? pixel.B > pixel.R + 30 && pixel.B > 60 : pixel.R > pixel.B + 30 && pixel.R > 60;
        }
        if (_streamCheck) return TickStreaming(current,navigate,title);
        if (_cadenceCheck) return TickCadence(current,add,navigate,address,title,painted);
        void next(int ms) { _phase++; _until=Environment.TickCount64 + ms; _probeSent=0; }
        bool expired() => Environment.TickCount64 > _until;
        void status(string tag) => _results.Add($"{tag}: title={title()} address={address(current)} progress={(current.Page==0?0:Kit.WKPageGetEstimatedProgress(current.Page)):0.00} failure={current.NavigationFailure ?? "none"}");
        switch (_phase) {
        case 0:
            if (Environment.GetEnvironmentVariable("SCARFARI_QA_FIRST_GOOGLE") == "1") {
                navigate(current,"https://www.google.com/"); _phase=9; next(24000); break;
            }
            if (Environment.GetEnvironmentVariable("SCARFARI_QA_DIRECT_EXAMPLE") == "1") {
                navigate(current,"https://example.com/"); _phase=3; next(20000); break;
            }
            _first=current; navigate(current, UriFor("red")); next(10000); break;
        case 1:
            if (title()=="Navigation fixture red" && address(current)==UriFor("red") && painted(current,false)) {
                _results.Add("PASS: first tab address and painted red content.");
                if (_bridgeCheck) {
                    PageChrome.Sample(current.Page,result=>_bridgeTint=result);
                    ReaderExtraction.Start(current.Page,result=>_bridgeReader=result);
                    _bridgeGesture=PrecisionHistoryPageCheck.ProbeForFixture(current.Page,.50,.07);
                    _phase=11;next(8000);
                } else { add(UriFor("blue")); next(10000); }
            } else if(expired()) { status("FAIL: first tab did not display the loopback fixture"); add(UriFor("blue"));next(10000); }
            break;
        case 2:
            _second=current;
            if (title()=="Navigation fixture blue" && address(current)==UriFor("blue") && painted(current,true)) {
                _results.Add("PASS: second tab address and painted blue content.");
                bool identities=true;
                for(int i=0;i<8;i++){
                    select(_first!); identities &= _first!.Host.Visible && !_second.Host.Visible && address(_first)==UriFor("red");
                    select(_second); identities &= _second.Host.Visible && !_first!.Host.Visible && address(_second)==UriFor("blue");
                }
                _results.Add((identities?"PASS":"FAIL")+": eight rapid tab switches kept exactly one visible host and the corresponding address.");
                select(_first!);next(5000);
            } else if(expired()) {status("FAIL: second tab did not display the loopback fixture"); select(_first!);next(5000);}
            break;
        case 3:
            if (painted(current,false)) {
                _results.Add("PASS: red content repainted after switching back.");
                if (Environment.GetEnvironmentVariable("SCARFARI_QA_NEW_PUBLIC_TAB") == "1") add("https://example.com/");
                else navigate(current,"https://example.com/");
                next(16000);
            }
            else if(expired()){status("FAIL: return paint");navigate(current,"https://example.com/");next(16000);}
            break;
        case 4:
            if (address(current).StartsWith("https://example.com/",StringComparison.Ordinal) && Kit.WKPageGetEstimatedProgress(current.Page) >= .98) {
                if (!_examplePainted) {
                    using var frame=current.CaptureResizeFrame();
                    if (frame is not null) {
                        var background=frame.GetPixel(4,4);
                        int contrast=0;
                        for(int y=24;y<frame.Height*2/3;y+=5) for(int x=20;x<frame.Width-20;x+=5) {
                            var px=frame.GetPixel(x,y);
                            if (Math.Abs(px.R-background.R)+Math.Abs(px.G-background.G)+Math.Abs(px.B-background.B)>72) contrast++;
                        }
                        _examplePainted=contrast>25;
                    }
                }
                EvaluateThrottled(current.Page,"document.title='scarfari-example:state='+document.readyState+';body='+Boolean(document.querySelector('body p')?.textContent.includes('documentation examples'))+';length='+(document.body?.textContent.trim().length||0);");
            }
            if ((_examplePainted && title().Contains("body=true")) || expired()) {
                bool ok=_examplePainted && title().Contains("body=true");
                if(!ok && !_retriedExample && Environment.GetEnvironmentVariable("SCARFARI_QA_RELOAD_STALLED")=="1") {
                    int before=current.ViewGeneration;
                    reload();
                    _retriedExample=true;
                    _probeSent=0;
                    _until=Environment.TickCount64+18000;
                    _results.Add(current.ViewGeneration!=before ? "PASS: Reload replaced the stalled view." : "FAIL: Reload did not replace the stalled view.");
                    break;
                }
                status(ok?"PASS: public example.com body and paint":"UNVERIFIED: public example.com body or paint");
                _results.Add($"example.com captured local contrast={_examplePainted}");
                if (_retriedExample || Environment.GetEnvironmentVariable("SCARFARI_QA_FRESH_CROSS_SITE") == "1") {
                    bool history=Kit.WKPageCanGoBack(current.Page);
                    _results.Add(history ? "PASS: WebKit Back history survived the address change." : "FAIL: lost native Back history.");
                }
                if (Environment.GetEnvironmentVariable("SCARFARI_QA_APPLE") == "1") {
                    navigate(current,"https://www.apple.com/"); _phase=5; next(26000);
                    break;
                }
                if (Environment.GetEnvironmentVariable("SCARFARI_QA_SKIP_GOOGLE") == "1") {
                    _results.Add("SKIP: Public Google rerun after challenge; use the prior separate results observation.");
                    return (string.Join(Environment.NewLine,_results),_results.Any(s=>s.StartsWith("FAIL")||s.StartsWith("UNVERIFIED"))?1:0);
                }
                navigate(current,"https://www.google.com/search?q=WebKit+browser+engine");next(38000);
            }
            break;
        case 6:
            if (title().StartsWith("scarfari-apple:main",StringComparison.Ordinal) || current.RendererStopped || expired()) {
                bool dom=title().StartsWith("scarfari-apple:main",StringComparison.Ordinal);
                using var frame=dom ? current.CaptureResizeFrame() : null;
                int ink=0;
                if (frame is not null) {
                    var bg=frame.GetPixel(5,frame.Height/3);
                    for(int y=frame.Height/4;y<frame.Height*3/4;y+=6)
                        for(int x=10;x<frame.Width-10;x+=6) {
                            var px=frame.GetPixel(x,y);
                            if(Math.Abs(px.R-bg.R)+Math.Abs(px.G-bg.G)+Math.Abs(px.B-bg.B)>85) ink++;
                        }
                }
                if (Environment.GetEnvironmentVariable("SCARFARI_QA_APPLE_CHROME")=="1" && frame is not null &&
                    current.Host.FindForm() is Browser owner && WebsiteTopEdge.Sample(frame).HasValue &&
                    !owner.RenderedWebsiteTopEdgeForFixture(current).HasValue && !expired()) return null;
                status(dom && ink>60 ? $"PASS: Apple main content DOM and paint ({ink} samples)" :
                    $"FAIL: Apple main content DOM={dom}, paint={ink}, rendererStopped={current.RendererStopped}");
                if (Environment.GetEnvironmentVariable("SCARFARI_QA_APPLE_CHROME") == "1" && frame is not null) {
                    var form=current.Host.FindForm();
                    var toolbar=form?.Controls.OfType<SafariToolbar>().FirstOrDefault()?.Palette;
                    var tabs=form?.Controls.OfType<SafariTabStrip>().FirstOrDefault()?.WebsitePalette;
                    var top=WebsiteTopEdge.Sample(frame);
                    bool match=top is {} edge && toolbar is {} palette && palette.Light==ChromePalette.Matching(edge).Light &&
                        toolbar==tabs && toolbar.Value.Frame.ToArgb()==edge.ToArgb();
                    status($"{(match ? "PASS" : "UNVERIFIED")}: Apple website edge={top}, toolbar={toolbar?.Frame}, tabs={tabs?.Frame}");
                }
                if (Environment.GetEnvironmentVariable("SCARFARI_QA_PUBLIC_TABS") == "1") {
                    add("https://www.google.com/"); next(20000);
                    break;
                }
                return (string.Join(Environment.NewLine,_results),_results.Any(s=>s.StartsWith("FAIL")||s.StartsWith("UNVERIFIED"))?1:0);
            }
            if(address(current).StartsWith("https://www.apple.com/")) {
                bool debug=Environment.GetEnvironmentVariable("SCARFARI_QA_APPLE_CHROME_TRACE")=="1";
                string trace=debug ? """;{const edge=document.elementFromPoint(innerWidth/3,9);const record=[];for(let n=edge,d=0;n&&d<7;n=n.parentElement,d++) {const r=n.getBoundingClientRect();record.push([n.tagName,r.height,getComputedStyle(n).backgroundColor,getComputedStyle(n,"::before").backgroundColor,getComputedStyle(n,"::after").backgroundColor].join('/'));}document.title+=': '+record.join(' | ');}""" : "";
                EvaluateThrottled(current.Page,"if(document.readyState==='complete' && (document.querySelector('main')?.innerText.trim().length||0)>40) {document.title='scarfari-apple:main'"+trace+";}");
            }
            break;
        case 7:
            if (title()=="scarfari-public:google" || current.RendererStopped || expired()) {
                status(title()=="scarfari-public:google" ? "PASS: Google homepage search form" : $"UNVERIFIED: Google homepage; rendererStopped={current.RendererStopped}");
                _second=current;
                add("https://chatgpt.com/");next(22000);
                break;
            }
            if(address(current).StartsWith("https://www.google.com/"))
                EvaluateThrottled(current.Page,"if(location.pathname==='/'&&document.querySelector('textarea[name=q],input[name=q]'))document.title='scarfari-public:google';");
            break;
        case 8:
            if (title()=="scarfari-public:chatgpt" || current.RendererStopped || expired()) {
                status(title()=="scarfari-public:chatgpt" ? "PASS: ChatGPT public composer DOM" : $"UNVERIFIED: ChatGPT public composer; rendererStopped={current.RendererStopped}");
                select(_second!);next(6500);
                break;
            }
            if (address(current).StartsWith("https://chatgpt.com/"))
                EvaluateThrottled(current.Page,"if(document.querySelector('#prompt-textarea,[data-testid=composer-input]'))document.title='scarfari-public:chatgpt';");
            break;
        case 9:
            if(title()=="scarfari-public:google" || current.RendererStopped || expired()) {
                status(title()=="scarfari-public:google" ? "PASS: Google homepage DOM restored after tab switch" : $"UNVERIFIED: tab switch to Google; rendererStopped={current.RendererStopped}");
                return (string.Join(Environment.NewLine,_results),_results.Any(s=>s.StartsWith("FAIL")||s.StartsWith("UNVERIFIED"))?1:0);
            }
            break;
        case 12:
            if (current.RendererStopped) {
                status("FAIL: renderer did not survive the three normal page features");
                return (string.Join(Environment.NewLine,_results),1);
            }
            if ((_bridgeTint is not null && _bridgeReader is not null && _bridgeGesture?.IsCompleted==true) || expired()) {
                bool tint=PageChrome.Parse(_bridgeTint ?? "",UriFor("red")) is not null;
                bool reader=ReaderExtraction.Parse(_bridgeReader ?? "",new Uri(UriFor("red"))) is not null;
                bool gesture=_bridgeGesture is { IsCompletedSuccessfully:true } && _bridgeGesture.Result.HasValue;
                var samples=PageChrome.ParsePageSwatches(_bridgeTint ?? "",UriFor("red"));
                bool backdrop=samples is {Length:15} && samples.Any(c=>c.B>c.R+40) && samples.Any(c=>c.R>c.B+40);
                bool all=tint && reader && gesture && backdrop;
                _results.Add($"Website backdrop test: distinct authored colors={backdrop}; swatches={samples?.Length ?? 0}.");
                _results.Add($"{(all ? "PASS" : "FAIL")}: native no-argument script callbacks; tint={tint}; reader={reader}; swipe={gesture}.");
                if(!all) return (string.Join(Environment.NewLine,_results),1);
                add(UriFor("blue"));_phase=1;next(10000);
            }
            break;
        case 10:
        case 11:
            if (current.RendererStopped) {
                status("FAIL: Google renderer stopped during normal homepage navigation");
                return (string.Join(Environment.NewLine,_results),1);
            }
            if (Uri.TryCreate(address(current),UriKind.Absolute,out var currentUrl) &&
                currentUrl.AbsolutePath.StartsWith("/sorry",StringComparison.OrdinalIgnoreCase)) {
                _results.Add("SKIP: Google requested verification; no interaction attempted.");
                return (string.Join(Environment.NewLine,_results),2);
            }
            if (_phase==10) {
                if (title()=="scarfari-google:homepage" && Kit.WKPageGetEstimatedProgress(current.Page)>=.98) {
                    status("PASS: Google homepage search control");
                    next(15000);
                } else if(expired()) {
                    status("UNVERIFIED: Google did not complete homepage");
                    return (string.Join(Environment.NewLine,_results),2);
                } else if (currentUrl?.Host=="www.google.com") {
                    EvaluateThrottled(current.Page,"if(location.pathname==='/' && document.querySelector('textarea[name=q],input[name=q]'))document.title='scarfari-google:homepage';");
                }
            } else if(expired()) {
                bool present=title()=="scarfari-google:homepage";
                using var frame=present ? current.CaptureResizeFrame() : null;
                int contrast=0;
                if(frame is not null) {
                    var sample=frame.GetPixel(4,4);
                    for(int y=16;y<frame.Height*3/4;y+=6) for(int x=10;x<frame.Width-10;x+=6) {
                        var px=frame.GetPixel(x,y);
                        if(Math.Abs(px.R-sample.R)+Math.Abs(px.G-sample.G)+Math.Abs(px.B-sample.B)>80) contrast++;
                    }
                }
                status(present && contrast>30 ? $"PASS: Google painted and stayed live for 15 seconds ({contrast} contrasting samples)" :
                    $"UNVERIFIED: Google initial form not visibly repainted ({contrast} contrast samples)");
                return (string.Join(Environment.NewLine,_results),present && contrast>30 ? 0 : 2);
            }
            break;
        case 5:
            if (title()=="scarfari-google:results" || expired()) {
                status(title()=="scarfari-google:results"?"PASS: Google results DOM":"UNVERIFIED: Google results DOM");
                return (string.Join(Environment.NewLine,_results),_results.Any(s=>s.StartsWith("FAIL")||s.StartsWith("UNVERIFIED"))?1:0);
            }
            if (address(current).StartsWith("https://www.google.com/"))
                EvaluateThrottled(current.Page,"if(location.pathname==='/search' && document.querySelector('#search h3,#rso h3,main a h3'))document.title='scarfari-google:results';");
            break;
        }
        return null;
    }
    private void EvaluateThrottled(IntPtr page,string script)
    {
        if(page==0 || Environment.TickCount64-_probeSent<400)return;
        _probeSent=Environment.TickCount64;
        IntPtr value=Kit.WKStringCreateWithUTF8CString(script);
        try { WKPageEvaluateJavaScriptInMainFrame(page,value,0,s_js); }
        finally { Kit.Release(value); }
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void JsCallback(IntPtr result, IntPtr error, IntPtr context);
    private static readonly JsCallback s_js=(_,_,_)=>{};
    [DllImport("WebKit2.dll")]
    private static extern void WKPageEvaluateJavaScriptInMainFrame(IntPtr page,IntPtr script,IntPtr context,JsCallback callback);
    public void Dispose(){_scrollFixtureTimer.Dispose();_cadenceTimer.Dispose();_listener.Stop();}
}
