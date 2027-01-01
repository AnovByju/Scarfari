using System.Diagnostics;
using System.Text.Json;

internal sealed record BrowserProfile(string Id,string Name,int Symbol,int Color,bool Archived=false);

internal static class ScarfariProfiles
{
    internal static readonly string[] Symbols=["\uE77B","\uE821","\uE821","\uE90F","\uE8A5","\uE774"];
    internal static readonly string[] SymbolLabels=["Person","School","Work","Tools","Reading","Web"];
    internal static readonly string[] ColorLabels=["Sky","Blue","Purple","Coral","Green","Graphite"];
    internal static readonly Color[] Colors=[Color.FromArgb(156,196,209),Color.FromArgb(45,135,252),
        Color.FromArgb(164,110,235),Color.FromArgb(230,117,110),Color.FromArgb(88,177,132),Color.FromArgb(123,129,144)];
    internal static readonly BrowserProfile Personal=new("","Personal",0,0);
    internal static BrowserProfile Current {get;private set;}=Personal;
    internal static event Action? IdentityChanged;
    internal static bool IsCustom=>Current.Id.Length!=0;
    private static string? _fixtureBase;
    internal static string BaseFolder=>_fixtureBase??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetEnvironmentVariable("SCARFARI_ISOLATED_PREVIEW")=="1"?"Scarfari Preview":"Scarfari");
    internal static void BeginAutomatedFixture(string report)
    {
        if(!Program.IsAutomatedFixture)throw new InvalidOperationException("Fixture storage is restricted to automated tests.");
        string parent=Path.GetDirectoryName(Path.GetFullPath(report))??throw new IOException("Missing fixture directory.");
        string folder=Path.Combine(parent,"Scarfari Fixture Profile");
        if(Directory.Exists(folder)||File.Exists(folder))throw new IOException("Fixture profile must be fresh.");
        Directory.CreateDirectory(folder);
        if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)throw new IOException("Fixture profile redirected.");
        _fixtureBase=folder;
    }
    internal static string DataFolder=>ProfileFolder(Current.Id);
    private static string Registry=>Path.Combine(BaseFolder,"browser-profiles.json");
    private static string Root=>Path.Combine(BaseFolder,"Browser Profiles");

    private static bool ValidId(string id)=>Guid.TryParseExact(id,"N",out _) && id==id.ToLowerInvariant();
    private static string ProfileFolder(string id)=>id.Length==0?BaseFolder:
        ValidId(id)?Path.Combine(Root,id):throw new ArgumentException("Invalid profile.");
    private static DirectoryInfo SafeDirectory(string path)
    {
        var dir=Directory.CreateDirectory(path);
        if(dir.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException("Scarfari profile storage cannot be redirected.");
        return dir;
    }
    private static void RejectLink(string path)
    {
        if(File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Scarfari profile storage cannot be redirected.");
    }
    private static FileStream OpenExclusive(string path)
    {
        RejectLink(path);
        return new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    }
    private static BrowserProfile[] Read()
    {
        RejectLink(Registry);
        if(!File.Exists(Registry))return [];
        if(new FileInfo(Registry).Length>128_000)throw new IOException("The Scarfari profiles list is too large.");
        return (JsonSerializer.Deserialize<BrowserProfile[]>(File.ReadAllText(Registry))??[])
            .Where(p=>p is not null && ValidId(p.Id) && CleanName(p.Name)==p.Name &&
                p.Symbol>=0 && p.Symbol<Symbols.Length && p.Color>=0 && p.Color<Colors.Length)
            .DistinctBy(p=>p.Id,StringComparer.Ordinal).Take(32).ToArray();
    }
    internal static IReadOnlyList<BrowserProfile> List()=>[Personal,..Read().Where(p=>!p.Archived)];
    internal static string? CleanName(string? input)
    {
        string name=input?.Trim()??"";
        return name.Length is >0 and <=32 && !name.Any(c=>char.IsControl(c) ||
            char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format)?name:null;
    }
    private static void Update(Func<List<BrowserProfile>,bool> edit)
    {
        SafeDirectory(BaseFolder);
        using var guard=OpenExclusive(Path.Combine(BaseFolder,"profiles.lock"));
        var list=Read().ToList();
        if(!edit(list))return;
        string pending=Registry+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var stream=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                JsonSerializer.Serialize(stream,list,new JsonSerializerOptions{WriteIndented=true});
            File.Move(pending,Registry,true);
        } finally {
            if(File.Exists(pending))File.Delete(pending);
        }
    }
    internal static BrowserProfile Save(string? editId,string name,int symbol,int color)
    {
        if(CleanName(name) is not {} clean || symbol<0 || symbol>=Symbols.Length || color<0 || color>=Colors.Length)
            throw new InvalidOperationException("Enter a valid profile name.");
        BrowserProfile result=new(editId??Guid.NewGuid().ToString("N"),clean,symbol,color);
        Update(list=>{
            if(clean.Equals(Personal.Name,StringComparison.OrdinalIgnoreCase) ||
               list.Any(p=>p.Id!=editId && !p.Archived && p.Name.Equals(clean,StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("A profile already uses this name.");
            if(editId is null){
                if(list.Count>=32)throw new InvalidOperationException("This build supports up to 32 saved profiles.");
                list.Add(result);
            }else{
                int at=list.FindIndex(p=>p.Id==editId && !p.Archived);
                if(at<0)throw new InvalidOperationException("That profile is no longer available.");
                list[at]=result;
            }
            return true;
        });
        if(result.Id==Current.Id){Current=result;IdentityChanged?.Invoke();}
        return result;
    }
    internal static void Archive(string id)
    {
        if(!ValidId(id) || Current.Id==id)throw new InvalidOperationException("Close all windows for this profile first.");
        SafeDirectory(BaseFolder);SafeDirectory(Root);SafeDirectory(ProfileFolder(id));
        using var lease=OpenExclusive(Path.Combine(ProfileFolder(id),"app.lock"));
        Update(list=>{
            int at=list.FindIndex(p=>p.Id==id && !p.Archived);
            if(at<0)throw new InvalidOperationException("That profile is no longer available.");
            list[at]=list[at] with {Archived=true};return true;
        });
    }
    internal static IDisposable? Enter(string[] args)
    {
        if(args.FirstOrDefault()!="--profile")return null;
        if(args.Length!=2 || !ValidId(args[1]))throw new InvalidOperationException("Unknown Scarfari profile.");
        SafeDirectory(BaseFolder);SafeDirectory(Root);SafeDirectory(ProfileFolder(args[1]));
        var lease=OpenExclusive(Path.Combine(ProfileFolder(args[1]),"app.lock"));
        try{
            using var registryLease=OpenExclusive(Path.Combine(BaseFolder,"profiles.lock"));
            Current=Read().FirstOrDefault(p=>p.Id==args[1] && !p.Archived)
                ??throw new InvalidOperationException("The Scarfari profile was not found.");
            return lease;
        }catch{lease.Dispose();throw;}
    }
    private static bool Busy(string path)
    {
        if(!File.Exists(path))return false;
        try{using var lease=OpenExclusive(path);return false;}
        catch(IOException){return true;}
    }
    internal static string? Launch(BrowserProfile profile)
    {
        if(profile.Id==Current.Id){ScarfariWindows.Active?.NewWindow();return null;}
        if(profile.Id.Length>0 && !List().Any(p=>p.Id==profile.Id))
            return "That profile is no longer available.";
        string folder=ProfileFolder(profile.Id);
        if(Busy(Path.Combine(folder,"app.lock")) || Busy(Path.Combine(folder,"WebKit Site Profile","owner.lock")))
            return "That profile is already open. Switch to its window from the taskbar.";
        string exe=Environment.ProcessPath??throw new InvalidOperationException("The Scarfari launcher was not found.");
        var start=new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=AppContext.BaseDirectory};
        foreach(string key in start.Environment.Keys.Where(k=>k.StartsWith("SCARFARI_QA_",StringComparison.OrdinalIgnoreCase) ||
            k.StartsWith("SCARFARI_TEST_",StringComparison.OrdinalIgnoreCase)).ToArray())start.Environment.Remove(key);
        if(profile.Id.Length>0){start.ArgumentList.Add("--profile");start.ArgumentList.Add(profile.Id);}
        using var process=Process.Start(start);
        return process is null?"Scarfari couldn't open the profile window.":null;
    }
    private static bool CheckPaths()
    {
        const string sample="0123456789abcdef0123456789abcdef";
        return ProfileFolder("")==BaseFolder && ProfileFolder(sample)==Path.Combine(BaseFolder,"Browser Profiles",sample) &&
            !ValidId("../x") && !ValidId(sample.ToUpperInvariant()) && CleanName(" Work ")=="Work" &&
            CleanName("A\r\nB")==null && CleanName("abc\u202Edef")==null;
    }

    internal static bool Check()
    {
        if(!CheckPaths())return false;
        if(Environment.GetCommandLineArgs().Skip(1).FirstOrDefault()!="--settings-check")return true;
        string basePath=Path.Combine(Path.GetTempPath(),"Scarfari Profile Model Fixture",Guid.NewGuid().ToString("N"));
        var former=Current;
        var formerFixtureBase=_fixtureBase;
        try{
            _fixtureBase=basePath;Current=Personal;
            var personal=new BrowserPreferences{SearchEngine="Google"};personal.Save();
            var work=Save(null,"Work",2,1);
            var school=Save(null,"School",1,2);
            if(List().Count!=3)return false;
            nint workStore=0,schoolStore=0;
            PreviewSiteSession? workOwner=null,schoolOwner=null;
            try{
                using(Enter(["--profile",work.Id])){
                    new BrowserPreferences{SearchEngine="DuckDuckGo"}.Save();
                    if(BrowserPreferences.Load().SearchEngine!="DuckDuckGo")return false;
                    workStore=PreviewSiteSession.Open(false,false,out workOwner);
                    if(workStore==0 || workOwner is null)return false;
                    var library=new SavedPages(Path.Combine(DataFolder,"saved-pages.json"));
                    library.Bookmarks.Add(("Work only","https://work.example/"));library.Commit();
                }
                Current=Personal;
                using(Enter(["--profile",school.Id])){
                    schoolStore=PreviewSiteSession.Open(false,false,out schoolOwner);
                    if(schoolStore==0 || schoolOwner is null || workStore==schoolStore ||
                        BrowserPreferences.Load().SearchEngine!="Google")return false;
                    if(new SavedPages(Path.Combine(DataFolder,"saved-pages.json")).Bookmarks.Count!=0)return false;
                }
            } finally {schoolOwner?.Dispose();workOwner?.Dispose();}
            Current=Personal;
            if(BrowserPreferences.Load().SearchEngine!="Google")return false;
            Archive(work.Id);
            return List().Count==2 && File.Exists(Path.Combine(ProfileFolder(work.Id),"preferences.json")) &&
                File.Exists(Path.Combine(ProfileFolder(work.Id),"saved-pages.json")) && NetworkProfileStorage.FixtureHasStore(Path.Combine(ProfileFolder(work.Id),"WebKit Site Profile"));
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException){
            return false;
        } finally {Current=former;_fixtureBase=formerFixtureBase;}
    }
}

internal sealed partial class Browser
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return:System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool DestroyIcon(nint handle);

    private Icon? _profileIcon;

    private void AddProfileWindowIdentity()
    {
        if(!ScarfariProfiles.IsCustom)return;
        void Update(){
            var p=ScarfariProfiles.Current;
            Text="Scarfari - "+p.Name;
            using var bitmap=new Bitmap(32,32);
            using(var g=Graphics.FromImage(bitmap)){
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using var shade=new SolidBrush(ScarfariProfiles.Colors[p.Color]);
                g.FillEllipse(shade,1,1,30,30);
                using var glyph=new Font("Segoe MDL2 Assets",14);
                TextRenderer.DrawText(g,ScarfariProfiles.Symbols[p.Symbol],glyph,new Rectangle(1,1,30,30),
                    Color.FromArgb(26,28,31),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            }
            nint native=bitmap.GetHicon();
            try{
                using var borrowed=Icon.FromHandle(native);
                var replacement=(Icon)borrowed.Clone();
                var old=_profileIcon;_profileIcon=replacement;Icon=replacement;old?.Dispose();
            }finally{if(native!=0)DestroyIcon(native);}
        }
        ScarfariProfiles.IdentityChanged+=Update;
        Disposed+=(_,_)=>{ScarfariProfiles.IdentityChanged-=Update;_profileIcon?.Dispose();_profileIcon=null;};
        Update();
    }

    private string? OpenBrowserProfile(BrowserProfile profile)
    {
        if(_smoke is not null || _closing || IsDisposed)return "A profile can't be opened in a test window.";
        try { return ScarfariProfiles.Launch(profile); }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidOperationException or
            System.ComponentModel.Win32Exception or JsonException) {return "Scarfari couldn't open that profile window.";}
    }
}