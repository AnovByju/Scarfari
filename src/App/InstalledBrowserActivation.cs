using System.IO.Pipes;
using System.Text;
using System.Security.Principal;
using System.Security.Cryptography;

// Only same-user clients can submit a bounded HTTP(S) URL. Does not accept
// arbitrary command-line arguments, file paths, scripts, or profile names.
internal sealed class InstalledBrowserActivation : IDisposable
{
    private readonly Mutex _gate;
    private readonly bool _owner;
    private readonly string _name;
    private readonly CancellationTokenSource _stop=new();
    internal bool Owner=>_owner;
    internal InstalledBrowserActivation(string? fixture=null)
    {
        using var identity=WindowsIdentity.GetCurrent();
        var suffix=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity.User!.Value)))[..24];
        _name="Scarfari.Activation."+suffix+"."+System.Diagnostics.Process.GetCurrentProcess().SessionId+(fixture is null?"":"."+fixture);
        _gate=new Mutex(true,@"Local\"+_name,out bool created);
        _owner=created;
        if(!created)try{_owner=_gate.WaitOne(0);}catch(AbandonedMutexException){_owner=true;}
    }
    internal static string? Address(string[] args)
    {
        if(args.Length!=1 || args[0].Length>8192)return null;
        return BrowserPreferences.ValidateHomepage(args[0]);
    }
    internal bool Forward(string? address)
    {
        try{
            using var client=new NamedPipeClientStream(".",_name,PipeDirection.Out,PipeOptions.CurrentUserOnly);
            client.Connect(5000);
            byte[] bytes=Encoding.UTF8.GetBytes(address??"");
            if(bytes.Length>32768)return false;
            using var writer=new BinaryWriter(client,Encoding.UTF8,true);
            writer.Write(bytes.Length);writer.Write(bytes);writer.Flush();
            return true;
        }catch(Exception e) when(e is IOException or TimeoutException or UnauthorizedAccessException){return false;}
    }
    internal void Start(Action<string?> open)
    {
        if(!_owner)return;
        var stop=_stop.Token;
        _=Task.Run(async()=>{
            while(!stop.IsCancellationRequested){
                try{
                    using var pipe=new NamedPipeServerStream(_name,PipeDirection.In,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
                    await pipe.WaitForConnectionAsync(stop);
                    using var deadline=CancellationTokenSource.CreateLinkedTokenSource(stop);
                    deadline.CancelAfter(2000);
                    byte[] header=new byte[4];
                    await pipe.ReadExactlyAsync(header,deadline.Token);
                    int count=BitConverter.ToInt32(header);
                    if(count<0||count>32768)continue;
                    var payload=new byte[count];
                    await pipe.ReadExactlyAsync(payload,deadline.Token);
                    if(count==0){open(null);continue;}
                    string value=new UTF8Encoding(false,true).GetString(payload);
                    if(Address([value]) is {} address)open(address);
                }catch(Exception e) when(e is IOException or OperationCanceledException or UnauthorizedAccessException or DecoderFallbackException){}
            }
        });
    }
    internal static bool CheckFixture()
    {
        if(Address(["file:///C:/test"])!=null||Address(["javascript:alert(1)"])!=null||
            Address(["https://user@example.test/"])!=null||Address(["https://example.test/","extra"])!=null)return false;
        using var owner=new InstalledBrowserActivation(Guid.NewGuid().ToString("N"));
        var received=new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        owner.Start(value=>received.TrySetResult(value));
        bool forwarded=Task.Run(()=>owner.Forward("https://example.test/activation")).GetAwaiter().GetResult();
        return forwarded && received.Task.Wait(5000) && received.Task.Result=="https://example.test/activation";
    }
    public void Dispose(){_stop.Cancel();_stop.Dispose();if(_owner)_gate.ReleaseMutex();_gate.Dispose();}
}
