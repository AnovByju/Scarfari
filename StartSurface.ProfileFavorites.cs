using System.Text;

internal sealed partial class StartSurface
{
    private (string Url,string Label,string Mark,string Tone)[] _profileFavoriteItems=[];
    internal IReadOnlyList<(string Url,string Label,string Mark,string Tone)> ProfileFavoriteItems=>_profileFavoriteItems;

    internal bool SetProfileFavoriteTiles((string Url,string Label,string Mark,string Tone)[] items)
    {
        if(_profileFavoriteItems.SequenceEqual(items))return false;
        SuspendLayout();
        try{
            EndFavoriteRename();
            var former=_tiles;
            _tiles=[];
            _profileFavoriteItems=items;
            foreach(var tile in former)tile.Dispose();
            _tiles=items.Select((favorite,index)=>{
                var tile=new HomeButton(this,index,favorite.Label);
                tile.Click+=(_,_)=>{CloseEditor();Open?.Invoke(favorite.Url);};
                tile.Enter+=(_,_)=>{
                    if(Control.MouseButtons!=MouseButtons.None)return;
                    if(tile.Top<0)ScrollBy(tile.Top-Px(6));
                    else if(tile.Bottom>Height-Px(55))ScrollBy(tile.Bottom-Height+Px(55));
                };
                WireFavoriteTile(tile,favorite.Url);
                Controls.Add(tile);
                return (Button)tile;
            }).ToArray();
            if(_options is not null)_options.ResetPopupScene();
            _recentRevision++;
            if(_options is {Visible:true})_options.BringToFront();
        }finally{ResumeLayout(true);}
        Invalidate(true);
        return true;
    }
}

internal sealed partial class Browser
{
    private SavedPages? _profileFavoritesLibrary;
    private void WireProfileFavorites()
    {
        if(_smoke is not null)return;
        var library=SavedPages.Shared.Value;
        _profileFavoritesLibrary=library;
        library.Changed+=ApplyProfileFavoriteSource;
        Disposed+=(_,_)=>library.Changed-=ApplyProfileFavoriteSource;
    }

    internal static (string Url,string Label,string Mark,string Tone)[] MapProfileFavorites(
        bool useBookmarks,bool privateTab,IEnumerable<(string Title,string Url)> bookmarks)
    {
        if(!useBookmarks || privateTab)return StartPage.Favorites;
        var items=new List<(string Url,string Label,string Mark,string Tone)>(24);
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var saved in bookmarks){
            if(items.Count>=24)break;
            if(BrowserPreferences.ValidateHomepage(saved.Url) is not {} url || !seen.Add(url))continue;
            string host=new Uri(url).IdnHost;
            string label=new string((saved.Title??"").Where(c=>!char.IsControl(c) &&
                char.GetUnicodeCategory(c)!=System.Globalization.UnicodeCategory.Format).Take(85).ToArray()).Trim();
            if(label.Length==0)label=host;
            string mark=Rune.TryGetRuneAt(label,0,out var first)?Rune.ToUpperInvariant(first).ToString():"?";
            items.Add((url,label,mark,"profile-bookmark"));
        }
        return items.ToArray();
    }

    private void ApplyProfileFavoriteSource()
    {
        if(_smoke is not null || _closing || _home.IsDisposed || _profileFavoritesLibrary is not {} library)return;
        bool priv=HasPrivateTab(_active);
        _home.AllowEditFavorites=!priv;
        if(!priv && !_preferences.ProfileBookmarksAsFavorites && _preferences.CustomStartFavorites is {} oldDefaults &&
            StartFavorite.UpgradeLegacyDefaults(oldDefaults) is {} upgraded){
            _preferences.CustomStartFavorites=upgraded;
            try{SavePreferences();}
            catch(Exception e) when(e is IOException or UnauthorizedAccessException){_preferences.CustomStartFavorites=oldDefaults;}
        }
        var items=!priv && !_preferences.ProfileBookmarksAsFavorites && _preferences.CustomStartFavorites is {} edited
            ? StartFavorite.Tiles(edited)
            : MapProfileFavorites(_preferences.ProfileBookmarksAsFavorites,priv,library.Bookmarks);
        bool changed=_home.SetProfileFavoriteTiles(items);
        RefreshStartPageSections();
        if(!changed)return;
        _overviewHomePreview?.Dispose();
        _overviewHomePreview=null;
        AssignFavoriteContextMenus();
        _suggestions.Dismiss();
    }

    internal static bool CheckProfileFavorites()
    {
        (string Title,string Url)[] local=[("Work Docs","https://work.example/"),("Duplicate","https://work.example"),
            ("Do not use","file:///C:/test"),("","https://other.example/")];
        var result=MapProfileFavorites(true,false,local);
        return result.Length==2 && result[0].Mark=="W" && result[1].Label=="other.example" &&
            ReferenceEquals(MapProfileFavorites(true,true,local),StartPage.Favorites) &&
            ReferenceEquals(MapProfileFavorites(false,false,local),StartPage.Favorites);
    }
}