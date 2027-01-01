using System.Net;
using System.Net.Sockets;
using System.Text;

// Disposable localhost-only fixture: confirm real multipart request bytes
// arrive at the network server, not just File metadata in the WebProcess.
internal sealed class NativeDropFixtureServer : IDisposable
{
    private readonly TcpListener _listener=new(IPAddress.Loopback,0);
    private readonly string _html;
    private int _uploads;
    internal NativeDropFixtureServer(string html) {
        _html=html;LocalOriginPolicy.StartFixture(_listener);
        _=Task.Run(Serve);
    }
    internal string Address=>$"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/";
    internal int Uploads=>Volatile.Read(ref _uploads);
    private async Task Serve(){
        try{
            while(true){
                var client=await _listener.AcceptTcpClientAsync();
                _=Handle(client);
            }
        }catch(SocketException){}catch(ObjectDisposedException){}
    }
    private async Task Handle(TcpClient client){
        using(client){
            try{
                using var stream=client.GetStream();
                using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(10));
                byte[] next=new byte[1];var header=new List<byte>(512);
                while(header.Count<16384){
                    if(await stream.ReadAsync(next,cancel.Token)==0)return;
                    header.Add(next[0]);
                    if(header.Count>=4 && header[^4]==13 && header[^3]==10 && header[^2]==13 && header[^1]==10)break;
                }
                string request=Encoding.ASCII.GetString(header.ToArray());
                var lines=request.Split("\r\n");
                bool post=lines[0].StartsWith("POST /upload ",StringComparison.Ordinal);
                int status=200;
                byte[] body;
                string type="text/html; charset=utf-8";
                if(post){
                    var lengthLine=lines.FirstOrDefault(l=>l.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase));
                    if(lengthLine is null || !int.TryParse(lengthLine.Split(':',2)[1].Trim(),out int length) || length<=0 || length>32768) {
                        status=400;body=[];
                    }else {
                        var content=new byte[length];await stream.ReadExactlyAsync(content,cancel.Token);
                        string text=Encoding.UTF8.GetString(content);
                        bool valid=text.Contains("filename=\"Scarfari-drop-fixture.txt\"",StringComparison.Ordinal)
                            && text.Contains("\r\n\r\ncontrolled drop payload\r\n",StringComparison.Ordinal);
                        if(valid){Interlocked.Increment(ref _uploads);body=Encoding.ASCII.GetBytes("ok");}
                        else{status=400;body=[];}
                    }
                    type="text/plain";
                }else if(lines[0].StartsWith("GET / ",StringComparison.Ordinal)){body=Encoding.UTF8.GetBytes(_html);}
                else{status=404;body=[];}
                var response=Encoding.ASCII.GetBytes($"HTTP/1.1 {status} {(status==200?"OK":"Error")}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(response,cancel.Token);
                await stream.WriteAsync(body,cancel.Token);
            }catch(IOException){}catch(OperationCanceledException){}catch(SocketException){}
        }
    }
    public void Dispose()=>_listener.Stop();
}
