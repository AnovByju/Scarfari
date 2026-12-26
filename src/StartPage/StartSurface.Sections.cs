using System.Drawing.Drawing2D;

internal sealed partial class StartSurface
{
    // The legacy layout put Recently Viewed immediately below Favorites,
    // unless Privacy Report was explicitly moved to the top.
    private enum Section { Favorites,Privacy,Viewed,Suggestions,Recent,Reading }
    private static Section[] LegacyOrder(bool privacyFirst)=>privacyFirst
        ? [Section.Privacy,Section.Favorites,Section.Viewed,Section.Suggestions,Section.Recent,Section.Reading]
        : [Section.Favorites,Section.Viewed,Section.Privacy,Section.Suggestions,Section.Recent,Section.Reading];
    private CheckBox SectionToggle(Section section)=>section switch {
        Section.Favorites=>_favorites,Section.Privacy=>_privacy,Section.Viewed=>_showViewed,
        Section.Suggestions=>_showSuggestions,Section.Recent=>_showRecentlyClosed,Section.Reading=>_showReading,
        _=>throw new ArgumentOutOfRangeException(nameof(section))
    };
    private static readonly int DefaultSectionOptions=1|2|16|32|64|256|512;
    private readonly CheckBox _showViewed=new GlassToggle(){Text="Recently Viewed",Checked=true};
    internal sealed record ViewedSite(string Host,string Url,DateTimeOffset? Seen,int Count,SafariTabStrip.TabItem? Icon);
    private ViewedSite[] _viewed=[];
    private ViewedCard[] _viewedCards=[];
    private int _viewedTop;
    internal event Action<string>? OpenViewed;
    private int ViewedExtent=>_showViewed.Checked && _viewed.Length>0?Px(194):0;
    private readonly CheckBox _showSuggestions=new GlassToggle(){Text="Suggestions",Checked=true};
    private readonly CheckBox _showRecentlyClosed=new GlassToggle(){Text="Recently Closed Tabs",Checked=true};
    private readonly CheckBox _showReading=new GlassToggle(){Text="Reading List",Checked=true};
    private (string Title,string Url)[] _suggestedPages=[], _readingPages=[];
    private StartSectionCard[] _suggestedButtons=[],_readingButtons=[];
    private bool _privateHome;
    // In-memory only: bounded copies of icons already obtained for normal tabs.
    private readonly Dictionary<string,Bitmap> _suggestionIcons=new(StringComparer.Ordinal);
    internal bool RememberSuggestionIcon(string origin,Bitmap icon)
    {
        if(IsDisposed || icon.Width>64 || icon.Height>64)return false;
        if(_suggestionIcons.Remove(origin,out var old))old.Dispose();
        _suggestionIcons[origin]=new Bitmap(icon);
        if(_suggestionIcons.Count>24){
            var key=_suggestionIcons.Keys.First();
            _suggestionIcons[key].Dispose();_suggestionIcons.Remove(key);
        }
        bool relevant=false;
        foreach(var button in _suggestedButtons){
            if(TabFavicon.Origin(button.Url)!=origin)continue;
            button.Invalidate();relevant=true;
        }
        return relevant;
    }
    private void ClearSuggestionIcons()
    {
        foreach(var image in _suggestionIcons.Values)image.Dispose();
        _suggestionIcons.Clear();
    }
    private int _suggestionsTop,_readingTop;
    private int SuggestionExtent=>_showSuggestions.Checked?Px(_suggestedPages.Length==0?82:110):0;
    private int RecentExtent=>_showRecentlyClosed.Checked?Px(_recentPages.Length==0?82:92):0;
    private int ReadingExtent=>_showReading.Checked?Px(_readingPages.Length==0?82:110):0;
    private int ExtraExtent=>ViewedExtent+SuggestionExtent+RecentExtent+ReadingExtent;

