internal sealed partial class PreferencesWindow
{
    private readonly Button _searchHelp=new GlassSettingsButton {Text="?",AccessibleName="Search help",Visible=false,Anchor=AnchorStyles.Bottom|AnchorStyles.Right};

    private void ConfigureSearchFrame()
    {
        int Px(int n)=>LogicalToDeviceUnits(n);
        PaneSize=new Size(Px(834),Px(390));
        _body.Padding=new Padding(0,Px(18),0,0);
        _rows.ColumnStyles[0].Width=Px(342);
        _rows.ColumnStyles[1].Width=Px(440);
        _searchHelp.SetBounds(PaneSize.Width-Px(47),PaneSize.Height-Px(43),Px(28),Px(28));
    }

    private void SearchRow(string label,Control control,int height=23,int top=0)
    {
        GeneralRow(label,control,top,height);
        _rows.RowStyles[_rows.RowCount-1].Height=LogicalToDeviceUnits(height+top);
        _rows.GetControlFromPosition(0,_rows.RowCount-1)!.Margin=new Padding(0,LogicalToDeviceUnits(top),LogicalToDeviceUnits(8),0);
    }

    private void AddSearchRows()
    {
        int Px(int n)=>LogicalToDeviceUnits(n);
        var engines=BrowserPreferences.Engines;
        int Index(string? engine)=>Math.Max(0,Array.IndexOf(engines,engine));
        var regular=GeneralChoice("Search engine:",engines,Index(_prefs.SearchEngine));
        regular.Width=Px(130);
        _rows.RowStyles[_rows.RowCount-1].Height=Px(26);

        var share=new CheckBox{Text="Also use in Private Browsing",AccessibleName="Also use in Private Browsing",Checked=_prefs.UseRegularSearchInPrivate,Width=Px(380)};
        SearchRow("",share);
        var separate=GeneralChoice("Private Browsing search engine:",engines,Index(_prefs.SearchEngineFor(true)),top:16);
        separate.Width=Px(130);
        separate.Enabled=!share.Checked;
        bool syncing=false;
        void SyncSeparate(){
            syncing=true;
            try{
                separate.SelectedIndex=Index(_prefs.SearchEngineFor(true));
                separate.Enabled=!share.Checked;
            } finally {syncing=false;}
        }
        regular.Enabled=true;
        regular.SelectedIndexChanged+=(_,_)=>{
            if(regular.SelectedIndex<0)return;
            _prefs.SearchEngine=engines[regular.SelectedIndex];
            SyncSeparate();Apply();
        };
        share.CheckedChanged+=(_,_)=>{
            _prefs.UseRegularSearchInPrivate=share.Checked;
            SyncSeparate();Apply();
        };
        separate.SelectedIndexChanged+=(_,_)=>{
            if(syncing || share.Checked || separate.SelectedIndex<0)return;
            _prefs.PrivateSearchEngine=engines[separate.SelectedIndex];Apply();
        };

        CheckBox Option(string text,bool value,Action<bool> set)
        {
            var check=new CheckBox {Text=text,AccessibleName=text,Checked=value,Width=Px(420),AutoSize=false};
            check.CheckedChanged+=(_,_)=>{set(check.Checked);Apply();};
            return check;
        }
        var suggestions=Option("Include search engine suggestions",_prefs.ProviderSearchSuggestions,b=>_prefs.ProviderSearchSuggestions=b);
        SearchRow("Smart Search field:",suggestions,23,5);
        var hint=new Label{Tag="SearchHint",Padding=new Padding(Px(20),0,0,0),Width=Px(427),Font=_status.Font};
        void UpdateProviderHint(){
            suggestions.Enabled=SmartSearchFeatures.SupportsSuggestions(_prefs.SearchEngineFor(false));
            hint.Text=suggestions.Enabled
                ?"When on, partial search terms go to your search engine.\nPrivate Browsing never sends partial queries."
                :"This provider has no suggestions here.\nPrivate Browsing never sends partial queries.";
        }
        regular.SelectedIndexChanged+=(_,_)=>UpdateProviderHint();
        UpdateProviderHint();
        SearchRow("",hint,33);
        SearchRow("",Option("Include suggested websites",_prefs.IncludeLocalWebsiteSuggestions,b=>_prefs.IncludeLocalWebsiteSuggestions=b));
        var quickRow=new Panel {Width=Px(430),BackColor=BackColor};
        var siteSearch=Option("Enable Quick Website Search",_prefs.QuickWebsiteSearch,b=>_prefs.QuickWebsiteSearch=b);
        siteSearch.Dock=DockStyle.Left;siteSearch.Width=Px(211);
        var manage=ActionButton("Manage Websites...",ShowSearchWebsites);
        manage.Dock=DockStyle.Left;manage.Width=Px(147);manage.Enabled=siteSearch.Checked;
        siteSearch.CheckedChanged+=(_,_)=>manage.Enabled=siteSearch.Checked;
        quickRow.Controls.Add(manage);quickRow.Controls.Add(siteSearch);
        SearchRow("",quickRow);
        SearchRow("",Option("Preload Top Hit in the background",_prefs.PreloadSearchTopHit,b=>_prefs.PreloadSearchTopHit=b));
        SearchRow("",Option("Show Start Page shortcuts",_prefs.ShowSearchQuickAccess,b=>_prefs.ShowSearchQuickAccess=b));
        ColorSearchRows();
        ColorSearchRows();
    }

