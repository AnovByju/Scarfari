using System.Net;
using System.Net.Sockets;
using System.Text;

internal sealed partial class Browser
{
    private sealed class SecurityLoopback : IDisposable
    {
        private readonly TcpListener _listener=new(IPAddress.Loopback,0);
        private readonly CancellationTokenSource _cancel=new();
        private int _denyRequests;
        internal int DenyRequests=>Volatile.Read(ref _denyRequests);
        internal string Address{get;}

        internal SecurityLoopback()
        {
            LocalOriginPolicy.StartFixture(_listener);
            Address=$"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
            _=Serve(_cancel.Token);
        }

        private async Task Serve(CancellationToken token)
        {
            try{
                while(!token.IsCancellationRequested){
                    using var client=await _listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
                    await using var stream=client.GetStream();
                    using var read=new StreamReader(stream,Encoding.ASCII,leaveOpen:true);
                    var line=await read.ReadLineAsync(token).ConfigureAwait(false);
                    if(line is null)continue;
                    if(line.StartsWith("GET /blocked ",StringComparison.Ordinal))Interlocked.Increment(ref _denyRequests);
                    while(await read.ReadLineAsync(token).ConfigureAwait(false) is {Length:>0}){}
                    const string page="<title>ScriptOff</title><script>document.title='ScriptOn'</script>";
                    var bytes=Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nContent-Length: {page.Length}\r\nConnection: close\r\nCache-Control: no-store\r\n\r\n{page}");
                    await stream.WriteAsync(bytes,token).ConfigureAwait(false);
                }
            }catch(Exception e)when(e is IOException or SocketException or OperationCanceledException or ObjectDisposedException){}
        }

        public void Dispose(){_cancel.Cancel();_listener.Stop();_cancel.Dispose();}
    }

    private SecurityLoopback? _securityFixtureServer;
    private Tab? _securityFixtureTab;
    private int _securityFixturePhase,_securityFixtureTicks,_securityFixtureDenied,_securityFixtureAllowed,_securityFixtureResponses;
    private bool _securityFixtureDone;

    private int VerifySecurityFixture()
    {
        if(_securityFixtureDone)return 1;
        if(++_securityFixtureTicks>60 || _context==0 || _store==0)return StopSecurityFixture(false);
        try{
            if(_securityFixturePhase==0){
                _securityFixtureServer=new SecurityLoopback();
                var host=new Panel{Visible=false,Width=120,Height=85};
                _area.Controls.Add(host);
                _securityFixtureTab=new Tab(host,_context,_store,()=>false,freshStart:true);
                _securityFixtureTab.SetSecuritySettings(false,(uri,response,finish)=>{
                    if(!HttpSecurityNavigation.IsHttp(uri) || !uri.IsLoopback)return false;
                    BeginInvoke((Action)(()=>{
                        bool blocked=uri.AbsolutePath=="/blocked";
                        if(blocked && !response)_securityFixtureDenied++;
                        if(!blocked && !response)_securityFixtureAllowed++;
                        if(response)_securityFixtureResponses++;
                        finish(!blocked);
                    }));
                    return true;
                });
                _securityFixturePhase=1;
                _securityFixtureTab.BeginVisitFromStart(_securityFixtureServer.Address+"/blocked");
                return 0;
            }
            if(_securityFixtureTab is not {} tab || _securityFixtureServer is not {} server)return StopSecurityFixture(false);
            if(server.DenyRequests!=0)return StopSecurityFixture(false);
            if(_securityFixturePhase==1){
                if(_securityFixtureDenied==0)return 0;
                _securityFixturePhase=2;
                tab.Load(server.Address+"/allowed");
                return 0;
            }
            if(tab.Page==0 || Kit.WKPageGetEstimatedProgress(tab.Page)<.99)return 0;
            string title=Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page));
            if(_securityFixturePhase==2){
                if(title!="ScriptOff")return title=="ScriptOn"?StopSecurityFixture(false):0;
                if(_securityFixtureAllowed!=1 || _securityFixtureResponses<1)return StopSecurityFixture(false);
                _securityFixturePhase=3;
                tab.SetSecuritySettings(true);
                tab.Load(server.Address+"/allowed?js=enabled");
                return 0;
            }
            if(title!="ScriptOn")return 0;
            return StopSecurityFixture(_securityFixtureAllowed==2 && _securityFixtureResponses>=2);
        }catch(Exception e)when(e is IOException or SocketException or InvalidOperationException or EntryPointNotFoundException){
            return StopSecurityFixture(false);
        }
    }

    private int StopSecurityFixture(bool success)
    {
        _securityFixtureTab?.Dispose();_securityFixtureTab=null;
        _securityFixtureServer?.Dispose();_securityFixtureServer=null;
        _securityFixtureDone=success;
        return success?1:-1;
    }
}