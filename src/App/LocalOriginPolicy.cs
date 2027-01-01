using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

// UI process only. Never ask for consent on a background request from web content.
internal static class LocalOriginPolicy
{
    private readonly record struct Origin(uint Host, uint Scheme, uint Port);
    private static readonly object Gate = new();
    private static readonly HashSet<Origin> Grants = [];
    private static readonly Dictionary<Origin, Socket> Fixtures = [];
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint Check(uint host, uint scheme, uint port);
    [DllImport("WebKit2.dll", ExactSpelling=true, CallingConvention=CallingConvention.StdCall)]
    private static extern int ScarfariSetLocalOriginPolicy(Check check);
    private static readonly Check Callback = Allowed;

    internal static void Initialize()
    {
        if (ScarfariSetLocalOriginPolicy(Callback) != 1)
            throw new InvalidOperationException("Local network policy initialization failed.");
    }

    internal static void StartFixture(TcpListener listener, bool includeLocalhost=false)
    {
        if (!Program.IsAutomatedFixture || listener.LocalEndpoint is not IPEndPoint ep ||
            !ep.Address.Equals(IPAddress.Loopback) || ep.Port != 0)
            throw new InvalidOperationException("Expected a new loopback fixture.");
        var socket = listener.Server;
        socket.ExclusiveAddressUse = true;
        listener.Start();
        var origin = new Origin(1,1,(uint)((IPEndPoint)listener.LocalEndpoint).Port);
        lock(Gate) {
            Fixtures[origin] = socket;
            if(includeLocalhost) Fixtures[new Origin(2,1,origin.Port)] = socket;
        }
    }

    internal static uint Allowed(uint host, uint scheme, uint port)
    {
        try {
            var key = new Origin(host,scheme,port);
            lock (Gate) {
                if (Grants.Contains(key)) return 1;
                if (!Program.IsAutomatedFixture || !Fixtures.TryGetValue(key,out var sock)) return 0;
                if (!sock.SafeHandle.IsClosed && sock.LocalEndPoint is IPEndPoint ep &&
                    ep.Address.Equals(IPAddress.Loopback) && ep.Port == port &&
                    (int)sock.GetSocketOption(SocketOptionLevel.Socket,SocketOptionName.AcceptConnection)! != 0) return 2;
                Fixtures.Remove(key);
            }
        } catch { return 0; }
        return 0;
    }

    internal static bool Request(string target, Func<string,bool> ask)
    {
        if (!Uri.TryCreate(target,UriKind.Absolute,out var url) || !url.IsLoopback) return true;
        uint host = url.Host switch { "127.0.0.1"=>1, "localhost"=>2, "[::1]"=>3, _=>0 };
        uint scheme = url.Scheme switch { "http"=>1, "https"=>2, _=>0 };
        if (host==0 || scheme==0 || url.UserInfo.Length!=0 || url.Port is <=0 or >65535 || url.IdnHost.Contains('%')) return false;
        var key = new Origin(host,scheme,(uint)url.Port);
        if (Allowed(host,scheme,key.Port)!=0) return true;
        if (Program.IsAutomatedFixture || !ask(url.GetLeftPart(UriPartial.Authority))) return false;
        lock(Gate) Grants.Add(key);
        return true;
    }
}