    private void ColorSearchRows()
    {
        foreach(var group in _rows.Controls.OfType<Panel>()){
            group.BackColor=BackColor;
            foreach(var check in group.Controls.OfType<CheckBox>()){check.ForeColor=Ink;check.BackColor=BackColor;}
        }
        foreach(Control control in _rows.Controls)
            if(control is Label or CheckBox)
                control.ForeColor=control.Tag is "SearchHint" or "SearchUnavailable"
                    ? (SystemInformation.HighContrast?SystemColors.WindowText:Light?Color.FromArgb(89,89,89):Color.FromArgb(174,174,174))
                    : Ink;
    }

    private void ShowSearchWebsites()
    {
        using var dialog=new Form {Text="Manage Websites",StartPosition=FormStartPosition.CenterParent,
            FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,ShowInTaskbar=false,
            ClientSize=new Size(440,236),BackColor=BackColor,ForeColor=Ink,Font=Font};
        using var list=new CheckedListBox {Location=new Point(20,51),Size=new Size(400,99),CheckOnClick=true,
            BackColor=Field,ForeColor=Ink,AccessibleName="Quick Website Search sites"};
        for(int i=0;i<SmartSearchFeatures.SiteNames.Length;i++)
            list.Items.Add(SmartSearchFeatures.SiteNames[i],(_prefs.SearchWebsiteMask&(1<<i))!=0);
        var intro=new Label {Text="Choose which site shortcuts to keep.",Location=new Point(20,17),AutoSize=true};
        var example=new Label {Text="Example: type wikipedia moon landing in the address bar.",Location=new Point(20,155),AutoSize=true};
        var done=ActionButton("Done",()=>dialog.DialogResult=DialogResult.OK);
        var cancel=ActionButton("Cancel",()=>dialog.DialogResult=DialogResult.Cancel);
        done.SetBounds(330,193,90,29);cancel.SetBounds(230,193,90,29);
        dialog.Controls.AddRange([intro,list,example,cancel,done]);
        dialog.AcceptButton=done;dialog.CancelButton=cancel;
        ScarfariDialog.Attach(dialog);
        if(dialog.ShowDialog(this)!=DialogResult.OK)return;
        _prefs.SearchWebsiteMask=list.CheckedIndices.Cast<int>().Aggregate(0,(bits,i)=>bits|(1<<i));
        Apply();
    }


    private void ShowSearchHelp() => ScarfariDialog.Notice(this,
        "Choose a search engine for regular browsing. Uncheck Also use in Private Browsing to choose a separate engine. Suggested websites use a local list, not Apple services. Search engine suggestions send partial terms to the selected provider when enabled, never in Private Browsing. Quick Website Search uses site names as shortcuts. Preload fetches eligible public homepage hits before you click, without scripts or Private Browsing.",
        "Search");

    private bool CheckSearchLayout()
    {
        var choices=_rows.Controls.OfType<ComboBox>().ToArray();
        var share=_rows.Controls.OfType<CheckBox>().Single(c=>c.Text=="Also use in Private Browsing");
        var quick=_rows.Controls.OfType<CheckBox>().Single(c=>c.Text=="Show Start Page shortcuts");
        if(choices.Length!=2 || !choices[0].Enabled || choices[0].Left!=choices[1].Left ||
            choices[1].Enabled==share.Checked || _rows.Controls.OfType<CheckBox>().Count()!=5 || _rows.Controls.OfType<Panel>().SelectMany(c=>c.Controls.OfType<Button>()).Count()!=1 ||
            !_searchHelp.Visible || _tabsHelp.Visible || _rows.Bottom>_body.ClientSize.Height)return false;
        bool priorShare=share.Checked,priorQuick=quick.Checked;
        string originalTheme=_prefs.WindowAppearance;
        try {
            share.Checked=false; choices[0].SelectedIndex=2; choices[1].SelectedIndex=1; quick.Checked=false;
            if(!choices[1].Enabled || _prefs.SearchEngineFor(false)!="DuckDuckGo" ||
                _prefs.SearchEngineFor(true)!="Bing" || _prefs.ShowSearchQuickAccess)return false;
            share.Checked=true;
            if(choices[1].Enabled || choices[1].SelectedIndex!=2 || _prefs.SearchEngineFor(true)!="DuckDuckGo")return false;
            share.Checked=false;
            if(choices[1].SelectedIndex!=1)return false;
            share.Checked=priorShare;quick.Checked=priorQuick;
            var options=_rows.Controls.OfType<CheckBox>().Concat(_rows.Controls.OfType<Panel>().SelectMany(c=>c.Controls.OfType<CheckBox>())).ToArray();
            foreach(var option in options.Where(c=>c!=share && c!=quick)){
                bool previous=option.Checked; option.Checked=!previous;
                bool value=option.Text switch {
                    "Include search engine suggestions"=>_prefs.ProviderSearchSuggestions,
                    "Include suggested websites"=>_prefs.IncludeLocalWebsiteSuggestions,
                    "Enable Quick Website Search"=>_prefs.QuickWebsiteSearch,
                    "Preload Top Hit in the background"=>_prefs.PreloadSearchTopHit,
                    _=>previous
                };
                option.Checked=previous;
                if(value==previous)return false;
            }
            _prefs.WindowAppearance="Dark";CommitTheme();
            using var frame=new Bitmap(Width,Height);DrawToBitmap(frame,ClientRectangle);
            var cli=Environment.GetCommandLineArgs();
            if(cli.Length==3 && cli[1]=="--settings-check")frame.Save(Path.ChangeExtension(cli[2],".search.png"));
            return true;
        } finally {_prefs.WindowAppearance=originalTheme;CommitTheme();}
    }
}