    private void InitializeExtraSections()
    {
        _suggestedButtons=CreateCards(_suggestedPages,true);
        _readingButtons=CreateCards(_readingPages);
        _viewedCards=Enumerable.Range(0,3).Select(_=>{
            var card=new ViewedCard(this);
            card.Click+=(_,_)=>{if(card.Entry is {} site){CloseEditor();OpenViewed?.Invoke(site.Url);}};
            card.Enter+=(_,_)=>{if(card.Top<0)ScrollBy(card.Top-Px(6));else if(card.Bottom>Height-Px(55))ScrollBy(card.Bottom-Height+Px(55));};
            Controls.Add(card);return card;
        }).ToArray();
        _edit.BringToFront(); // fixed Edit must remain above scrolling cards
        foreach(var toggle in new[]{_showViewed,_showSuggestions,_showRecentlyClosed,_showReading}){
            _options.Controls.Add(toggle);
            toggle.CheckedChanged+=(_,_)=>{Relayout();SaveSectionOptions();};
        }
    }
    private StartSectionCard[] CreateCards((string Title,string Url)[] entries,bool suggestion=false)
    {
        return Enumerable.Range(0,3).Select(index=>{
            var card=new StartSectionCard(this,suggestion);
            card.Click+=(_,_)=>{if(card.Url.Length!=0){CloseEditor();Open?.Invoke(card.Url);}};
            card.Enter+=(_,_)=>{if(card.Top<0)ScrollBy(card.Top-Px(6));else if(card.Bottom>Height-Px(55))ScrollBy(card.Bottom-Height+Px(55));};
            Controls.Add(card);return card;
        }).ToArray();
    }
    internal bool SetExtraSections((string Title,string Url)[] suggestions,(string Title,string Url)[] reading,bool privateHome)
    {
        var changed=_privateHome!=privateHome || !_suggestedPages.SequenceEqual(suggestions) || !_readingPages.SequenceEqual(reading);
        if(!changed)return false;
        _privateHome=privateHome;
        _suggestedPages=suggestions.Take(3).ToArray();_readingPages=reading.Take(3).ToArray();
        UpdateCards(_suggestedButtons,_suggestedPages);
        UpdateCards(_readingButtons,_readingPages);
        _recentRevision++;_options.ResetPopupScene();
        PerformLayout();Invalidate(true);return true;
    }
    private static void UpdateCards(StartSectionCard[] buttons,(string Title,string Url)[] entries)
    {
        for(int i=0;i<buttons.Length;i++)buttons[i].SetEntry(i<entries.Length?entries[i]:default);
    }
    internal bool SetViewedSites(ViewedSite[] entries){
        if(_viewed.SequenceEqual(entries))return false;
        _viewed=entries.Take(3).ToArray();
        for(int i=0;i<_viewedCards.Length;i++)_viewedCards[i].SetEntry(i<_viewed.Length?_viewed[i]:null);
        _recentRevision++;_options.ResetPopupScene();PerformLayout();Invalidate(true);return true;
    }
    private void PlaceViewedCards(int x,int width,int y){
        _viewedTop=y;
        int gap=Px(13),slot=Math.Max(1,(width-gap*2)/3);
        for(int i=0;i<_viewedCards.Length;i++){
            var card=_viewedCards[i];
            card.SetBounds(x+i*(slot+gap),y+Px(42),slot,Px(145));
            card.Visible=_showViewed.Checked && i<_viewed.Length && card.Bounds.IntersectsWith(ClientRectangle);
        }
    }
    private void PlaceExtraCards(int x,int width,int suggestionsTop,int recentTop,int readingTop)
    {
        _suggestionsTop=suggestionsTop;
        _recentTop=recentTop;
        _readingTop=readingTop;
        Place(_suggestedButtons,_suggestedPages,_showSuggestions.Checked,_suggestionsTop);
        Place(_readingButtons,_readingPages,_showReading.Checked,_readingTop);
        void Place(StartSectionCard[] cards,(string Title,string Url)[] entries,bool show,int top){
            int columns=Math.Max(1,entries.Length),gap=Px(9);
            for(int i=0;i<cards.Length;i++){
                var c=cards[i];c.SetBounds(x+i*width/columns,top+Px(32),Math.Max(1,width/columns-gap),Px(51));
                c.Visible=show && i<entries.Length && c.Bounds.IntersectsWith(ClientRectangle);
            }
        }
    }
    private void PaintExtraTitles(Graphics g,Action<string,int> title)
    {
        void Empty(string content,int top){
            using var font=new Font("Segoe UI",Px(13),FontStyle.Regular,GraphicsUnit.Pixel);
            TextRenderer.DrawText(g,content,font,new Point(_left+Px(11),top+Px(31)),
                WallpaperInkAt(new Point(_left+Px(25),top+Px(41))),TextFormatFlags.NoPadding);
        }
        if(ViewedExtent>0)title("Recently Viewed",_viewedTop);
        if(_showSuggestions.Checked){title("Suggestions",_suggestionsTop);if(_suggestedPages.Length==0)Empty(_privateHome?"History is hidden in Private Browsing.":"Suggestions appear as you browse.",_suggestionsTop);}
        if(_showRecentlyClosed.Checked){title("Recently Closed Tabs",_recentTop);if(_recentPages.Length==0)Empty(_privateHome?"Closed tabs are hidden in Private Browsing.":"No recently closed tabs.",_recentTop);}
        if(_showReading.Checked){title("Reading List",_readingTop);if(_readingPages.Length==0)Empty(_privateHome?"Reading List is hidden in Private Browsing.":"Pages you save to Reading List appear here.",_readingTop);}
    }
    private bool CheckExtraSections()
    {
        var originalSuggestions=_suggestedPages;var originalReading=_readingPages;var originalPrivate=_privateHome;var originalViewed=_viewed;bool showViewed=_showViewed.Checked;
        bool showSuggestions=_showSuggestions.Checked,showRecent=_showRecentlyClosed.Checked,showReading=_showReading.Checked;
        try{
            if((DefaultSectionOptions&4)!=0 || (DefaultSectionOptions&112)!=112)return false;
            _showViewed.Checked=true; SetViewedSites([new ViewedSite("youtube.com","https://www.youtube.com/",DateTimeOffset.UtcNow,2,null)]);
            if(ViewedExtent<=0 || _viewedCards[0].Entry?.Count!=2 || _viewedCards[0].Text!="youtube.com")return false;
            _showViewed.Checked=false;if(ViewedExtent!=0 || _viewedCards[0].Visible)return false; _showViewed.Checked=true;
            _showSuggestions.Checked=_showRecentlyClosed.Checked=_showReading.Checked=true;
            SetExtraSections([("Suggested page","https://example.test/")],[("Saved article","https://example.test/article")],false);
            if(_suggestedButtons[0].Text!="Suggested page" || _readingButtons[0].Url!="https://example.test/article" || _suggestionsTop>=_recentTop || _recentTop>=_readingTop)return false;
            if(!SystemInformation.HighContrast){
                using var fixtureIcon=new Bitmap(24,24);
                using(var g=Graphics.FromImage(fixtureIcon))g.Clear(Color.Magenta);
                if(!RememberSuggestionIcon("https://example.test",fixtureIcon))return false;
                try {
                    var button=_suggestedButtons[0];
                    if(button.Width>=button.LogicalToDeviceUnits(86) && button.Height>0){
                        using var shot=new Bitmap(button.Width,button.Height);
                        button.DrawToBitmap(shot,button.ClientRectangle);
                        var pixel=shot.GetPixel(button.LogicalToDeviceUnits(26),button.Height/2);
                        if(pixel.R<220||pixel.G>70||pixel.B<220)return false;
                    }
                }finally{if(_suggestionIcons.Remove("https://example.test",out var icon))icon.Dispose();}
            }
            _showSuggestions.Checked=_showRecentlyClosed.Checked=_showReading.Checked=false;
            if((_suggestedButtons[0].Visible || _readingButtons[0].Visible) || (CurrentSectionOptions&112)!=0)return false;
            SetExtraSections([],[],true);
            return _suggestedButtons[0].Url=="" && _readingButtons[0].Url=="";
        }finally{
            _showSuggestions.Checked=showSuggestions;_showRecentlyClosed.Checked=showRecent;_showReading.Checked=showReading;
            SetExtraSections(originalSuggestions,originalReading,originalPrivate);SetViewedSites(originalViewed);_showViewed.Checked=showViewed;
        }
    }
    private sealed class ViewedCard : Button
    {
        private readonly StartSurface _page;
        private bool _hover;
        internal ViewedSite? Entry{get;private set;}
        internal ViewedCard(StartSurface page){
            _page=page;Visible=false;UseMnemonic=false;Cursor=Cursors.Hand;
            SetStyle(ControlStyles.Opaque|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            MouseEnter+=(_,_)=>{_hover=true;Invalidate();};MouseLeave+=(_,_)=>{_hover=false;Invalidate();};
            GotFocus+=(_,_)=>Invalidate();LostFocus+=(_,_)=>Invalidate();
        }
        internal void SetEntry(ViewedSite? entry){
            if(Entry?.Icon is {} prior)prior.SiteIconChanged-=RefreshIcon;
            Entry=entry;
            if(entry?.Icon is {} icon && !icon.IsDisposed)icon.SiteIconChanged+=RefreshIcon;
            Text=AccessibleName=entry?.Host??"";
            AccessibleDescription=entry is null?"":TimeLabel(entry.Seen)+", "+TabLabel(entry.Count);
            Invalidate();
        }
        private void RefreshIcon(){if(!IsDisposed)Invalidate();}
        protected override void Dispose(bool disposing){
            if(disposing && Entry?.Icon is {} icon)icon.SiteIconChanged-=RefreshIcon;
            base.Dispose(disposing);
        }
        private static string TimeLabel(DateTimeOffset? seen){
            if(seen is null)return "Open tab";
            var age=DateTimeOffset.UtcNow-seen.Value;
            return age.TotalMinutes<1?"Just now":age.TotalHours<1?$"{(int)age.TotalMinutes} min ago":
                age.TotalDays<1?$"{(int)age.TotalHours} hr ago":$"{(int)age.TotalDays} d ago";
        }
        private static string TabLabel(int count)=>count==0?"Open site":count==1?"1 Tab >":$"{count} Tabs >";
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;var state=g.Save();g.TranslateTransform(-Left,-Top);
            var frame=_page._wallpaperFrame; if(frame.Width<=0)frame=_page.ClientRectangle;
            StartWallpaper.PaintStart(g,frame,Bounds,_page.Appearance,_page.PlainLight);g.Restore(state);
            if(Entry is not {} site || Width<10 || Height<10)return;
            int P(int n)=>LogicalToDeviceUnits(n);
            var colors=_page.EditorPalette;bool high=SystemInformation.HighContrast;
            var box=Rectangle.Inflate(ClientRectangle,-1,-1);
            using var shape=SafariSearchPopup.Round(box,P(12));g.SmoothingMode=SmoothingMode.AntiAlias;
            using var fill=new SolidBrush(high?SystemColors.Control:Color.FromArgb(colors.Light?224:222,colors.Light?Color.White:Color.FromArgb(43,43,46)));
            g.FillPath(fill,shape);
            if(_hover||Focused){using var h=new SolidBrush(LiquidMaterial.Hover(colors.Light));g.FillPath(h,shape);}
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(box,-4,-4));
            var ink=high?SystemColors.ControlText:colors.Ink;
            var muted=high?ink:colors.Muted;
            int iconSize=P(30),pad=P(13);
            var iconRect=new Rectangle(pad,P(12),iconSize,iconSize);
            using(var iconShape=SafariSearchPopup.Round(iconRect,P(7)))
            using(var iconFace=new SolidBrush(Color.FromArgb(colors.Light?220:70,Color.White)))g.FillPath(iconFace,iconShape);
            string? tone=site.Host switch{
                "youtube.com" or "youtu.be"=>"youtube","apple.com"=>"apple","icloud.com"=>"cloud",
                "reddit.com"=>"reddit","google.com"=>"google","wikipedia.org"=>"wiki","duckduckgo.com"=>"duckduckgo","fitgirl-repacks.site"=>"fitgirl",_=>null};
            if(site.Icon is {IsDisposed:false} live && (live.HasSiteLogo || tone==null))
                live.PaintSiteIcon(g,Rectangle.Inflate(iconRect,-P(5),-P(5)),ink,false);
            else if(tone==null || !FavoriteLogo.Paint(g,iconRect,tone)){
                using var pen=new Pen(ink,1.2f);var inner=Rectangle.Inflate(iconRect,-P(6),-P(6));
                g.DrawEllipse(pen,inner);g.DrawEllipse(pen,Rectangle.Inflate(inner,-inner.Width/3,0));
                g.DrawLine(pen,inner.Left,inner.Top+inner.Height/2,inner.Right,inner.Top+inner.Height/2);
            }
            using var bold=new Font("Segoe UI Semibold",P(14),FontStyle.Bold,GraphicsUnit.Pixel);
            using var small=new Font("Segoe UI",P(11),FontStyle.Regular,GraphicsUnit.Pixel);
            using var chipFont=new Font("Segoe UI Semibold",P(11),FontStyle.Bold,GraphicsUnit.Pixel);
            const TextFormatFlags flags=TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter;
            TextRenderer.DrawText(g,site.Host,bold,new Rectangle(pad,P(49),Math.Max(1,Width-pad*2),P(20)),ink,flags);
            var clock=new Rectangle(pad,P(82),P(11),P(11));
            using(var pen=new Pen(muted,1f)){g.DrawEllipse(pen,clock);g.DrawLine(pen,clock.Left+clock.Width/2,clock.Top+2,clock.Left+clock.Width/2,clock.Top+clock.Height/2);g.DrawLine(pen,clock.Left+clock.Width/2,clock.Top+clock.Height/2,clock.Right-2,clock.Top+clock.Height/2);}
            TextRenderer.DrawText(g,TimeLabel(site.Seen),small,new Rectangle(clock.Right+P(5),P(77),Math.Max(1,Width-clock.Right-P(9)),P(20)),muted,flags);
            string label=TabLabel(site.Count);
            var chip=new Rectangle(pad,P(112),Math.Min(Math.Max(1,Width-pad*2),TextRenderer.MeasureText(label,chipFont).Width+P(13)),P(20));
            using var chipShape=SafariSearchPopup.Round(chip,P(10));using var chipFill=new SolidBrush(Color.FromArgb(colors.Light?20:35,colors.Light?Color.Black:Color.White));g.FillPath(chipFill,chipShape);
            TextRenderer.DrawText(g,label,chipFont,Rectangle.Inflate(chip,-P(6),0),ink,flags);
        }
    }

    private sealed class StartSectionCard : Button
    {
        private readonly StartSurface _page;
        internal string Url{get;private set;}="";
        private string _host="";
        private bool _hover;
        private readonly bool _suggestion;
        internal StartSectionCard(StartSurface page,bool suggestion){
            _suggestion=suggestion;
            _page=page;Visible=false;UseMnemonic=false;Cursor=Cursors.Hand;
            SetStyle(ControlStyles.Opaque|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            MouseEnter+=(_,_)=>{_hover=true;Invalidate();};MouseLeave+=(_,_)=>{_hover=false;Invalidate();};
            GotFocus+=(_,_)=>Invalidate();LostFocus+=(_,_)=>Invalidate();
        }
        internal void SetEntry((string Title,string Url) entry){
            Url=entry.Url??"";_host=Uri.TryCreate(Url,UriKind.Absolute,out var uri)?uri.IdnHost:"";
            Text=AccessibleName=string.IsNullOrWhiteSpace(entry.Title)?_host:entry.Title;
            AccessibleDescription=_host;
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;var save=g.Save();g.TranslateTransform(-Left,-Top);
            _page.PaintScene(new PaintEventArgs(g,Bounds));g.Restore(save);
            var colors=_page.EditorPalette;bool high=SystemInformation.HighContrast;
            var box=Rectangle.Inflate(ClientRectangle,-1,-1);if(box.Width<8||box.Height<8)return;
            using var shape=SafariSearchPopup.Round(box,LogicalToDeviceUnits(11));
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using var fill=new SolidBrush(high?SystemColors.Control:Color.FromArgb(colors.Light?201:176,colors.Light?Color.White:Color.FromArgb(48,48,48)));
            g.FillPath(fill,shape);
            if(_hover || Focused){using var h=new SolidBrush(LiquidMaterial.Hover(colors.Light));g.FillPath(h,shape);}
            SavedGlassPaint.Highlight(g,shape,box,colors);SavedGlassPaint.Rim(g,shape,box,colors,Focused&&ShowFocusCues);
            int P(int n)=>LogicalToDeviceUnits(n);
            using var title=new Font("Segoe UI Semibold",P(13),FontStyle.Regular,GraphicsUnit.Pixel);
            using var hint=new Font("Segoe UI",P(11),FontStyle.Regular,GraphicsUnit.Pixel);
            const TextFormatFlags flags=TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter;
            var ink=high?SystemColors.ControlText:colors.Ink;
            int textX=P(12);
            if(_suggestion && Width>=P(86)){
                var icon=new Rectangle(P(10),(Height-P(32))/2,P(32),P(32));
                using var iconShape=SafariSearchPopup.Round(icon,P(8));
                using var iconFill=new SolidBrush(high?SystemColors.ControlLight:Color.FromArgb(colors.Light?230:45,Color.White));
                g.FillPath(iconFill,iconShape);
                string host=_host.StartsWith("www.",StringComparison.OrdinalIgnoreCase)?_host[4..]:_host;
                string? tone=host switch{
                    "youtube.com" or "youtu.be"=>"youtube","apple.com"=>"apple","icloud.com"=>"cloud",
                    "reddit.com"=>"reddit","google.com"=>"google","wikipedia.org" or "en.wikipedia.org"=>"wiki",
                    "duckduckgo.com"=>"duckduckgo","fitgirl-repacks.site"=>"fitgirl",_=>null};
                if(!high && TabFavicon.Origin(Url) is {} origin && _page._suggestionIcons.TryGetValue(origin,out var bitmap)){
                    var oldMode=g.InterpolationMode;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.DrawImage(bitmap,Rectangle.Inflate(icon,-P(4),-P(4)));g.InterpolationMode=oldMode;
                }else if(high || tone is null || !FavoriteLogo.Paint(g,icon,tone)){
                    string mark=host.Length>0?host[..1].ToUpperInvariant():"?";
                    using var glyph=new Font("Segoe UI Semibold",P(16),FontStyle.Bold,GraphicsUnit.Pixel);
                    TextRenderer.DrawText(g,mark,glyph,icon,ink,TextFormatFlags.NoPadding|TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
                }
                textX=icon.Right+P(9);
            }
            TextRenderer.DrawText(g,Text,title,new Rectangle(textX,P(3),Math.Max(1,Width-textX-P(10)),P(24)),ink,flags);
            TextRenderer.DrawText(g,_host,hint,new Rectangle(textX,P(25),Math.Max(1,Width-textX-P(10)),P(20)),high?ink:colors.Muted,flags);
        }
    }
}
internal sealed partial class Browser
{
    private static readonly (string Title,string Url)[] StarterSuggestions=[
        ("GitHub","https://github.com/"),("Internet Archive","https://archive.org/"),("MDN Web Docs","https://developer.mozilla.org/")];
    private readonly Dictionary<string,(string Url,DateTimeOffset Seen)> _recentSites=new(StringComparer.OrdinalIgnoreCase);
    private Tab? _lastViewedTab;
    private string? _lastViewedAddress;
    private static string? ViewedHost(string url){
        if(RestorableWebAddress.Filter(url) is not {} safe)return null;
        string host=new Uri(safe).IdnHost;
        return host.StartsWith("www.",StringComparison.OrdinalIgnoreCase)?host[4..]:host;
    }
    private void RecordRecentSite(Tab tab,string address){
        if(HasPrivateTab(tab)||tab.LoginOpener!=null||ViewedHost(address) is not {} host){
            _lastViewedTab=null;_lastViewedAddress=null;return;
        }
        if(_lastViewedTab==tab && _lastViewedAddress==address)return;
        _lastViewedTab=tab;_lastViewedAddress=address;
        _recentSites[host]=(address,DateTimeOffset.UtcNow);
        if(_recentSites.Count>60)_recentSites.Remove(_recentSites.MinBy(pair=>pair.Value.Seen).Key);
    }
    private StartSurface.ViewedSite[] RecentViewedSites(){
        var open=_items.Where(t=>!HasPrivateTab(t)&&t.LoginOpener==null)
            .Select(t=>(Tab:t,Url:DisplayedAddress(t))).Where(t=>ViewedHost(t.Url)!=null)
            .GroupBy(t=>ViewedHost(t.Url)!,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.OrdinalIgnoreCase);
        return _recentSites.OrderByDescending(p=>p.Value.Seen).Select(p=>p.Key).Concat(open.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(3).Select(host=>{
                var tabs=open.GetValueOrDefault(host)??[];
                var seen=_recentSites.TryGetValue(host,out var visit);
                var url=seen?visit.Url:tabs[0].Url;
                var icon=tabs.Select(t=>t.Tab.Strip).FirstOrDefault(t=>t.HasSiteLogo)??tabs.FirstOrDefault().Tab?.Strip;
                return new StartSurface.ViewedSite(host,url,seen?visit.Seen:null,tabs.Length,icon);
            }).ToArray();
    }
    private void OpenRecentViewed(string address){
        if(!_home.Visible || HasPrivateTab(_active) || ViewedHost(address) is not {} host)return;
        var existing=_items.FirstOrDefault(t=>!HasPrivateTab(t)&&t.LoginOpener==null&&DisplayedAddress(t)==address)
            ??_items.FirstOrDefault(t=>!HasPrivateTab(t)&&t.LoginOpener==null&&ViewedHost(DisplayedAddress(t))==host);
        if(existing!=null)SelectTab(existing);
        else if(_active is {ShowsSharedStart:true} tab)NavigateTab(tab,address);
        FocusPage();
    }
    private void RefreshStartPageSections()
    {
        if(_home.IsDisposed)return;
        bool priv=HasPrivateTab(_active);
        bool viewedChanged=_home.SetViewedSites(priv?[]:RecentViewedSites());
        if(priv){if(_home.SetExtraSections([],[],true)|viewedChanged){_overviewHomePreview?.Dispose();_overviewHomePreview=null;}return;}
        var reading=_sidebar.ReadingList.Reverse().Take(3).Select(r=>(r.Title,r.Address)).ToArray();
        var excluded=_home.ProfileFavoriteItems.Select(f=>f.Url).Concat(reading.Select(r=>r.Address)).ToHashSet(StringComparer.Ordinal);
        var suggested=_shortcutHistory.AsEnumerable().Reverse().Select(r=>(r.Title,Url:r.Address))
            .Concat(StarterSuggestions).Where(item=>!excluded.Contains(item.Url) && BrowserPreferences.ValidateHomepage(item.Url)!=null)
            .DistinctBy(item=>new Uri(item.Url).IdnHost,StringComparer.OrdinalIgnoreCase).Take(3).ToArray();
        if(_home.SetExtraSections(suggested,reading,false)|viewedChanged){_overviewHomePreview?.Dispose();_overviewHomePreview=null;}
    }
}
