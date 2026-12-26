using System.Text.Json;

internal sealed class BrowserPreferences
{
    internal static readonly string[] Engines = ["Google","Bing","DuckDuckGo","Yahoo"];
    public string Homepage { get; set; } = "";
    public bool HomepageOnLaunch { get; set; }
    public bool HomepageInTabs { get; set; }
    public bool SidebarOnLaunch { get; set; }
    public bool AlwaysShowTabs { get; set; }
    public string WindowAppearance { get; set; } = "Automatic";
    public int GlassTint { get; set; } = AppearanceLook.DefaultTint;
    public int GlassRefraction { get; set; } = 50;
    public int GlassOutline { get; set; } = 50;
    // Increment this when an appearance release adds a look worth previewing.
    internal const string AppearanceRevision="appearance-chooser-1";
    public string SeenAppearanceRevision {get;set;}="";
    internal bool OfferAppearanceReview => SeenAppearanceRevision!=AppearanceRevision;
    public string StartPageChrome {get;set;}="Safari";
    public int GlassChromatic { get; set; } = AppearanceLook.DefaultChromatic;
    internal AppearanceLook Look => new(WindowAppearance,Math.Clamp(GlassTint,0,100),
        Math.Clamp(GlassRefraction,0,100),Math.Clamp(GlassOutline,0,100),Math.Clamp(GlassChromatic,0,100),StartPageChrome);
    internal void StoreLook(AppearanceLook look)
    {
        WindowAppearance=look.Theme;GlassTint=look.Tint;
        GlassRefraction=look.Refraction;GlassOutline=look.Outline;GlassChromatic=look.Chromatic;StartPageChrome=look.StartChrome;
    }
    public bool RoundedCorners { get; set; } = true;
    internal static readonly string[] WindowControlChoices = ["macOS (left)", "Windows (right)", "macOS (right)"];
    public string WindowControls { get; set; } = "macOS (left)";
    internal int WindowControlIndex => Math.Max(0, Array.IndexOf(WindowControlChoices, WindowControls));
    internal bool SettingsLight => ThemeCrossfade.SettingsLight(WindowAppearance);
    public bool TintChrome { get; set; } = true;
    public bool NumberShortcuts { get; set; } = true;
    public bool LocalCrashReports { get; set; } = true;
    public bool PrecisionPinchOverview { get; set; } = true;
    public bool PrecisionHistorySwipe { get; set; } = true;
    public bool AlwaysShowDownloads { get; set; } = true;
    public bool ShowToolbarShare { get; set; }
    public bool ShowToolbarNewTab { get; set; } = true;
    public bool ShowToolbarAllTabs { get; set; } = true;
    internal ToolbarChoices ToolbarChoices => new(AlwaysShowDownloads,ShowToolbarShare,ShowToolbarNewTab,ShowToolbarAllTabs);
    internal void StoreToolbarChoices(ToolbarChoices choices)
    {
        AlwaysShowDownloads=choices.AlwaysShowDownloads;
        ShowToolbarShare=choices.Share;
        ShowToolbarNewTab=choices.NewTab;
        ShowToolbarAllTabs=choices.AllTabs;
    }
    public bool FullAddress { get; set; }
    public bool AnimateSidebar { get; set; } = true;
    public WebsiteSettings WebsiteRules { get; set; } = new();
    public bool AdGuardEnabled { get; set; } = true;
    public bool PreventCrossSiteTracking { get; set; } = true;
    public bool ProfileBookmarksAsFavorites { get; set; }
    public StartFavorite[]? CustomStartFavorites { get; set; }
    public bool JavaScriptEnabled { get; set; } = true;
    public bool WarnOnHttp { get; set; }
    public string SearchEngine { get; set; } = "Google";
    public bool UseRegularSearchInPrivate { get; set; } = true;
    public string PrivateSearchEngine { get; set; } = "Google";
    public bool ShowSearchQuickAccess { get; set; } = true;
    public bool ProviderSearchSuggestions { get; set; }
    public bool IncludeLocalWebsiteSuggestions { get; set; } = true;
    public bool QuickWebsiteSearch { get; set; } = true;
    public int SearchWebsiteMask { get; set; } = 7;
    public bool PreloadSearchTopHit { get; set; }
    internal string SearchEngineFor(bool privateBrowsing) =>
        privateBrowsing && !UseRegularSearchInPrivate && Engines.Contains(PrivateSearchEngine)
            ? PrivateSearchEngine : Engines.Contains(SearchEngine) ? SearchEngine : "Google";
    internal string? LaunchAddress => HomepageOnLaunch ? ValidateHomepage(Homepage) : null;
    internal string? TabAddress => HomepageInTabs ? ValidateHomepage(Homepage) : null;
    internal static string DataFolder => ScarfariProfiles.DataFolder;
    internal static string DefaultPath => Path.Combine(DataFolder,"preferences.json");
    internal static BrowserPreferences Load(string? path=null)
    {
        try { return JsonSerializer.Deserialize<BrowserPreferences>(File.ReadAllText(path ?? DefaultPath)) ?? new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }
    internal void Save(string? path=null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        File.WriteAllText(temp,JsonSerializer.Serialize(this,new JsonSerializerOptions { WriteIndented=true }));
        File.Move(temp,path,true);
    }
    internal static string? ValidateHomepage(string? input)
    {
        if (!Uri.TryCreate(input?.Trim(),UriKind.Absolute,out var uri) ||
            uri.Scheme is not ("http" or "https") || uri.Host.Length==0 || uri.UserInfo.Length!=0) return null;
        return uri.AbsoluteUri;
    }
    internal static string Query(string engine,string input) => (engine switch {
        "Bing" => "https://www.bing.com/search?q=",
        "DuckDuckGo" => "https://duckduckgo.com/?q=",
        "Yahoo" => "https://search.yahoo.com/search?p=",
        _ => "https://www.google.com/search?q="
    }) + Uri.EscapeDataString(input);
}
