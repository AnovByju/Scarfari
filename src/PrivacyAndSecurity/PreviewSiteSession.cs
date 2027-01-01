using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

internal sealed class PreviewSiteSession : IDisposable
{
    private static readonly Dictionary<string, Shared> Sessions=new(StringComparer.OrdinalIgnoreCase);
    private sealed class Shared(FileStream guard,nint store)
    {
        internal FileStream Guard=guard;
        internal nint Store=store;
        internal int Windows=1;
    }
    private readonly string _root;
    private readonly Shared _shared;
    private bool _closed;
    private const string Dll="WebKit2.dll";
    private PreviewSiteSession(string root,Shared shared){_root=root;_shared=shared;}
    [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)]
    private static extern nint WKWinScarfariProfileConfigurationCreate(nint dataDirectory,nint cacheDirectory);
    [DllImport(Dll)]
    private static extern nint WKWebsiteDataStoreCreateWithConfiguration(nint configuration);

    internal static nint Open(bool automated, bool fixture, out PreviewSiteSession? owner)
    {
        owner=null;
        string? root=null;
        if (fixture && Guid.TryParseExact(Environment.GetEnvironmentVariable("SCARFARI_QA_SESSION_ID"),"N",out var id))
            root=Path.Combine(Path.GetTempPath(),"Scarfari Profile Fixture",id.ToString("N"));
        else if (!automated && (ScarfariProfiles.IsCustom || Environment.GetEnvironmentVariable("SCARFARI_INSTALLED")=="1"))
            root=Path.Combine(BrowserPreferences.DataFolder,"WebKit Site Profile");
        else if (!automated && Environment.GetEnvironmentVariable("SCARFARI_ISOLATED_PREVIEW")=="1" &&
                 Environment.GetEnvironmentVariable("SCARFARI_PREVIEW_KEEP_SIGNIN")=="1")
            root=Path.Combine(BrowserPreferences.DataFolder,"WebKit Site Profile");
        if(root is null) return Kit.WKWebsiteDataStoreCreateNonPersistentDataStore();

        if(Sessions.TryGetValue(root,out var existing)){
            existing.Windows++;
            owner=new PreviewSiteSession(root,existing);
            return existing.Store;
        }
        foreach(var path in new[]{Path.GetDirectoryName(root)!,root}) {
            var item=Directory.CreateDirectory(path);
            if((item.Attributes&FileAttributes.ReparsePoint)!=0) throw new IOException("The Scarfari site profile cannot be redirected.");
        }
        var guard=new FileStream(Path.Combine(root,"owner.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        nint nativeData=0,nativeCache=0,config=0;
        try{
            string storage=NetworkProfileStorage.Open(root,Program.IsAutomatedFixture);
            string data=Path.Combine(storage,"Data"), cache=Path.Combine(storage,"Cache");
            foreach(var path in new[]{data,cache}){
                var item=Directory.CreateDirectory(path);
                if((item.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("The isolated site profile cannot be redirected.");
            }
            nativeData=Kit.WKStringCreateWithUTF8CString(data);
            nativeCache=Kit.WKStringCreateWithUTF8CString(cache);
            config=WKWinScarfariProfileConfigurationCreate(nativeData,nativeCache);
            if(config==0)throw new InvalidOperationException("WebKit could not configure the preview's website data.");
            var store=WKWebsiteDataStoreCreateWithConfiguration(config);
            if(store==0)throw new InvalidOperationException("WebKit could not open the preview's website data.");
            var shared=new Shared(guard,store);
            Sessions.Add(root,shared);
            owner=new PreviewSiteSession(root,shared);
            return store;
        }catch{
            guard.Dispose();
            throw;
        }finally{
            Kit.Release(config);Kit.Release(nativeData);Kit.Release(nativeCache);
        }
    }

    public void Dispose()
    {
        if(_closed)return;
        _closed=true;
        if(--_shared.Windows!=0)return;
        Sessions.Remove(_root);
        try { Kit.Release(_shared.Store); }
        finally { _shared.Guard.Dispose(); }
    }
}
