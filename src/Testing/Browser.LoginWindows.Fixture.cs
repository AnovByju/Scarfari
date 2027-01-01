using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

internal sealed partial class Browser
{
    private PopupFixtureServer? _popupFixture;
    private Tab? _popupFixtureOpener;
    private int _popupFixtureState,_popupFixtureTabs,_popupFixtureHistory,_popupFixtureMode;
    private long _popupFixtureStart,_popupFixtureWait;
    private const string PopupFixtureSwitch="SCARFARI_QA_LOGIN_WINDOWS";

    private bool RunLoginWindowFixture()
    {
        if(_smoke is not null && Environment.GetEnvironmentVariable("SCARFARI_QA_PASSWORD_FORM")=="1")return RunPasswordFormFixture();
        if(_smoke is not null && Environment.GetEnvironmentVariable("SCARFARI_QA_LINKS")=="1")return RunWebLinkFixture();
        if(_smoke is null || Environment.GetEnvironmentVariable(PopupFixtureSwitch)!="1")return false;
        void Done(bool pass,string result) {
            _popupFixture?.Dispose();
            FinishSmoke((pass?"PASS: ":"FAIL: ")+result,pass?0:1);
        }

        if(_popupFixture is null) {
            _popupFixture=new PopupFixtureServer();
            _popupFixtureStart=Environment.TickCount64;
        }
        if(Environment.TickCount64-_popupFixtureStart>32000) {
            Done(false,$"login popup fixture timed out in stage {_popupFixtureState}, mode {_popupFixtureMode}; opener={FixtureTitle(_popupFixtureOpener)}; child={FixtureTitle(_active)}; tabs={_items.Count}");
            return true;
        }
        string mode=_popupFixtureMode==0?"regular":"private";

        switch(_popupFixtureState) {
        case 0:
            if(_popupFixtureMode!=0)AddTab(false,privateTab:true);
            _popupFixtureOpener=_active;
            if(_popupFixtureOpener is not { } tab)break;
            _popupFixtureTabs=_items.Count;
            _popupFixtureHistory=_recentlyClosed.Count;
            NavigateTab(tab,_popupFixture.Origin+"/opener-"+mode);
            _popupFixtureState=1;
            break;
        case 1:
            if(FixtureTitle(_popupFixtureOpener)!="blocked")break;
            if(_items.Count!=_popupFixtureTabs || _popupFixture.UnsolicitedRequests!=0) {
                Done(false,"a popup opened without a user gesture");break;
            }
            FixtureClick(_popupFixtureOpener!,35,30);
            _popupFixtureState=2;
            break;
        case 2:
            if(FixtureTitle(_popupFixtureOpener)!="mark-"+mode)break;
            if(_items.Count!=_popupFixtureTabs || _active!=_popupFixtureOpener)break;
            if(_recentlyClosed.Count!=_popupFixtureHistory || _shortcutHistory.Any(x=>x.Address.Contains("/child-")) || _popupFixture.UnsolicitedRequests!=0) {
                Done(false,"popup callback entered history or unsolicited popup escaped");break;
            }
            FixtureClick(_popupFixtureOpener!,35,90);
            _popupFixtureState=3;
            break;
        case 3:
            if(FixtureTitle(_active)!="no-opener-"+mode)break;
            if(_items.Count!=_popupFixtureTabs+1 || _active?.LoginOpener!=_popupFixtureOpener ||
                HasPrivateTab(_active)!=(_popupFixtureMode!=0) ||
                (_popupFixtureMode!=0 && _privateTabs[_active!]!=_privateTabs[_popupFixtureOpener!])) {
                Done(false,"popup did not inherit the opener's private session");break;
            }
            if(BuildWindowSession()?.Tabs.Any(a=>a.Contains("/noopener-"))==true || _shortcutHistory.Any(x=>x.Address.Contains("/noopener-"))) {
                Done(false,"an auxiliary tab entered saved session state");break;
            }
            CloseTab(_active!);
            if(_popupFixtureMode==0) {
                _popupFixtureMode=1;_popupFixtureState=0;
            } else {
                CloseTab(_popupFixtureOpener!);
                _popupFixtureWait=Environment.TickCount64+200;
                _popupFixtureState=4;
            }
            break;
        case 4:
            if(Environment.TickCount64<_popupFixtureWait)break;
            Done(_privateTabs.Count==0 && _recentlyClosed.Count==_popupFixtureHistory,
                 "user gesture opened a new WebKit page; blank-to-navigation retained cookies and opener postMessage, script close restored the opener, target blank did not gain an opener, private identity was retained, and unsolicited popups were blocked.");
            break;
        }
        return true;
    }

