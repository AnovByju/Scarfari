using System.Net;
using System.Net.Sockets;
using System.Text;

internal sealed partial class Browser
{
    private sealed class ContentFilterFixtureServer : IDisposable
    {
        private readonly TcpListener _server=new(IPAddress.Loopback,0);
        private readonly CancellationTokenSource _cancel=new();
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string,int> _seen=new();
        internal string Origin{get;}
        internal ContentFilterFixtureServer()
        {
            _server.Start();
            Origin=$"http://127.0.0.1:{((IPEndPoint)_server.LocalEndpoint).Port}";
            _=Serve(_cancel.Token);
        }
        internal int Hits(string path)=>_seen.GetValueOrDefault(path);
        private async Task Serve(CancellationToken token)
        {
            try{
                while(!token.IsCancellationRequested){
                    using var current=await _server.AcceptTcpClientAsync(token).ConfigureAwait(false);
                    await using var stream=current.GetStream();
                    using var read=new StreamReader(stream,Encoding.ASCII,leaveOpen:true);
                    var line=await read.ReadLineAsync(token).ConfigureAwait(false);
                    if(line is null)continue;
                    string path=line.Split(' ',3).ElementAtOrDefault(1)??"";
                    _seen.AddOrUpdate(path,1,(_,n)=>n+1);
                    while(await read.ReadLineAsync(token).ConfigureAwait(false) is {Length:>0}){}
                    string? stage=path.StartsWith("/probe?",StringComparison.Ordinal)?path[7..]:null;
                    string body=stage is "off" or "on" or "again"
                        ?$"<title>{stage}</title><img src='/scarfari-ad-test.png?{stage}'><img src='/ordinary.png?{stage}'>":"not an image";
                    string mime=stage is null?"text/plain":"text/html";
                    var bytes=Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: {mime}\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n{body}");
                    await stream.WriteAsync(bytes,token).ConfigureAwait(false);
                }
            }catch(Exception e) when(e is IOException or SocketException or OperationCanceledException or ObjectDisposedException){}
        }
        public void Dispose(){_cancel.Cancel();_server.Stop();_cancel.Dispose();}
    }
    private ContentFilterFixtureServer? _filterFixtureServer;
    private Tab? _filterFixtureTab;
    private Task<nint>? _filterFixtureBuild;
    private nint _filterFixtureNative;
    private string? _filterFixturePath;
    private int _filterFixtureState;
    private long _filterFixtureStarted;
    private bool _filterFixturePassed;

    private int CheckNativeAdGuard()
    {
        if(_filterFixturePassed)return 1;
        if(_filterFixtureBuild is null){
            if(!AdGuardFilter.CheckParser())return StopAdGuardFixture(false);
            _filterFixtureStarted=Environment.TickCount64;
            _filterFixturePath=Path.Combine(Path.GetTempPath(),"Scarfari AdGuard Fixture",Guid.NewGuid().ToString("N"));
            _filterFixtureBuild=AdGuardFilter.CompileFixture(_filterFixturePath);
            return 0;
        }
        if(Environment.TickCount64-_filterFixtureStarted>45000)return StopAdGuardFixture(false);
        if(!_filterFixtureBuild.IsCompleted)return 0;
        if(_filterFixtureBuild.IsFaulted || _filterFixtureBuild.IsCanceled)return StopAdGuardFixture(false);
        if(_filterFixtureState==0){
            _filterFixtureNative=_filterFixtureBuild.Result;
            if(_filterFixtureNative==0)return StopAdGuardFixture(false);
            _filterFixtureServer=new ContentFilterFixtureServer();
            var host=new Panel {Visible=false,Width=240,Height=160};_area.Controls.Add(host);
            _filterFixtureTab=new Tab(host,_context,_store,()=>false,freshStart:true);
            _filterFixtureTab.BeginVisitFromStart(_filterFixtureServer.Origin+"/probe?off");
            _filterFixtureState=1;return 0;
        }
        var tab=_filterFixtureTab!;var server=_filterFixtureServer!;
        if(tab.Page==0 || Kit.WKPageGetEstimatedProgress(tab.Page)<.995)return 0;
        string title=Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page));
        string stage=_filterFixtureState==1?"off":_filterFixtureState==2?"on":"again";
        if(title!=stage || server.Hits("/ordinary.png?"+stage)<1)return 0;
        int blocked=server.Hits("/scarfari-ad-test.png?"+stage);
        if(_filterFixtureState==1){
            if(blocked<1)return 0;
            tab.SetAdGuard(_filterFixtureNative);_filterFixtureState=2;
            tab.Load(server.Origin+"/probe?on");return 0;
        }
        if(_filterFixtureState==2){
            if(blocked!=0)return StopAdGuardFixture(false);
            tab.SetAdGuard(0);_filterFixtureState=3;
            tab.Load(server.Origin+"/probe?again");return 0;
        }
        return blocked>0?StopAdGuardFixture(true):0;
    }
    private int StopAdGuardFixture(bool success)
    {
        _filterFixtureTab?.Dispose();_filterFixtureTab=null;
        _filterFixtureServer?.Dispose();_filterFixtureServer=null;
        Kit.Release(_filterFixtureNative);_filterFixtureNative=0;
        if(success)_filterFixturePassed=true;
        return success?1:-1;
    }
}