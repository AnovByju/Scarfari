using System.Net;
using System.Net.Sockets;
using System.Text;

internal sealed partial class Browser
{
    private BundleLoopback? _adguardFixtureServer;
    private Tab? _adguardFixtureTab;
    private nint _adguardFixtureContext,_adguardFixtureStore;
    private int _adguardFixtureTicks,_adguardFixtureStage;
    private bool _adguardFixtureDone;
    private string? _adguardFixtureFailure;

    private int VerifyAdGuardBundleFixture()
    {
        if(_adguardFixtureDone)return 1;
        try{
            if(++_adguardFixtureTicks>68)return AdGuardFixtureFailed("timeout or bundle did not acknowledge initialization");
            if(_adguardFixtureStage==0) {
                _adguardFixtureServer=new BundleLoopback();
                var config=Kit.WKContextConfigurationCreate();
                if(config==0)return AdGuardFixtureFailed("WebKit context configuration creation failed");
                try{
                    if(!AdGuardBundle.Configure(config,fixture:true))return AdGuardFixtureFailed("bundle missing or context preflight failed");
                    _adguardFixtureContext=Kit.WKContextCreateWithConfiguration(config);
                }finally{Kit.Release(config);}
                if(!AdGuardBundle.Attach(_adguardFixtureContext,fixture:true))return AdGuardFixtureFailed("bundle client could not attach");
                _adguardFixtureStore=Kit.WKWebsiteDataStoreCreateNonPersistentDataStore();
                if(_adguardFixtureStore==0)return AdGuardFixtureFailed("ephemeral data store creation failed");
                var host=new Panel{Visible=false,Width=160,Height=100};_area.Controls.Add(host);
                _adguardFixtureTab=new Tab(host,_adguardFixtureContext,_adguardFixtureStore,()=>false,freshStart:true);
                _adguardFixtureStage=1;
                _adguardFixtureTab.BeginVisitFromStart(_adguardFixtureServer.First);
                return 0;
            }
            if(_adguardFixtureTab is not {} tab || tab.Page==0 || _adguardFixtureServer is not {} server)return AdGuardFixtureFailed("hidden page unavailable");
            string title=Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page));
            if(_adguardFixtureStage==1 && title is "FirstOk" or "FirstFail"){
                if(title=="FirstFail" || server.FirstImages<1)return AdGuardFixtureFailed("first-party resource was not allowed");
                _adguardFixtureStage=2;
                tab.Load(server.Third);
            }
            if(_adguardFixtureStage==2 && title is "ThirdOk" or "ThirdFail"){
                if(title=="ThirdFail" || server.BlockedImages!=0 || server.ControlImages<1)
                    return AdGuardFixtureFailed($"third-party request escaped blocking (fixture hits: blocked={server.BlockedImages}, control={server.ControlImages})");
                if(!AdGuardBundle.IsReady(_adguardFixtureContext))return AdGuardFixtureFailed("resources blocked without readiness handshake");
                _adguardFixtureDone=true;
                StopAdGuardBundleFixture();
                return 1;
            }
            return 0;
        }catch(Exception e)when(e is IOException or SocketException or InvalidOperationException or EntryPointNotFoundException){
            return AdGuardFixtureFailed(e.GetType().Name);
        }
    }

    private int AdGuardFixtureFailed(string reason)
    {
        _adguardFixtureFailure=reason;
        StopAdGuardBundleFixture();
        return -1;
    }

    private void StopAdGuardBundleFixture()
    {
        _adguardFixtureTab?.Dispose();_adguardFixtureTab=null;
        _adguardFixtureServer?.Dispose();_adguardFixtureServer=null;
        AdGuardBundle.Detach(_adguardFixtureContext);
        Kit.Release(_adguardFixtureStore);_adguardFixtureStore=0;
        Kit.Release(_adguardFixtureContext);_adguardFixtureContext=0;
    }

    private sealed class BundleLoopback : IDisposable
    {
        private readonly TcpListener _listener=new(IPAddress.Loopback,0);
        private readonly CancellationTokenSource _cancel=new();
        private readonly int _port;
        private int _first,_blocked,_control;
        internal int FirstImages=>Volatile.Read(ref _first);
        internal int BlockedImages=>Volatile.Read(ref _blocked);
        internal int ControlImages=>Volatile.Read(ref _control);
        internal string First=>$"http://localhost:{_port}/first";
        internal string Third=>$"http://127.0.0.1:{_port}/third";

        internal BundleLoopback()
        {
            LocalOriginPolicy.StartFixture(_listener, includeLocalhost:true);
            _port=((IPEndPoint)_listener.LocalEndpoint).Port;
            _=Listen(_cancel.Token);
        }

        private async Task Listen(CancellationToken token)
        {
            try{while(!token.IsCancellationRequested)_=Reply(await _listener.AcceptTcpClientAsync(token).ConfigureAwait(false),token);}
            catch(Exception e)when(e is SocketException or OperationCanceledException or ObjectDisposedException){}
        }

        private async Task Reply(TcpClient client,CancellationToken serverToken)
        {
            using(client)
            using(var linked=CancellationTokenSource.CreateLinkedTokenSource(serverToken)){
                linked.CancelAfter(2500);
                var token=linked.Token;
                try{
                    await using var stream=client.GetStream();
                    using var read=new StreamReader(stream,Encoding.ASCII,leaveOpen:true);
                    var request=await read.ReadLineAsync(token).ConfigureAwait(false);
                    if(request is null)return;
                    while(await read.ReadLineAsync(token).ConfigureAwait(false) is {Length:>0}){}
                    var path=request.Split(' ').ElementAtOrDefault(1);
                    string type="text/html";
                    byte[] data;
                    if(path is "/first.gif" or "/block.gif" or "/control.gif"){
                        if(path=="/first.gif")Interlocked.Increment(ref _first);
                        else if(path=="/block.gif")Interlocked.Increment(ref _blocked);
                        else Interlocked.Increment(ref _control);
                        type="image/gif";
                        data=Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7");
                    } else {
                        string markup=path switch{
                            "/first"=>"<!doctype html><title>FirstWait</title><img src='/first.gif' onload=\"document.title='FirstOk'\" onerror=\"document.title='FirstFail'\">",
                            "/third"=>$"<!doctype html><title>ThirdWait</title><script>let c=0,b=0;function done(){{if(c&&b)document.title=c===1&&b===1?'ThirdOk':'ThirdFail'}}</script><img src='/control.gif' onload='c=1;done()' onerror='c=2;done()'><img src='http://localhost:{_port}/block.gif' onload='b=2;done()' onerror='b=1;done()'>",
                            _=>"<!doctype html><title>Unknown test request</title>"
                        };
                        data=Encoding.ASCII.GetBytes(markup);
                    }
                    var header=Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: {type}\r\nContent-Length: {data.Length}\r\nConnection: close\r\nCache-Control: no-store\r\n\r\n");
                    await stream.WriteAsync(header,token).ConfigureAwait(false);
                    await stream.WriteAsync(data,token).ConfigureAwait(false);
                }catch(Exception e)when(e is SocketException or IOException or OperationCanceledException or ObjectDisposedException){}
            }
        }

        public void Dispose(){_cancel.Cancel();_listener.Stop();_cancel.Dispose();}
    }
}