    private static string FixtureTitle(Tab? tab)=>tab is {Page:var page} && page!=0
        ?Kit.ConsumeString(Kit.WKPageCopyTitle(page)):"";

    private static void FixtureClick(Tab tab,int x,int y)
    {
        var dpi=tab.Host.DeviceDpi;
        var point=(nint)(x*dpi/96 | (y*dpi/96)<<16);
        // Queue the same native page messages used for a left click, without moving
        // the cursor, sending global input, or evaluating script with a synthetic gesture.
        PostLoginFixtureMessage(tab.Window,0x0200,0,point);
        PostLoginFixtureMessage(tab.Window,0x0201,1,point);
        PostLoginFixtureMessage(tab.Window,0x0202,0,point);
    }

    [DllImport("user32.dll",EntryPoint="PostMessageW",ExactSpelling=true)]
    private static extern bool PostLoginFixtureMessage(nint hwnd,uint msg,nint wparam,nint lparam);

    private sealed class PopupFixtureServer : IDisposable
    {
        private readonly TcpListener _listener=new(IPAddress.Loopback,0);
        private readonly CancellationTokenSource _cancel=new();
        private int _unsolicited;
        internal int UnsolicitedRequests=>Volatile.Read(ref _unsolicited);
        internal string Origin { get; }

        internal PopupFixtureServer()
        {
            LocalOriginPolicy.StartFixture(_listener);
            Origin=$"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
            _=Serve(_cancel.Token);
        }

