using System.Collections.Concurrent;
using System.Runtime.InteropServices;

internal static class AdGuardBundle
{
    private const string Dll="WebKit2.dll";
    private const string Name="ScarfariAdGuardBundle.dll";
    private static readonly string PathToBundle=Path.Combine(AppContext.BaseDirectory,Name);
    private static readonly Lazy<string[]> Hosts=new(ReadHosts);
    private sealed class ContextState {
        internal volatile bool Ready;
        internal readonly Action? Changed;
        internal ContextState(Action? changed)=>Changed=changed;
    }
    private static readonly ConcurrentDictionary<nint,ContextState> Contexts=new();
    private static readonly MessageCallback Callback=Received;
    internal static int RuleCount=>Hosts.Value.Length;
    internal static bool Available=>RuntimeInformation.ProcessArchitecture==Architecture.X64 &&
        File.Exists(PathToBundle) && Hosts.Value.Length>=200;
    internal static bool IsReady(nint context)=>Contexts.TryGetValue(context,out var state) && state.Ready;

    private static string[] ReadHosts()
    {
        try{
            var path=Path.Combine(AppContext.BaseDirectory,"Filters","AdGuard-Base-AdServers.txt");
            if(new FileInfo(path).Length>2_000_000)return [];
            return AdGuardFilter.Hosts(File.ReadAllText(path));
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException){return [];}
    }

    internal static bool Configure(nint configuration,bool fixture=false)
    {
        if(configuration==0 || !File.Exists(PathToBundle) || (!fixture && !Available))return false;
        nint path=Kit.WKStringCreateWithUTF8CString(PathToBundle);
        if(path==0)return false;
        try{
            WKContextConfigurationSetInjectedBundlePath(configuration,path);
            return PathToBundle.Equals(Kit.ConsumeString(WKContextConfigurationCopyInjectedBundlePath(configuration)),StringComparison.OrdinalIgnoreCase);
        }catch(Exception e)when(e is EntryPointNotFoundException or DllNotFoundException){return false;}
        finally{Kit.Release(path);}
    }

    internal static bool Attach(nint context,bool fixture=false,Action? changed=null)
    {
        if(context==0 || (!fixture && !Available))return false;
        string value=fixture?"SCARFARI_ADGUARD_TEST_V1\nlocalhost":
            "SCARFARI_ADGUARD_V1\n"+string.Join('\n',Hosts.Value);
        nint data=Kit.WKStringCreateWithUTF8CString(value);
        if(data==0)return false;
        try{
            Contexts[context]=new(changed);
            var client=new ContextClient {Message=Marshal.GetFunctionPointerForDelegate(Callback)};
            WKContextSetInjectedBundleClient(context,ref client);
            WKContextSetInitializationUserDataForInjectedBundle(context,data);
            return true;
        }catch(Exception e)when(e is EntryPointNotFoundException or DllNotFoundException){
            Contexts.TryRemove(context,out _);return false;
        }finally{Kit.Release(data);}
    }

    internal static void Detach(nint context)
    {
        Contexts.TryRemove(context,out _);
    }

    private static void Received(nint context,nint name,nint body,nint info)
    {
        if(name==0 || !Contexts.TryGetValue(context,out var state)||state.Ready)return;
        try{
            if(!WKStringIsEqualToUTF8CString(name,"Scarfari.AdGuard.ready.v1"))return;
            state.Ready=true;
            state.Changed?.Invoke();
        }catch(Exception){}
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ContextClient {internal int Version;internal nint Info,Message,Synchronous;}
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void MessageCallback(nint context,nint name,nint body,nint info);
    [DllImport(Dll)] private static extern void WKContextSetInjectedBundleClient(nint context,ref ContextClient client);
    [DllImport(Dll)] private static extern void WKContextSetInitializationUserDataForInjectedBundle(nint context,nint userData);
    [DllImport(Dll)] private static extern void WKContextConfigurationSetInjectedBundlePath(nint config,nint path);
    [DllImport(Dll)] private static extern nint WKContextConfigurationCopyInjectedBundlePath(nint config);
    [DllImport(Dll)] [return:MarshalAs(UnmanagedType.I1)]
    private static extern bool WKStringIsEqualToUTF8CString(nint str,[MarshalAs(UnmanagedType.LPUTF8Str)] string name);
}