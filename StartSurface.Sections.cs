using System.Drawing.Drawing2D;

internal sealed partial class StartSurface
{
    private static readonly int DefaultSectionOptions=1|2|16|32|64;
    private readonly CheckBox _showSuggestions=new GlassToggle(){Text="Suggestions",Checked=true};
    private readonly CheckBox _showRecentlyClosed=new GlassToggle(){Text="Recently Closed Tabs",Checked=true};
    private readonly CheckBox _showReading=new GlassToggle(){Text="Reading List",Checked=true};
    private (string Title,string Url)[] _suggestedPages=[], _readingPages=[];
    private StartSectionCard[] _suggestedButtons=[],_readingButtons=[];
    private bool _privateHome;
    private int _suggestionsTop,_readingTop;
    private int SuggestionExtent=>_showSuggestions.Checked?Px(_suggestedPages.Length==0?82:110):0;
    private int RecentExtent=>_showRecentlyClosed.Checked?Px(_recentPages.Length==0?82:92):0;
    private int ReadingExtent=>_showReading.Checked?Px(_readingPages.Length==0?82:110):0;
    private int ExtraExtent=>SuggestionExtent+RecentExtent+ReadingExtent;

    private void InitializeExtraSections()
    {
        _suggestedButtons=CreateCards(_suggestedPages);
        _readingButtons=CreateCards(_readingPages);
        foreach(var toggle in new[]{_showSuggestions,_showRecentlyClosed,_showReading}){
            _options.Controls.Add(toggle);
            toggle.CheckedChanged+=(_,_)=>{Relayout();SaveSectionOptions();};
        }
    }
    private StartSectionCard[] CreateCards((string Title,string Url)[] entries)
    {
        return Enumerable.Range(0,3).Select(index=>{
            var card=new StartSectionCard(this);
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
    private void PlaceExtraCards(int x,int width,int firstY)
    {
        _suggestionsTop=firstY;
        _recentTop=_suggestionsTop+SuggestionExtent;
        _readingTop=_recentTop+RecentExtent;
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
        if(_showSuggestions.Checked){title("Suggestions",_suggestionsTop);if(_suggestedPages.Length==0)Empty(_privateHome?"History is hidden in Private Browsing.":"Suggestions appear as you browse.",_suggestionsTop);}
        if(_showRecentlyClosed.Checked){title("Recently Closed Tabs",_recentTop);if(_recentPages.Length==0)Empty(_privateHome?"Closed tabs are hidden in Private Browsing.":"No recently closed tabs.",_recentTop);}
        if(_showReading.Checked){title("Reading List",_readingTop);if(_readingPages.Length==0)Empty(_privateHome?"Reading List is hidden in Private Browsing.":"Pages you save to Reading List appear here.",_readingTop);}
    }
    private bool CheckExtraSections()
    {
        var originalSuggestions=_suggestedPages;var originalReading=_readingPages;var originalPrivate=_privateHome;
        bool showSuggestions=_showSuggestions.Checked,showRecent=_showRecentlyClosed.Checked,showReading=_showReading.Checked;
        try{
            if((DefaultSectionOptions&4)!=0 || (DefaultSectionOptions&112)!=112)return false;
            _showSuggestions.Checked=_showRecentlyClosed.Checked=_showReading.Checked=true;
            SetExtraSections([("Suggested page","https://example.test/")],[("Saved article","https://example.test/article")],false);
            if(_suggestedButtons[0].Text!="Suggested page" || _readingButtons[0].Url!="https://example.test/article" || _suggestionsTop>=_recentTop || _recentTop>=_readingTop)return false;
            _showSuggestions.Checked=_showRecentlyClosed.Checked=_showReading.Checked=false;
            if((_suggestedButtons[0].Visible || _readingButtons[0].Visible) || (CurrentSectionOptions&112)!=0)return false;
            SetExtraSections([],[],true);
            return _suggestedButtons[0].Url=="" && _readingButtons[0].Url=="";
        }finally{
            _showSuggestions.Checked=showSuggestions;_showRecentlyClosed.Checked=showRecent;_showReading.Checked=showReading;
            SetExtraSections(originalSuggestions,originalReading,originalPrivate);
        }
    }
    private sealed class StartSectionCard : Button
    {
        private readonly StartSurface _page;
        internal string Url{get;private set;}="";
        private string _host="";
        private bool _hover;
        internal StartSectionCard(StartSurface page){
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
            TextRenderer.DrawText(g,Text,title,new Rectangle(P(12),P(3),Math.Max(1,Width-P(24)),P(24)),ink,flags);
            TextRenderer.DrawText(g,_host,hint,new Rectangle(P(12),P(25),Math.Max(1,Width-P(24)),P(20)),high?ink:colors.Muted,flags);
        }
    }
}
internal sealed partial class Browser
{
    private static readonly (string Title,string Url)[] StarterSuggestions=[
        ("GitHub","https://github.com/"),("Internet Archive","https://archive.org/"),("MDN Web Docs","https://developer.mozilla.org/")];
    private void RefreshStartPageSections()
    {
        if(_home.IsDisposed)return;
        bool priv=HasPrivateTab(_active);
        if(priv){if(_home.SetExtraSections([],[],true)){_overviewHomePreview?.Dispose();_overviewHomePreview=null;}return;}
        var reading=_sidebar.ReadingList.Reverse().Take(3).Select(r=>(r.Title,r.Address)).ToArray();
        var excluded=_home.ProfileFavoriteItems.Select(f=>f.Url).Concat(reading.Select(r=>r.Address)).ToHashSet(StringComparer.Ordinal);
        var suggested=_shortcutHistory.AsEnumerable().Reverse().Select(r=>(r.Title,Url:r.Address))
            .Concat(StarterSuggestions).Where(item=>!excluded.Contains(item.Url) && BrowserPreferences.ValidateHomepage(item.Url)!=null)
            .DistinctBy(item=>new Uri(item.Url).IdnHost,StringComparer.OrdinalIgnoreCase).Take(3).ToArray();
        if(_home.SetExtraSections(suggested,reading,false)){_overviewHomePreview?.Dispose();_overviewHomePreview=null;}
    }
}