        private async Task Serve(CancellationToken cancellation)
        {
            try {
                while(!cancellation.IsCancellationRequested) {
                    var client=await _listener.AcceptTcpClientAsync(cancellation).ConfigureAwait(false);
                    _=Respond(client,cancellation);
                }
            } catch(Exception e) when(e is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
        }

        private async Task Respond(TcpClient client,CancellationToken cancellation)
        {
            try {
                using(client) {
                    using var stream=client.GetStream();
                    using var reader=new StreamReader(stream,Encoding.ASCII,leaveOpen:true);
                    var request=await reader.ReadLineAsync(cancellation).ConfigureAwait(false);
                    if(request is null)return;
                    string path=request.Split(' ',3).ElementAtOrDefault(1)??"";
                    string cookie=""; int contentLength=0;
                    while(await reader.ReadLineAsync(cancellation).ConfigureAwait(false) is {Length:>0} line) {
                        if(line.StartsWith("Cookie: ",StringComparison.OrdinalIgnoreCase))cookie=line[8..];
                        if(line.StartsWith("Content-Length: ",StringComparison.OrdinalIgnoreCase))int.TryParse(line[16..],out contentLength);
                    }
                    var mode=path.EndsWith("-private",StringComparison.Ordinal)?"private":"regular";
                    bool matching=cookie.Split(';',StringSplitOptions.TrimEntries).Contains("popup_fixture="+mode);
                    string extra="",body="",status="200 OK";
                    if(path=="/password-form" || path=="/password-form-mutate" || path=="/password-form-no-button") {
                        body="""
                        <!doctype html><meta charset="utf-8"><title>password-ready</title>
                        <form method="POST" action="/password-submit"><input type="hidden" name="authenticity_token" value="synthetic-csrf"><input name="login" autocomplete="username" value="fixture"><input name="password" type="password" autocomplete="current-password" value="fixture-only" autofocus><button style="position:absolute;left:0;top:80px;width:220px;height:45px">Sign in</button></form><script>document.forms[0].addEventListener("submit",()=>document.title="password-submitting");</script>
                        """;
                        if(path=="/password-form-mutate"){
                            // Exactly 16 listed controls before implicit submission; click grows
                            // the borrowed vector when the script prepends control seventeen.
                            body=body.Replace("<input type=\"hidden\" name=\"authenticity_token\" value=\"synthetic-csrf\">",string.Concat(Enumerable.Repeat("<input type=\"hidden\">",13))) +
                                """<script>document.querySelector("button").addEventListener("click",()=>{const i=document.createElement("input");i.type="hidden";i.name="authenticity_token";i.value="synthetic-csrf";document.forms[0].prepend(i);const marker=document.createElement("input");marker.type="hidden";document.forms[0].append(marker);marker.remove();},{once:true});</script>""";
                        }
                        if(path=="/password-form-no-button")body=body.Replace("<input name=\"login\" autocomplete=\"username\" value=\"fixture\">","<input type=\"hidden\" name=\"login\" value=\"fixture\">").Replace("<button style=\"position:absolute;left:0;top:80px;width:220px;height:45px\">Sign in</button>","");
                    } else if(path=="/password-submit") {
                        char[] posted= new char[Math.Clamp(contentLength,0,1024)];
                        int count=await reader.ReadBlockAsync(posted.AsMemory(),cancellation).ConfigureAwait(false);
                        bool ok=request.StartsWith("POST ",StringComparison.Ordinal) && count==posted.Length && new string(posted)=="authenticity_token=synthetic-csrf&login=fixture&password=fixture-only";
                        if(ok){status="303 See Other";extra="Location: /password-landing\r\nSet-Cookie: password_fixture=ok; Path=/; HttpOnly; SameSite=Lax\r\n";}else body="<!doctype html><title>bad-post</title>";
                    } else if(path=="/password-landing") {
                        bool signedIn=request.StartsWith("GET ",StringComparison.Ordinal) && cookie.Split(';',StringSplitOptions.TrimEntries).Contains("password_fixture=ok");
                        body=signedIn?"<!doctype html><title>password-posted</title>":"<!doctype html><title>bad-post</title>";
                    } else if(path.StartsWith("/opener-",StringComparison.Ordinal)) {
                        extra=$"Set-Cookie: popup_fixture={mode}; Path=/; SameSite=Lax\r\n";
                        body=$$"""
                        <!doctype html><meta charset="utf-8"><title>starting</title>
                        <style>body{margin:0}#open,#link{position:absolute;left:0;width:500px;height:60px;display:block}#open{top:0}#link{top:60px}</style>
                        <button id="open">Open test sign-in</button><a id="link" href="/noopener-{{mode}}" rel="noopener" target="_blank">Open test link</a>
                        <script>
                        let child;
                        if({{(cookie.Contains("popup_fixture=",StringComparison.Ordinal)?"true":"false")}})document.title='store-leak';
                        else setTimeout(()=>document.title=window.open('/unsolicited','_blank')?'escaped':'blocked',100);
                        addEventListener('message',e=>{if(e.origin===location.origin&&e.source===child)document.title=e.data});
                        document.getElementById('open').onclick=()=>{
                          child=window.open('','scarfariLoginFixture','popup,width=420,height=550');
                          if(!child){document.title='missing';return}
                          setTimeout(()=>child.location='/child-{{mode}}',1)
                        };
                        </script>
                        """;
                    } else if(path.StartsWith("/child-",StringComparison.Ordinal)) {
                        body=$$"""
                        <!doctype html><title>child</title><script>
                        if(opener){opener.postMessage('{{(matching?"mark-"+mode:"wrong-store")}}',location.origin);setTimeout(()=>close(),250)}
                        else document.title='wrong-opener';
                        </script>
                        """;
                    } else if(path.StartsWith("/noopener-",StringComparison.Ordinal)) {
                        body=$$"""
                        <!doctype html><title>pending</title><script>
                        document.title=(!opener&&{{(matching?"true":"false")}})?'no-opener-{{mode}}':'unexpected-opener-or-store';
                        </script>
                        """;
                    } else if(path.StartsWith("/links-",StringComparison.Ordinal)) {
                        extra=$"Set-Cookie: popup_fixture={mode}; Path=/; SameSite=Lax\r\n";
                        body=$$"""
                        <!doctype html><title>links-ready</title><style>body{margin:0}a{display:block;width:380px;height:55px;line-height:55px}</style>
                        <a href="/link-context-{{mode}}">Right click me</a><a href="/link-middle-{{mode}}">Middle click me</a>
                        <div style="height:60px">No link</div>
                        """;
                    } else if(path.StartsWith("/link-context-",StringComparison.Ordinal) || path.StartsWith("/link-middle-",StringComparison.Ordinal)) {
                        body=$"<!doctype html><title>{(matching?"link-loaded":"wrong-store")}</title>";
                    } else if(path=="/unsolicited") {
                        Interlocked.Increment(ref _unsolicited);
                    }
                    var bytes=Encoding.UTF8.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\n{extra}Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n{body}");
                    await stream.WriteAsync(bytes,cancellation).ConfigureAwait(false);
                }
            } catch(Exception e) when(e is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
        }

        public void Dispose(){_cancel.Cancel();_listener.Stop();_cancel.Dispose();}
    }
}
