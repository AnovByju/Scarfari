using System.Net;
using System.Net.Sockets;
using System.Text;

internal sealed partial class Browser
{
    private sealed class ProfileCookieServer : IDisposable
    {
        private readonly TcpListener _listener=new(IPAddress.Loopback,0);
        private readonly CancellationTokenSource _cancel=new();
        internal string Base{get;}
        internal ProfileCookieServer()
        {
            LocalOriginPolicy.StartFixture(_listener);
            Base=$"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
            _=Serve(_cancel.Token);
        }
        private async Task Serve(CancellationToken token)
        {
            try{
                while(!token.IsCancellationRequested){
                    using var client=await _listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
                    await using var stream=client.GetStream();
                    using var reader=new StreamReader(stream,Encoding.ASCII,leaveOpen:true);
                    var first=await reader.ReadLineAsync(token).ConfigureAwait(false);
                    if(first is null)continue;
                    string[] request=first.Split(' ',3);
                    bool cookie=false;
                    while(await reader.ReadLineAsync(token).ConfigureAwait(false) is {Length:>0} line)
                        if(line.StartsWith("Cookie:",StringComparison.OrdinalIgnoreCase))
                            cookie |= line[7..].Split(';').Any(x=>x.Trim()=="scarfari_fixture=work");
                    bool write=request.ElementAtOrDefault(1)=="/write";
                    string label=write?"CookieSet":cookie?"CookiePresent":"CookieAbsent";
                    string header=write?"Set-Cookie: scarfari_fixture=work; Path=/; Max-Age=1200; SameSite=Lax\r\n":"";
                    string body=$"<title>{label}</title>";
                    byte[] bytes=Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nContent-Length: {body.Length}\r\nConnection: close\r\nCache-Control: no-store\r\n{header}\r\n{body}");
                    await stream.WriteAsync(bytes,token).ConfigureAwait(false);
                }
            }catch(Exception error) when(error is IOException or SocketException or OperationCanceledException or ObjectDisposedException){}
        }
        public void Dispose(){_cancel.Cancel();_listener.Stop();_cancel.Dispose();}
    }

    private Tab? _profileFixtureWork,_profileFixtureSchool;
    private PreviewSiteSession? _profileFixtureWorkStore,_profileFixtureSchoolStore;
    private ProfileCookieServer? _profileFixtureServer;
    private int _profileFixtureTick,_profileFixturePhase;
    private bool _profileFixturePassed;
    private string _profileFixtureWorkId="",_profileFixtureSchoolId="";

    private nint OpenProfileFixtureStore(string id,out PreviewSiteSession? owner)
    {
        const string key="SCARFARI_QA_SESSION_ID";
        string? former=Environment.GetEnvironmentVariable(key);
        try{
            Environment.SetEnvironmentVariable(key,id);
            return PreviewSiteSession.Open(true,true,out owner);
        }finally{Environment.SetEnvironmentVariable(key,former);}
    }
    private Tab MakeProfileFixtureTab(nint store)
    {
        var host=new Panel{Visible=false,Width=240,Height=150};
        _area.Controls.Add(host);
        return new Tab(host,_context,store,()=>false,freshStart:true);
    }

