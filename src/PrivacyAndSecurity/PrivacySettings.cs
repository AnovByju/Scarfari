using System.Collections.Concurrent;
using System.Runtime.InteropServices;

[Flags]
internal enum PrivacyDataKinds { None=0,Cookies=1,SiteStorage=2,Cache=4 }

internal static class PrivacySettings
{
    private const string Dll="WebKit2.dll";
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Completion(nint context);
    private delegate void RemoveData(nint store,nint context,Completion completed);
    private static readonly Completion Callback=Complete;
    private static readonly ConcurrentDictionary<nint,TaskCompletionSource> Pending=new();
    private static long _number;

    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]
    private static extern void WKWebsiteDataStoreSetResourceLoadStatisticsEnabled(nint store,[MarshalAs(UnmanagedType.I1)]bool enabled);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]
    [return:MarshalAs(UnmanagedType.I1)]
    private static extern bool WKWebsiteDataStoreGetResourceLoadStatisticsEnabled(nint store);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] private static extern nint WKWebsiteDataStoreGetHTTPCookieStore(nint store);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] private static extern void WKHTTPCookieStoreDeleteAllCookies(nint cookieStore,nint context,Completion callback);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] private static extern void WKWebsiteDataStoreClearStorage(nint store,nint context,Completion callback);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] private static extern void WKWebsiteDataStoreRemoveNetworkCache(nint store,nint context,Completion callback);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)] private static extern void WKWebsiteDataStoreRemoveMemoryCaches(nint store,nint context,Completion callback);

    internal static bool SetTracking(nint store,bool enabled)
    {
        if(store==0)return false;
        try{
            if(WKWebsiteDataStoreGetResourceLoadStatisticsEnabled(store)!=enabled)
                WKWebsiteDataStoreSetResourceLoadStatisticsEnabled(store,enabled);
            return WKWebsiteDataStoreGetResourceLoadStatisticsEnabled(store)==enabled;
        }catch(EntryPointNotFoundException){return false;}
    }

    private static void Complete(nint context)
    {
        if(Pending.TryRemove(context,out var work))work.TrySetResult();
    }

    private static async Task RunAsync(nint store,RemoveData remove)
    {
        var id=(nint)Interlocked.Increment(ref _number);
        var work=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if(!Pending.TryAdd(id,work))throw new InvalidOperationException("Website data operation is already registered.");
        try{
            remove(store,id,Callback);
            await work.Task.WaitAsync(TimeSpan.FromSeconds(15));
        }finally{Pending.TryRemove(id,out _);}
    }

    internal static async Task ClearAsync(nint store,PrivacyDataKinds selected)
    {
        if(store==0)throw new InvalidOperationException("No website data store is available.");
        if(selected.HasFlag(PrivacyDataKinds.Cookies)){
            var cookies=WKWebsiteDataStoreGetHTTPCookieStore(store);
            if(cookies==0)throw new InvalidOperationException("No WebKit cookie store is available.");
            await RunAsync(cookies,WKHTTPCookieStoreDeleteAllCookies);
        }
        if(selected.HasFlag(PrivacyDataKinds.SiteStorage))
            await RunAsync(store,WKWebsiteDataStoreClearStorage);
        if(selected.HasFlag(PrivacyDataKinds.Cache)){
            await RunAsync(store,WKWebsiteDataStoreRemoveMemoryCaches);
            await RunAsync(store,WKWebsiteDataStoreRemoveNetworkCache);
        }
    }

    // A disposable nonpersistent store: never points at the browser's active profile.
    internal static async Task<bool> CheckDisposableStoreAsync()
    {
        nint store=Kit.WKWebsiteDataStoreCreateNonPersistentDataStore();
        if(store==0)return false;
        try{
            if(!SetTracking(store,true) || !SetTracking(store,false) || !SetTracking(store,true))return false;
            await ClearAsync(store,PrivacyDataKinds.Cookies|PrivacyDataKinds.SiteStorage|PrivacyDataKinds.Cache);
            return true;
        }catch(Exception e) when(e is InvalidOperationException or EntryPointNotFoundException or TimeoutException){return false;}
        finally{Kit.Release(store);}
    }
}