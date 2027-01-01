internal sealed partial class PreferencesWindow
{
    [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<BrowserProfile,string?>? OpenBrowserProfile {get;set;}

    private void ConfigureProfilesFrame()
    {
        int Px(int n)=>LogicalToDeviceUnits(n);
        PaneSize=new Size(Px(834),Px(481));
        _body.Padding=new Padding(Px(18),Px(16),Px(18),0);
        _rows.ColumnStyles[0].Width=Px(210);
        _rows.ColumnStyles[1].Width=Px(588);
    }

    private void AddProfilesRows()
    {
        int Px(int n)=>LogicalToDeviceUnits(n);
        Color canvas=SystemInformation.HighContrast?SystemColors.Window:(Light?Color.White:Color.FromArgb(29,29,29));
        Color pane=SystemInformation.HighContrast?SystemColors.Window:(Light?Color.FromArgb(246,246,246):Color.FromArgb(35,35,35));
        var root=new Panel{Width=Px(796),Height=Px(350),Margin=Padding.Empty,Anchor=AnchorStyles.Top|AnchorStyles.Left,BackColor=canvas};
        _rows.RowCount=1;_rows.RowStyles.Add(new RowStyle(SizeType.Absolute,Px(350)));
        _rows.Controls.Add(root,0,0);_rows.SetColumnSpan(root,2);
        IReadOnlyList<BrowserProfile> profiles=[ScarfariProfiles.Personal];
        bool fixture=Environment.GetCommandLineArgs().Skip(1).FirstOrDefault()=="--settings-check";
        try{if(!fixture)profiles=ScarfariProfiles.List();}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException){
            _status.Text="Scarfari couldn't read the profiles list.";
            return;
        }
        void Fail(string message)=>_status.Text=message;
        void RefreshProfiles()=>SelectCategory("Profiles");
        void AddProfile(){
            if(fixture)return;
            if(EditProfile(null) is not null)RefreshProfiles();
        }
        void Open(BrowserProfile profile){
            var result=OpenBrowserProfile?.Invoke(profile);
            if(result is not null)Fail(result);
        }

        if(profiles.Count==1){
            using var previewFont=new Font("Segoe MDL2 Assets",20);
            var images=new Label {Location=new Point(Px(228),Px(11)),Size=new Size(Px(340),Px(46)),
                Text=ScarfariProfiles.Symbols[0]+"    "+ScarfariProfiles.Symbols[1]+"    "+ScarfariProfiles.Symbols[3],
                Font=(Font)previewFont.Clone(),ForeColor=Subtle,TextAlign=ContentAlignment.MiddleCenter};
            images.Disposed+=(_,_)=>images.Font.Dispose();
            var intro=new Label{Location=new Point(Px(145),Px(74)),Size=new Size(Px(506),Px(134)),ForeColor=Subtle,
                Text="Keep personal, work, and school browsing separate.\n\nEach Scarfari profile has its own cookies, website data, bookmarks, tab history, and saved windows.\n\nPersonal keeps your existing Scarfari data. Create another profile to open a separate browsing window."};
            var begin=ActionButton("Start Using Profiles",AddProfile);
            begin.SetBounds(Px(298),Px(229),Px(200),Px(31));
            var help=ActionButton("?",()=>ShowProfilesHelp());help.SetBounds(Px(755),Px(305),Px(26),Px(28));
            help.AccessibleName="Profiles help";
            root.Controls.AddRange([images,intro,begin,help]);
            return;
        }

        var description=new Label{Text="Keep browsing data separate for work, school, or personal use. Open a profile in its own Scarfari window.",
            Location=new Point(Px(3),Px(0)),Size=new Size(Px(782),Px(42)),ForeColor=Subtle};
        var list=new ListBox{AccessibleName="Browser profiles",Location=new Point(Px(2),Px(48)),Size=new Size(Px(203),Px(266)),
            IntegralHeight=false,BackColor=canvas,ForeColor=Ink,BorderStyle=BorderStyle.FixedSingle,DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=Px(29)};
        var iconFont=new Font("Segoe MDL2 Assets",9f);
        list.Disposed+=(_,_)=>iconFont.Dispose();
        list.Items.AddRange(profiles.Select(p=>(object)p.Name).ToArray());
        list.DrawItem+=(_,e)=>{
            if(e.Index<0 || e.Index>=profiles.Count)return;
            var p=profiles[e.Index];
            bool selected=(e.State&DrawItemState.Selected)!=0;
            using var bg=new SolidBrush(selected?SystemInformation.HighContrast?SystemColors.Highlight:
                Light?Color.FromArgb(227,233,243):Color.FromArgb(61,61,65):canvas);
            e.Graphics.FillRectangle(bg,e.Bounds);
            var ink=selected&&SystemInformation.HighContrast?SystemColors.HighlightText:Ink;
            var circle=new Rectangle(e.Bounds.Left+Px(6),e.Bounds.Top+Px(5),Px(19),Px(19));
            using(var fill=new SolidBrush(SystemInformation.HighContrast?SystemColors.Highlight:ScarfariProfiles.Colors[p.Color]))e.Graphics.FillEllipse(fill,circle);
            TextRenderer.DrawText(e.Graphics,ScarfariProfiles.Symbols[p.Symbol],iconFont,circle,
                SystemInformation.HighContrast?SystemColors.HighlightText:Color.FromArgb(30,31,34),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
            var name=p.Id.Length==0?"Personal (Default)":p.Name;
            TextRenderer.DrawText(e.Graphics,name,Font,new Rectangle(e.Bounds.Left+Px(32),e.Bounds.Top,e.Bounds.Width-Px(34),e.Bounds.Height),ink,
                TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            e.DrawFocusRectangle();
        };
        BrowserProfile Pick()=>profiles[Math.Max(0,list.SelectedIndex)];
        var detail=new Panel{Location=new Point(Px(223),Px(48)),Size=new Size(Px(571),Px(266)),BackColor=pane,BorderStyle=BorderStyle.FixedSingle};
        var content=new Panel{Location=new Point(0,Px(13)),Size=new Size(Px(566),Px(241)),BackColor=pane};
        detail.Controls.Add(content);
        var add=ActionButton("+",AddProfile);
        var remove=ActionButton("−",()=>{
            var chosen=Pick();
            if(chosen.Id.Length==0 || chosen.Id==ScarfariProfiles.Current.Id || !ConfirmProfileArchive(chosen))return;
            try{ScarfariProfiles.Archive(chosen.Id);RefreshProfiles();}
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Text.Json.JsonException){
                Fail("Close that profile’s windows before archiving it.");
            }
        });
        add.AccessibleName="Add profile";remove.AccessibleName="Archive profile";
        add.SetBounds(Px(2),Px(319),Px(29),Px(27));remove.SetBounds(Px(33),Px(319),Px(29),Px(27));
        var launch=ActionButton("Open Profile Window",()=>Open(Pick()));launch.SetBounds(Px(608),Px(319),Px(153),Px(28));
        var helpBottom=ActionButton("?",ShowProfilesHelp);helpBottom.SetBounds(Px(768),Px(319),Px(26),Px(28));helpBottom.AccessibleName="Profiles help";
        root.Controls.AddRange([description,list,detail,add,remove,launch,helpBottom]);
        launch.Enabled=OpenBrowserProfile is not null;
        list.DoubleClick+=(_,_)=>{if(OpenBrowserProfile is not null)Open(Pick());};
        list.SelectedIndexChanged+=(_,_)=>ShowDetail();

        void ShowDetail(){
            while(content.Controls.Count>0)content.Controls[0].Dispose();
            var p=Pick();
            remove.Enabled=p.Id.Length!=0 && p.Id!=ScarfariProfiles.Current.Id;
            void L(string text,int y)=>content.Controls.Add(new Label{Text=text,Location=new Point(Px(16),Px(y)),
                Size=new Size(Px(221),Px(26)),TextAlign=ContentAlignment.MiddleRight});
            void V(string text,int y)=>content.Controls.Add(new Label{Text=text,Location=new Point(Px(246),Px(y)),Size=new Size(Px(299),Px(26)),
                TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false,AutoEllipsis=true});
            L("Name:",2);V(p.Name,2);
            L("Symbol:",30);var image=new Label{Text=ScarfariProfiles.Symbols[p.Symbol],Location=new Point(Px(245),Px(30)),Size=new Size(Px(32),Px(24)),
                ForeColor=ScarfariProfiles.Colors[p.Color],Font=new Font("Segoe MDL2 Assets",12),AccessibleName=ScarfariProfiles.SymbolLabels[p.Symbol]};
            image.Disposed+=(_,_)=>image.Font.Dispose();content.Controls.Add(image);
            L("Color:",58);V(ScarfariProfiles.ColorLabels[p.Color],58);
            bool active=p.Id==ScarfariProfiles.Current.Id;
            L("Favorites:",86);
            if(active){
                var favorites=new GlassSettingsChoice{Compact=true,AccessibleName="Start Page Favorites",Location=new Point(Px(245),Px(86)),
                    Width=Px(232),BackColor=Field,ForeColor=Ink};
                favorites.Items.AddRange(["Start Page Favorites","Bookmarks in this profile"]);
                favorites.SelectedIndex=_prefs.ProfileBookmarksAsFavorites?1:0;
                favorites.SelectedIndexChanged+=(_,_)=>{_prefs.ProfileBookmarksAsFavorites=favorites.SelectedIndex==1;Apply();};
                content.Controls.Add(favorites);
            }else V("Open this profile to edit",86);
            void StartupChoice(string caption,int y,bool homepage,Action<bool> save){
                L(caption,y);
                if(!active){V("Open this profile to edit",y);return;}
                var combo=new GlassSettingsChoice{Compact=true,AccessibleName=caption.TrimEnd(':'),Location=new Point(Px(245),Px(y)),
                    Width=Px(232),BackColor=Field,ForeColor=Ink};
                combo.Items.AddRange(["Start Page","Homepage"]);combo.SelectedIndex=homepage?1:0;
                combo.SelectedIndexChanged+=(_,_)=>{save(combo.SelectedIndex==1);Apply();};
                content.Controls.Add(combo);
            }
            StartupChoice("New windows open with:",114,_prefs.HomepageOnLaunch,b=>_prefs.HomepageOnLaunch=b);
            StartupChoice("New tabs open with:",142,_prefs.HomepageInTabs,b=>_prefs.HomepageInTabs=b);
            if(p.Id.Length!=0){
                var edit=ActionButton("Edit Profile...",()=>{if(EditProfile(p) is not null)RefreshProfiles();});
                edit.SetBounds(Px(245),Px(176),Px(125),Px(28));content.Controls.Add(edit);
            }
        }
        list.SelectedIndex=Math.Max(0,profiles.ToList().FindIndex(p=>p.Id==ScarfariProfiles.Current.Id));
    }

    private void ShowProfilesHelp()=>ScarfariDialog.Notice(this,
        "Each profile opens its own Scarfari window and website data store. Private tabs remain temporary. Start Page can show built-in Favorites or bookmarks in this profile. Private tabs always show built-in Favorites. Use General to set a homepage in each profile. Archiving hides a profile without deleting its files.","Profiles");

    private BrowserProfile? EditProfile(BrowserProfile? existing)
    {
        using var dialog=new Form{Text=existing is null?"Create Profile":"Edit Profile",ClientSize=new Size(438,238),
            StartPosition=FormStartPosition.CenterParent,BackColor=BackColor,ForeColor=Ink,Font=Font};
        var name=new TextBox{Text=existing?.Name??"",Location=new Point(125,16),Width=282,MaxLength=32,BackColor=Field,ForeColor=Ink,
            AccessibleName="Profile name"};
        var symbols=new FlowLayoutPanel{Location=new Point(124,49),Size=new Size(294,41),WrapContents=false};
        int symbol=existing?.Symbol??0,color=existing?.Color??0;
        var icon=new Font("Segoe MDL2 Assets",12);
        dialog.Disposed+=(_,_)=>icon.Dispose();
        var symbolButtons=new List<RadioButton>();
        for(int i=0;i<ScarfariProfiles.Symbols.Length;i++){
            int index=i;
            var item=new RadioButton {Text=ScarfariProfiles.Symbols[i],AccessibleName=ScarfariProfiles.SymbolLabels[i],
                ForeColor=Ink,Font=icon,Appearance=Appearance.Button,FlatStyle=FlatStyle.Flat,
                TextAlign=ContentAlignment.MiddleCenter,Size=new Size(37,32),Checked=i==symbol,BackColor=Field};
            item.CheckedChanged+=(_,_)=>{if(item.Checked)symbol=index;item.BackColor=item.Checked?LiquidMaterial.SelectionSolid(Light):Field;};
            symbolButtons.Add(item);symbols.Controls.Add(item);
        }
        symbolButtons[symbol].BackColor=LiquidMaterial.SelectionSolid(Light);
        var palette=new GlassSettingsChoice{Compact=true,AccessibleName="Profile color",Location=new Point(125,96),Width=282,ForeColor=Ink,BackColor=Field};
        palette.Items.AddRange(ScarfariProfiles.ColorLabels);palette.SelectedIndex=color;
        palette.SelectedIndexChanged+=(_,_)=>{if(palette.SelectedIndex>=0)color=palette.SelectedIndex;};
        var status=new Label {Text="Profiles use separate bookmarks and website data.\nChoose Start Page favorites after opening the profile.",
            Location=new Point(125,129),Size=new Size(282,48),ForeColor=Subtle};
        var save=ActionButton(existing is null?"Create Profile":"Save",()=>{});
        save.SetBounds(288,193,119,30);
        var cancel=ActionButton("Cancel",()=>dialog.DialogResult=DialogResult.Cancel);cancel.SetBounds(199,193,79,30);
        BrowserProfile? result=null;
        save.Enabled=ScarfariProfiles.CleanName(name.Text) is not null;
        name.TextChanged+=(_,_)=>save.Enabled=ScarfariProfiles.CleanName(name.Text) is not null;
        save.Click+=(_,_)=>{
            try {
                result=ScarfariProfiles.Save(existing?.Id,name.Text,symbol,color);
                dialog.DialogResult=DialogResult.OK;
            }catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidOperationException or System.Text.Json.JsonException){
                status.Text=e is InvalidOperationException?e.Message:"Scarfari couldn't save the profile.";
            }
        };
        Label Caption(string text,int y)=>new(){Text=text,Location=new Point(12,y),Size=new Size(105,27),TextAlign=ContentAlignment.MiddleRight};
        dialog.Controls.AddRange([Caption("Name:",14),name,Caption("Symbol:",48),symbols,Caption("Color:",94),palette,status,save,cancel]);
        dialog.AcceptButton=save;dialog.CancelButton=cancel;
        ScarfariDialog.Attach(dialog);
        dialog.Shown+=(_,_)=>name.Focus();
        return dialog.ShowDialog(this)==DialogResult.OK?result:null;
    }

    private bool ConfirmProfileArchive(BrowserProfile profile)
    {
        using var prompt=new Form{Text="Archive Profile?",ClientSize=new Size(424,127),StartPosition=FormStartPosition.CenterParent,
            BackColor=BackColor,ForeColor=Ink,Font=Font};
        var note=new Label{Text=$"Archive the profile named {profile.Name}? Its browsing files will be kept.",
            Location=new Point(17,15),Size=new Size(390,56),UseMnemonic=false};
        var no=ActionButton("Cancel",()=>prompt.DialogResult=DialogResult.Cancel);no.SetBounds(211,79,90,30);
        var yes=ActionButton("Archive",()=>prompt.DialogResult=DialogResult.OK);yes.SetBounds(310,79,97,30);
        prompt.Controls.AddRange([note,no,yes]);prompt.CancelButton=no;prompt.AcceptButton=no;
        ScarfariDialog.Attach(prompt);
        return prompt.ShowDialog(this)==DialogResult.OK;
    }
}