    private int CheckProfileCookies()
    {
        if(_profileFixturePassed)return 1;
        if(++_profileFixtureTick>90)return StopProfileCookieFixture(false);
        try{
            if(_profileFixturePhase==0){
                var migrationRoot=Path.Combine(Path.GetTempPath(),"Scarfari Profile Fixture",Guid.NewGuid().ToString("N"));
                if(!NetworkProfileStorage.CheckMigration(migrationRoot))return StopProfileCookieFixture(false);
                _profileFixtureWorkId=Guid.NewGuid().ToString("N");
                _profileFixtureSchoolId=Guid.NewGuid().ToString("N");
                var work=OpenProfileFixtureStore(_profileFixtureWorkId,out _profileFixtureWorkStore);
                var school=OpenProfileFixtureStore(_profileFixtureSchoolId,out _profileFixtureSchoolStore);
                if(work==0 || school==0 || work==school)return StopProfileCookieFixture(false);
                _profileFixtureServer=new ProfileCookieServer();
                _profileFixtureWork=MakeProfileFixtureTab(work);_profileFixtureSchool=MakeProfileFixtureTab(school);
                _profileFixturePhase=1;
                _profileFixtureWork.BeginVisitFromStart(_profileFixtureServer.Base+"/write");
                return 0;
            }
            if(_profileFixturePhase==4){
                var logical=Path.Combine(Path.GetTempPath(),"Scarfari Profile Fixture",_profileFixtureWorkId);
                if(!NetworkProfileStorage.FixtureHasStore(logical,true))return 0;
                Console.Error.WriteLine("Profile fixture: durable SQLite header verified.");
                var reopened=OpenProfileFixtureStore(_profileFixtureWorkId,out _profileFixtureWorkStore);
                if(reopened==0)return StopProfileCookieFixture(false);
                _profileFixtureWork=MakeProfileFixtureTab(reopened);
                _profileFixturePhase=5;_profileFixtureWork.BeginVisitFromStart(_profileFixtureServer!.Base+"/read");
                return 0;
            }
            var workTab=_profileFixtureWork!;var schoolTab=_profileFixtureSchool!;
            string Title(Tab t)=>t.Page!=0 && Kit.WKPageGetEstimatedProgress(t.Page)>=.99
                ?Kit.ConsumeString(Kit.WKPageCopyTitle(t.Page)):"";
            var origin=_profileFixtureServer!.Base;
            if(_profileFixturePhase==1){
                if(Title(workTab)!="CookieSet")return 0;
                // Same origin, different profile data directories. A navigation to
                // this exact URL on school must not receive the work cookie.
                _profileFixturePhase=2;schoolTab.BeginVisitFromStart(origin+"/read");return 0;
            }
            if(_profileFixturePhase==2){
                var title=Title(schoolTab);
                if(title=="CookiePresent")return StopProfileCookieFixture(false);
                if(title!="CookieAbsent")return 0;
                _profileFixturePhase=3;workTab.Load(origin+"/read");return 0;
            }
            string observed=Title(workTab);
            if(observed=="CookieAbsent")return StopProfileCookieFixture(false);
            if(observed!="CookiePresent")return 0;
            if(_profileFixturePhase==3){
                WKPageSetPageZoomFactor(workTab.Page,1.5);
                if(PagePercent(workTab)!=150 || PagePercent(schoolTab)!=100)return StopProfileCookieFixture(false);
                // Dispose the first data store and create a fresh store for exactly the same logical profile.
                _profileFixtureWork!.Dispose();_profileFixtureWork=null;
                _profileFixtureWorkStore!.Dispose();_profileFixtureWorkStore=null;
                _profileFixturePhase=4;
                return 0;
            }
            return StopProfileCookieFixture(true);
        }catch(Exception ex) when(ex is IOException or SocketException or EntryPointNotFoundException or InvalidOperationException){
            Console.Error.WriteLine("Profile fixture failed: "+ex.GetType().Name+" "+ex.Message);
            return StopProfileCookieFixture(false);
        }
    }

    private int StopProfileCookieFixture(bool success)
    {
        Console.Error.WriteLine("Profile fixture: phase="+_profileFixturePhase+" tick="+_profileFixtureTick+" result="+success);
        _profileFixtureWork?.Dispose();_profileFixtureWork=null;
        _profileFixtureSchool?.Dispose();_profileFixtureSchool=null;
        _profileFixtureWorkStore?.Dispose();_profileFixtureWorkStore=null;
        _profileFixtureSchoolStore?.Dispose();_profileFixtureSchoolStore=null;
        _profileFixtureServer?.Dispose();_profileFixtureServer=null;
        if(success)_profileFixturePassed=true;
        return success?1:-1;
    }
}