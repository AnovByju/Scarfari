internal sealed partial class PreferencesWindow
{
    [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string>? WebsiteRulesAddress {get;set;}
    [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string>? ReadAdGuardStatus {get;set;}
    internal Action? RefreshAdGuardStatus {get;private set;}
    private sealed record WebsiteCategory(string Name,string Icon,Color Color);
    private static readonly WebsiteCategory[] WebsiteCategories=[
        new("Reader","\uE8A5",Color.FromArgb(67,148,255)),
        new("Content Blockers","\uE83D",Color.FromArgb(61,201,71)),
        new("Auto-Play","\uE768",Color.FromArgb(240,156,27)),
        new("Page Zoom","\uE8A3",Color.FromArgb(240,156,27)),
        new("Camera","\uE722",Color.FromArgb(109,124,135)),
        new("Microphone","\uE720",Color.FromArgb(109,124,135)),
        new("Screen Sharing","\uE7F4",Color.FromArgb(19,163,228)),
        new("Location","\uE81D",Color.FromArgb(47,140,245)),
        new("Downloads","\uE896",Color.FromArgb(117,95,239)),
        new("Notifications","\uEA8F",Color.FromArgb(232,84,85)),
        new("Pop-up Windows","\uE8A7",Color.FromArgb(109,124,135))
    ];
    private static Bitmap? LoadWebsiteIcon(string name)
    {
        string key=name.ToLowerInvariant().Replace(' ','-');
        using var stream=typeof(PreferencesWindow).Assembly.GetManifestResourceStream("Scarfari.WebsiteIcons."+key+".png");
        if(stream==null)return null;
        using var image=Image.FromStream(stream);
        return new Bitmap(image);
    }

    private void ConfigureWebsitesFrame()
    {
        int Px(int n)=>LogicalToDeviceUnits(n);
        PaneSize=new Size(Px(834),Px(602));
        _body.Padding=new Padding(Px(18),Px(17),Px(18),0);
        _rows.ColumnStyles[0].Width=Px(236);
        _rows.ColumnStyles[1].Width=Px(562);
    }

    private void AddWebsitesRows()
    {
        int Px(int n)=>LogicalToDeviceUnits(n);
        var rules=_prefs.WebsiteRules??=new();
        rules.ReaderByHost??=new(StringComparer.OrdinalIgnoreCase);
        rules.ZoomByHost??=new(StringComparer.OrdinalIgnoreCase);

        Color pane=SystemInformation.HighContrast?SystemColors.Window:Light?Color.FromArgb(248,248,248):Color.FromArgb(35,35,35);
        Color canvas=SystemInformation.HighContrast?SystemColors.Window:Light?Color.FromArgb(255,255,255):Color.FromArgb(29,29,29);
        var root=new Panel{Width=Px(798),Height=Px(475),Margin=Padding.Empty,Anchor=AnchorStyles.Left|AnchorStyles.Top,TabStop=false};
        var left=new Panel{Location=new Point(0,0),Size=new Size(Px(235),Px(435)),BackColor=canvas,Tag="WebsiteCanvas"};
        left.Paint+=(_,e)=>{using var pen=new Pen(SystemInformation.HighContrast?SystemColors.WindowText:Light?Color.FromArgb(190,190,190):Color.FromArgb(70,70,70));e.Graphics.DrawRectangle(pen,0,0,left.Width-1,left.Height-1);};
        var general=new Label{Text="General",Location=new Point(Px(11),Px(4)),Size=new Size(Px(190),Px(18)),Font=_status.Font,ForeColor=Subtle,Tag="WebsiteHint"};
        var categories=new ListBox {AccessibleName="Website settings categories",Location=new Point(Px(1),Px(23)),
            Size=new Size(Px(233),Px(411)),BorderStyle=BorderStyle.None,DrawMode=DrawMode.OwnerDrawFixed,
            ItemHeight=Px(39),IntegralHeight=false,BackColor=canvas,ForeColor=Ink,Tag="WebsiteCanvas"};
        var icon=new Font("Segoe MDL2 Assets",10);
        var categoryImages=WebsiteCategories.Select(c=>LoadWebsiteIcon(c.Name)).ToArray();
        categories.Disposed+=(_,_)=>{icon.Dispose();foreach(var image in categoryImages)image?.Dispose();};
        categories.Items.AddRange(WebsiteCategories.Select(c=>c.Name).Cast<object>().ToArray());
        categories.DrawItem+=(_,e)=>{
            if(e.Index<0)return;
            bool selected=(e.State&DrawItemState.Selected)!=0;
            var item=WebsiteCategories[e.Index];
            using var bg=new SolidBrush(selected?(SystemInformation.HighContrast?SystemColors.Highlight:Color.FromArgb(0,92,204)):categories.BackColor);
            e.Graphics.FillRectangle(bg,e.Bounds);
            var box=new Rectangle(e.Bounds.X+Px(14),e.Bounds.Y+Px(6),Px(27),Px(27));
            if(!SystemInformation.HighContrast && categoryImages[e.Index] is { } image){
                var state=e.Graphics.Save();
                e.Graphics.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                e.Graphics.DrawImage(image,box);
                e.Graphics.Restore(state);
            }else{
                using var path=SafariSearchPopup.Round(box,Px(6));
                using var fill=new SolidBrush(SystemInformation.HighContrast?SystemColors.Highlight:item.Color);
                e.Graphics.FillPath(fill,path);
                TextRenderer.DrawText(e.Graphics,item.Icon,icon,box,SystemInformation.HighContrast?SystemColors.HighlightText:Color.White,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            }
            TextRenderer.DrawText(e.Graphics,item.Name,Font,new Rectangle(e.Bounds.X+Px(51),e.Bounds.Y,e.Bounds.Width-Px(55),e.Bounds.Height),
                selected?(SystemInformation.HighContrast?SystemColors.HighlightText:Color.White):Ink,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            e.DrawFocusRectangle();
        };
        left.Controls.AddRange([general,categories]);
        var right=new Panel{Location=new Point(Px(247),0),Size=new Size(Px(550),Px(435)),BackColor=pane,Tag="WebsitePane"};
        var heading=new Label{Location=new Point(Px(20),Px(10)),Size=new Size(Px(510),Px(25)),TextAlign=ContentAlignment.MiddleLeft};
        var list=new ListBox{AccessibleName="Configured websites",Location=new Point(Px(20),Px(42)),Size=new Size(Px(510),Px(340)),
            BorderStyle=BorderStyle.FixedSingle,BackColor=canvas,ForeColor=Ink,IntegralHeight=false,Tag="WebsiteCanvas"};
        var empty=new Label{Location=list.Location,Size=list.Size,TextAlign=ContentAlignment.MiddleCenter,Text="No Configured Websites",
            BackColor=canvas,ForeColor=Subtle,BorderStyle=BorderStyle.FixedSingle,Tag="WebsiteCanvasHint"};
        var remove=ActionButton("Remove",()=>{});
        var add=ActionButton("Use Current Site",()=>{});
        remove.SetBounds(Px(19),Px(396),Px(75),Px(28));add.SetBounds(Px(98),Px(396),Px(122),Px(28));
        var other=new Label{Text="When visiting other websites:",Location=new Point(Px(277),Px(390)),Size=new Size(Px(177),Px(40)),
            TextAlign=ContentAlignment.MiddleRight};
        GlassSettingsChoice Choice(string name,Rectangle at)=>new(){Compact=true,AccessibleName=name,Bounds=at,BackColor=Field,ForeColor=Ink,
            DropDownStyle=ComboBoxStyle.DropDownList};
        var defaults=Choice("Default for other websites",new Rectangle(Px(463),Px(398),Px(67),Px(25)));
        var site=Choice("Setting for selected website",new Rectangle(Px(229),Px(398),Px(70),Px(25)));
        // The per-site choice overlays the list footer only; it never covers the other-sites label.
        other.Left=Px(300);other.Width=Px(156);other.Font=_status.Font;
        var adToggle=new CheckBox {Text="Use AdGuard content blocking",AccessibleName="Use AdGuard content blocking",
            Location=new Point(Px(20),Px(52)),Size=new Size(Px(500),Px(30)),Checked=_prefs.AdGuardEnabled};
        var adStatus=new Label{Location=new Point(Px(42),Px(86)),Size=new Size(Px(490),Px(30)),Tag="WebsiteHint",AccessibleName="AdGuard status"};
        var adDetail=new Label{Text="Blocks eligible third-party ad servers and filters supported YouTube ads. Some in-stream ads may still play. Changes take effect after reopening Scarfari.",
            Location=new Point(Px(42),Px(127)),Size=new Size(Px(469),Px(95)),Tag="WebsiteHint"};
        void UpdateAdGuard()=>adStatus.Text=ReadAdGuardStatus?.Invoke()??"AdGuard content blocking uses WebKit.";
        RefreshAdGuardStatus=UpdateAdGuard;
        right.Disposed+=(_,_)=>{if(RefreshAdGuardStatus==UpdateAdGuard)RefreshAdGuardStatus=null;};
        adToggle.CheckedChanged+=(_,_)=>{_prefs.AdGuardEnabled=adToggle.Checked;Apply();UpdateAdGuard();};
        right.Controls.AddRange([heading,list,empty,remove,add,other,defaults,site,adToggle,adStatus,adDetail]);
        var help=ActionButton("?",()=>ScarfariDialog.Notice(this,
            "Reader and Page Zoom can use a default or a saved rule for the current site. Reader only opens when a page contains a readable article. Private tabs do not save site rules. Other categories do not have per-site controls in this build.","Website settings"));
        help.AccessibleName="Website settings help";help.SetBounds(Px(769),Px(450),Px(28),Px(25));
        root.Controls.AddRange([left,right,help]);
        _rows.RowCount=1;
        _rows.RowStyles.Add(new RowStyle(SizeType.Absolute,Px(475)));
        _rows.Controls.Add(root,0,0);
        _rows.SetColumnSpan(root,2);

        bool refreshing=false;
        List<string> hosts=[];
        bool reader()=>categories.SelectedIndex==0;
        bool supported()=>categories.SelectedIndex is 0 or 3;
        string? chosen()=>list.SelectedIndex>=0 && list.SelectedIndex<hosts.Count?hosts[list.SelectedIndex]:null;
        void Options(ComboBox combo,int at){
            combo.Items.Clear();
            if(reader())combo.Items.AddRange(["Off","On"]);
            else combo.Items.AddRange(WebsiteSettings.ZoomLevels.Select(WebsiteSettings.ZoomLabel).Cast<object>().ToArray());
            combo.SelectedIndex=at;
        }
        int IndexZoom(int level)=>Math.Max(0,Array.IndexOf(WebsiteSettings.ZoomLevels,level));
        void RefreshRows(string? select=null){
            refreshing=true;
            try{
                bool on=supported();
                heading.Text=categories.SelectedIndex switch {
                    0=>"Automatically use Reader on the websites below:",
                    1=>"AdGuard content blocking",
                    3=>"Page zoom for the websites below:",
                    _=>"Per-site "+categories.Text.ToLowerInvariant()+" is not available."
                };
                IEnumerable<string> keys=reader()?rules.ReaderByHost.Keys:rules.ZoomByHost.Keys;
                hosts=on ? keys.Where(h=>WebsiteSettings.HostKey("https://"+h+"/")==h).OrderBy(h=>h,StringComparer.Ordinal).ToList() : [];
                list.Items.Clear();
                foreach(string host in hosts)
                    list.Items.Add(host+"   ·   "+(reader()?(rules.ReaderByHost[host]?"On":"Off"):WebsiteSettings.ZoomLabel(rules.ZoomFor(host))));
                empty.Visible=hosts.Count==0;
                empty.Text=on?"No Configured Websites":"No per-site controls in this build";
                list.Visible=hosts.Count>0;
                if(select!=null)list.SelectedIndex=hosts.IndexOf(select);
                else if(hosts.Count>0)list.SelectedIndex=0;
                bool blocker=categories.SelectedIndex==1;
                adToggle.Visible=adStatus.Visible=adDetail.Visible=blocker;
                if(blocker){empty.Visible=false;UpdateAdGuard();}
                other.Visible=defaults.Visible=remove.Visible=add.Visible=!blocker;
                defaults.Enabled=on;remove.Enabled=on && chosen()!=null;
                site.Enabled=remove.Enabled;site.Visible=remove.Enabled;
                string? active=WebsiteSettings.HostKey(WebsiteRulesAddress?.Invoke());
                add.Enabled=on && active!=null && !hosts.Contains(active,StringComparer.OrdinalIgnoreCase);
                if(on){
                    Options(defaults,reader()?(rules.ReaderDefault?1:0):IndexZoom(rules.ZoomFor("")));
                    if(chosen() is {} host)Options(site,reader()?(rules.ReaderByHost[host]?1:0):IndexZoom(rules.ZoomFor(host)));
                    else site.Items.Clear();
                }else {defaults.Items.Clear();site.Items.Clear();}
            }finally{refreshing=false;}
        }
        void SetSite(bool remove){
            string? target=remove?chosen():WebsiteSettings.HostKey(WebsiteRulesAddress?.Invoke());
            if(!supported() || target==null)return;
            if(reader()){
                if(remove)rules.ReaderByHost.Remove(target);
                else rules.ReaderByHost[target]=rules.ReaderDefault;
            }else {
                if(remove)rules.ZoomByHost.Remove(target);
                else rules.ZoomByHost[target]=rules.ZoomFor("");
            }
            Apply();RefreshRows(remove?null:target);
        }
        remove.Click+=(_,_)=>SetSite(remove:true);
        add.Click+=(_,_)=>SetSite(remove:false);
        categories.SelectedIndexChanged+=(_,_)=>RefreshRows();
        list.SelectedIndexChanged+=(_,_)=>{
            if(refreshing || chosen() is not {} host)return;
            refreshing=true;
            try{Options(site,reader()?(rules.ReaderByHost[host]?1:0):IndexZoom(rules.ZoomFor(host)));}
            finally{refreshing=false;}
        };
        defaults.SelectedIndexChanged+=(_,_)=>{
            if(refreshing || !supported() || defaults.SelectedIndex<0)return;
            if(reader())rules.ReaderDefault=defaults.SelectedIndex==1;
            else rules.ZoomDefault=WebsiteSettings.ZoomLevels[defaults.SelectedIndex];
            Apply();
        };
        site.SelectedIndexChanged+=(_,_)=>{
            if(refreshing || !supported() || site.SelectedIndex<0 || chosen() is not {} host)return;
            if(reader())rules.ReaderByHost[host]=site.SelectedIndex==1;
            else rules.ZoomByHost[host]=WebsiteSettings.ZoomLevels[site.SelectedIndex];
            Apply();RefreshRows(host);
        };
        categories.SelectedIndex=0;
        ColorWebsitesRows();
    }

    private void ColorWebsitesRows()
    {
        var canvas=SystemInformation.HighContrast?SystemColors.Window:Light?Color.White:Color.FromArgb(29,29,29);
        var pane=SystemInformation.HighContrast?SystemColors.Window:Light?Color.FromArgb(248,248,248):Color.FromArgb(35,35,35);
        void Recolor(Control root)
        {
            foreach(Control control in root.Controls){
                if(control.Tag is "WebsiteCanvas" or "WebsiteCanvasHint") control.BackColor=canvas;
                if(control.Tag is "WebsitePane")control.BackColor=pane;
                if(control is Label or ListBox or CheckBox)
                    control.ForeColor=control.Tag is "WebsiteHint" or "WebsiteCanvasHint"?Subtle:Ink;
                Recolor(control);
            }
        }
        Recolor(_rows);
    }

    private bool CheckWebsitesLayout()
    {
        var rules=_prefs.WebsiteRules??=new();
        var formerReader=rules.ReaderDefault;
        var formerZoom=rules.ZoomDefault;
        var readers=new Dictionary<string,bool>(rules.ReaderByHost,StringComparer.OrdinalIgnoreCase);
        var zooms=new Dictionary<string,int>(rules.ZoomByHost,StringComparer.OrdinalIgnoreCase);
        var formerTheme=_prefs.WindowAppearance;
        try{
            foreach(var category in WebsiteCategories){using var image=LoadWebsiteIcon(category.Name);if(image==null || image.Width!=96 || image.Height!=96)return false;}
            SelectCategory("Websites");
            var root=_rows.Controls.OfType<Panel>().Single();
            var categories=root.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<ListBox>())
                .Single(p=>p.AccessibleName=="Website settings categories");
            var right=root.Controls.OfType<Panel>().Single(p=>p.Controls.OfType<GlassSettingsChoice>().Any());
            var buttons=right.Controls.OfType<Button>().ToArray();
            var add=buttons.Single(b=>b.Text=="Use Current Site");
            var remove=buttons.Single(b=>b.Text=="Remove");
            var site=right.Controls.OfType<GlassSettingsChoice>().Single(c=>c.AccessibleName=="Setting for selected website");
            var defaults=right.Controls.OfType<GlassSettingsChoice>().Single(c=>c.AccessibleName=="Default for other websites");
            var host=WebsiteSettings.HostKey(WebsiteRulesAddress?.Invoke());
            if(host!="example.test" || !add.Enabled || categories.SelectedIndex!=0)return false;

            defaults.SelectedIndex=1; add.PerformClick(); site.SelectedIndex=0;
            bool readerWorked=rules.ReaderDefault && rules.ReaderByHost.TryGetValue(host,out bool read) && !read;
            remove.PerformClick();
            categories.SelectedIndex=3;
            defaults.SelectedIndex=Array.IndexOf(WebsiteSettings.ZoomLevels,110); add.PerformClick();
            site.SelectedIndex=Array.IndexOf(WebsiteSettings.ZoomLevels,150);
            bool zoomWorked=rules.ZoomDefault==110 && rules.ZoomByHost.GetValueOrDefault(host)==150;
            remove.PerformClick();
            bool removed=!rules.ReaderByHost.ContainsKey(host) && !rules.ZoomByHost.ContainsKey(host);
            categories.SelectedIndex=1;
            var blocker=right.Controls.OfType<CheckBox>().Single(c=>c.Text=="Use AdGuard content blocking");
            bool filterSetting=blocker.Visible;
            var previousFilter=blocker.Checked;
            blocker.Checked=!previousFilter;
            filterSetting &= _prefs.AdGuardEnabled==!previousFilter;
            blocker.Checked=previousFilter;
            categories.SelectedIndex=2;
            bool unsupported=!add.Enabled && !remove.Enabled && !defaults.Enabled;
            categories.SelectedIndex=0;

            _prefs.WindowAppearance="Dark";CommitTheme();_rows.PerformLayout();PerformLayout();
            var cli=Environment.GetCommandLineArgs();
            if(cli.Length==3 && cli[1]=="--settings-check"){
                using var screenshot=new Bitmap(Width,Height);
                DrawToBitmap(screenshot,ClientRectangle);
                screenshot.Save(Path.ChangeExtension(cli[2],".websites.png"));
            }
            return readerWorked && zoomWorked && removed && filterSetting && unsupported && WebsiteSettings.Check();
        }finally{
            rules.ReaderDefault=formerReader;rules.ZoomDefault=formerZoom;
            rules.ReaderByHost=readers;rules.ZoomByHost=zooms;
            _prefs.WindowAppearance=formerTheme;
            Apply();
            SelectCategory("General");
        }
    }
}
