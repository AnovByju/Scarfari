using System.Text;

internal sealed record StartFavorite(string Title,string Url)
{
    internal static StartFavorite? Create(string title,string address)
    {
        address=address.Trim();
        if(address.Length>0 && !address.Contains("://",StringComparison.Ordinal) && !address.Contains(':'))
            address="https://"+address;
        if(address.Length>2048 || BrowserPreferences.ValidateHomepage(address) is not {} url ||
            !Uri.TryCreate(url,UriKind.Absolute,out var uri) || uri.UserInfo.Length!=0)return null;
        title=new string(title.Where(c=>!char.IsControl(c) &&
            char.GetUnicodeCategory(c)!=System.Globalization.UnicodeCategory.Format).Take(85).ToArray()).Trim();
        return new(title.Length==0?uri.IdnHost:title,url);
    }

    internal static StartFavorite[] Clean(IEnumerable<StartFavorite> source) => source
        .Where(x=>x is not null).Take(100)
        .Select(x=>Create(x.Title??"",x.Url??"")).OfType<StartFavorite>()
        .DistinctBy(x=>x.Url,StringComparer.Ordinal).Take(24).ToArray();

    internal static (string Url,string Label,string Mark,string Tone)[] Tiles(IEnumerable<StartFavorite> source) =>
        Clean(source).Select(item=>{
            foreach(var original in StartPage.Favorites)
                if(BrowserPreferences.ValidateHomepage(original.Url)==item.Url)
                    return (item.Url,item.Title,original.Mark,original.Tone);
            string mark=Rune.TryGetRuneAt(item.Title,0,out var first)?Rune.ToUpperInvariant(first).ToString():"?";
            return (item.Url,item.Title,mark,"profile-bookmark");
        }).ToArray();

    // The old defaults were materialized when a user edited one of the starter
    // tiles. Upgrade only a recognizably default-derived list; never replace
    // an independently curated favorites list or a renamed/custom web link.
    private static readonly (string Title,string Url)[] LegacyDefaults=[
        ("Apple","https://www.apple.com/"),("iCloud","https://www.icloud.com/"),
        ("Yahoo","https://www.yahoo.com/"),("Bing","https://www.bing.com/"),
        ("Google","https://www.google.com/"),("Wikipedia","https://www.wikipedia.org/"),
        ("Facebook","https://www.facebook.com/"),("Twitter","https://x.com/"),
        ("LinkedIn","https://www.linkedin.com/"),("The Weather Channel","https://weather.com/"),
        ("Yelp","https://www.yelp.com/"),("TripAdvisor","https://www.tripadvisor.com/")];
    internal static StartFavorite[]? UpgradeLegacyDefaults(IEnumerable<StartFavorite> source)
    {
        var current=Clean(source);
        var known=LegacyDefaults.Select(f=>new StartFavorite(f.Title,f.Url)).ToHashSet();
        var obsolete=known.Where(f=>!StartPage.Favorites.Any(n=>n.Url==f.Url)).ToHashSet();
        if(current.Count(known.Contains)<8 || !current.Any(obsolete.Contains))return null;
        var custom=current.Where(f=>!known.Contains(f)).ToArray();
        var defaults=StartPage.Favorites.Select(n=>custom.FirstOrDefault(c=>c.Url==n.Url)??new StartFavorite(n.Label,n.Url));
        return Clean(defaults.Concat(custom));
    }

    internal static bool Check()
    {
        var add=Create("  My site  ","example.org");
        var defaults=StartPage.Favorites.Select(x=>new StartFavorite(x.Label,x.Url));
        var actual=Tiles(defaults);
        var upgraded=UpgradeLegacyDefaults(LegacyDefaults.Select(x=>new StartFavorite(x.Title,x.Url)).Append(new StartFavorite("Custom","https://example.test/")));
        return upgraded is not null && upgraded.Take(StartPage.Favorites.Length).Select(x=>x.Title).SequenceEqual(StartPage.Favorites.Select(x=>x.Label)) && upgraded[^1].Title=="Custom" && UpgradeLegacyDefaults([new StartFavorite("Only me","https://example.test/")])==null &&
            add is {Title:"My site",Url:"https://example.org/"} &&
            Create("Invalid","file:///C:/test")==null && Create("Invalid","https://user:pass@example.org")==null &&
            add is not null && Clean([add,add]).Length==1 && Tiles([]).Length==0 &&
            actual.Length==StartPage.Favorites.Length &&
            actual.Zip(StartPage.Favorites).All(pair=>pair.First.Mark==pair.Second.Mark && pair.First.Tone==pair.Second.Tone);
    }
}

internal sealed partial class Browser
{
    private bool SaveStartFavorites(IEnumerable<StartFavorite> items)
    {
        if(_active is null || HasPrivateTab(_active))return false;
        var original=_preferences.CustomStartFavorites;
        var linked=_preferences.ProfileBookmarksAsFavorites;
        _preferences.CustomStartFavorites=StartFavorite.Clean(items);
        _preferences.ProfileBookmarksAsFavorites=false;
        try{SavePreferences();}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){
            _preferences.CustomStartFavorites=original;
            _preferences.ProfileBookmarksAsFavorites=linked;
            ScarfariDialog.Notice(this,"Scarfari couldn't save that change. Your Favorites are unchanged.","Favorites not saved");
            return false;
        }
        ApplyProfileFavoriteSource();
        return true;
    }
    private List<StartFavorite> CurrentStartFavorites()=>_home.ProfileFavoriteItems
        .Select(x=>new StartFavorite(x.Label,x.Url)).ToList();

    private void RenameStartFavorite(string url,string title)
    {
        var items=CurrentStartFavorites();
        int i=items.FindIndex(x=>x.Url==url);
        if(i>=0 && !string.IsNullOrWhiteSpace(title) && StartFavorite.Create(title,url) is {} renamed &&
            items[i]!=renamed){items[i]=renamed;SaveStartFavorites(items);}
    }
    private void DeleteStartFavorite(string url)
    {
        var items=CurrentStartFavorites();
        if(items.RemoveAll(x=>x.Url==url)!=0)SaveStartFavorites(items);
    }
    private void ReorderStartFavorite(string source,string target)
    {
        var items=CurrentStartFavorites();
        if(MoveStartFavorite(items,source,target))SaveStartFavorites(items);
    }
    internal static bool MoveStartFavorite(List<StartFavorite> items,string source,string target)
    {
        int from=items.FindIndex(x=>x.Url==source), to=items.FindIndex(x=>x.Url==target);
        if(from<0 || to<0 || from==to)return false;
        var favorite=items[from];items.RemoveAt(from);items.Insert(to,favorite);
        return true;
    }
    private void AddPageToStartFavorites(Tab tab)
    {
        if(tab!=_active || HasPrivateTab(tab) ||
            SessionAddress(DisplayedAddress(tab)) is not {} url ||
            StartFavorite.Create(tab.Label.Text,url) is not {} item)return;
        var items=CurrentStartFavorites();
        if(items.Any(x=>x.Url==item.Url)){ScarfariDialog.Notice(this,"This page is already in Favorites.","Favorites");return;}
        if(items.Count>=24){ScarfariDialog.Notice(this,"Remove a tile from the Start Page before adding another. Favorites can hold up to 24 sites.","Favorites");return;}
        items.Add(item);
        if(SaveStartFavorites(items))
            ScarfariDialog.Notice(this,"This page is now in Favorites on your Start Page.","Added to Favorites");
    }
}
