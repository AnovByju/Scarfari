using System.Drawing.Drawing2D;

internal sealed partial class PreferencesWindow
{
    internal Action DefaultBrowserRequested {get;set;}=DefaultBrowserIntegration.OpenSettings;

    private void ConfigureGeneralFrame(bool general)
    {
        int Px(int n)=>LogicalToDeviceUnits(n);
        PaneSize=general?new Size(Px(834),Px(550)):new Size(Px(818),Px(444));
        _nav.Height=Px(general?58:68);
        _nav.Padding=general?new Padding(Px(72),0,Px(72),Px(8)):new Padding(Px(17),3,Px(17),4);
        _title.Height=Px(general?31:34);
        _status.Height=Px(general?19:33);
        _body.Padding=general?new Padding(0,Px(14),0,0):new Padding(Px(26),Px(20),Px(26),Px(10));
        _rows.Padding=general?Padding.Empty:new Padding(Px(12),4,Px(12),4);
        _rows.ColumnStyles[0].SizeType=_rows.ColumnStyles[1].SizeType=general?SizeType.Absolute:SizeType.Percent;
        _rows.ColumnStyles[0].Width=general?Px(355):42;
        _rows.ColumnStyles[1].Width=general?Px(304):58;
        CommitTheme();
    }

    private void GeneralRow(string title,Control control,int top=0,int height=24)
    {
        int Px(int n)=>LogicalToDeviceUnits(n);
        int row=_rows.RowCount++;
        _rows.RowStyles.Add(new RowStyle(SizeType.Absolute,Px(height+top+9)));
        var label=new Label { Text=title,TextAlign=ContentAlignment.MiddleRight,Dock=DockStyle.Fill,Margin=new Padding(0,Px(top),Px(8),Px(9)) };
        control.Height=Px(height);
        control.Anchor=AnchorStyles.Top|AnchorStyles.Left;
        control.Margin=new Padding(Px(2),Px(top),0,0);
        if(control.Width<2)control.Width=Px(300);
        _rows.Controls.Add(label,0,row); _rows.Controls.Add(control,1,row);
    }

    private GlassSettingsChoice GeneralChoice(string title,string[] labels,int index,Action<int>? update=null,int top=0)
    {
        var c=new GlassSettingsChoice { Compact=true, Width=LogicalToDeviceUnits(300), BackColor=Field, ForeColor=Ink, AccessibleName=title.TrimEnd(':') };
        c.Items.AddRange(labels);
        c.SelectedIndex=index;
        c.Enabled=update is not null;
        c.SelectedIndexChanged+=(_,_)=>{if(c.SelectedIndex>=0 && update is not null){update(c.SelectedIndex);Apply();}};
        GeneralRow(title,c,top);
        return c;
    }

    private void AddGeneralRows()
    {
        int Px(int n)=>LogicalToDeviceUnits(n);
        GeneralChoice("Scarfari opens with:",["A new window"],0);
        GeneralChoice("New windows open with:",["Start Page","Homepage"],_prefs.HomepageOnLaunch?1:0,i=>_prefs.HomepageOnLaunch=i==1);
        GeneralChoice("New tabs open with:",["Start Page","Homepage"],_prefs.HomepageInTabs?1:0,i=>_prefs.HomepageInTabs=i==1);
        var home=new TextBox { BorderStyle=BorderStyle.FixedSingle,BackColor=Light?Color.White:Color.FromArgb(48,48,48),
            ForeColor=Ink,Text=_prefs.Homepage,PlaceholderText="https://example.com",AccessibleName="Homepage",Width=Px(300) };
        void SaveHome(){
            string raw=home.Text.Trim();
            string? checkedUrl=BrowserPreferences.ValidateHomepage(raw);
            if(raw.Length>0 && checkedUrl is null){_status.Text="Enter a full http:// or https:// address.";return;}
            if(_prefs.Homepage!=(checkedUrl??"")){_prefs.Homepage=checkedUrl??"";Apply();}
            else _status.Text="";
        }
        home.Validated+=(_,_)=>SaveHome();
        home.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){ e.SuppressKeyPress=true; SaveHome(); }};
        GeneralRow("Homepage:",home);
        var use=ActionButton("Set to Current Page",()=> { home.Text=_currentAddress(); SaveHome(); });
        use.Width=Px(145);
        use.Enabled=BrowserPreferences.ValidateHomepage(_currentAddress()) is not null;
        GeneralRow("",use);
        GeneralChoice("Remove history items:",["When Scarfari closes"],0,top:14);
        GeneralChoice("Start Page Favorites:",["Favorites"],0);
        GeneralChoice("File download location:",["Ask for each download"],0,top:14);
        GeneralChoice("Remove download list items:",["When Scarfari closes"],0);
        var autoOpen=new Label { Text="Open safe files after downloading (off)",Width=Px(300),
            Padding=new Padding(Px(20),0,0,0),TextAlign=ContentAlignment.MiddleLeft,AccessibleName="Open safe files after downloading: unavailable" };
        autoOpen.Paint+=(_,e)=>{
            var square=new Rectangle(1,(autoOpen.Height-Px(13))/2,Px(13),Px(13));
            using var pen=new Pen(SystemInformation.HighContrast?SystemColors.GrayText:Light?Color.DimGray:Color.Gray);
            e.Graphics.DrawRectangle(pen,square);
        };
        GeneralRow("",autoOpen,0,21);
        GeneralRow("",new Label { Text="Scarfari never auto-opens downloaded files.", ForeColor=Subtle,Width=Px(306),AutoEllipsis=true },0,20);
        var defaultBrowser=ActionButton("Make Default Browser",()=>{
            try{DefaultBrowserRequested();}
            catch(Exception e) when(e is System.ComponentModel.Win32Exception or InvalidOperationException){
                _status.Text="Windows Default apps could not be opened.";
            }
        });
        defaultBrowser.Width=Px(210);
        defaultBrowser.Tag="DefaultBrowser";
        GeneralRow("Default browser:",defaultBrowser,top:8,height:27);
        ColorGeneralRows();
    }

    private void ColorGeneralRows()
    {
        var quiet=SystemInformation.HighContrast?SystemColors.WindowText:
            Light?Color.FromArgb(87,87,87):Color.FromArgb(174,174,174);
        foreach(var c in _rows.Controls.OfType<TextBox>()){
            c.BackColor=SystemInformation.HighContrast?SystemColors.Window:
                Light?Color.White:Color.FromArgb(45,45,45);
            c.ForeColor=Ink;
        }
        foreach(var c in _rows.Controls.OfType<Label>()){
            c.ForeColor=c.Text.StartsWith("Scarfari never",StringComparison.Ordinal) ||
                c.Text.StartsWith("Open safe files",StringComparison.Ordinal)?quiet:Ink;
        }
    }

    private bool CheckGeneralLayout()
    {
        var choices=_rows.Controls.OfType<GlassSettingsChoice>().ToArray();
        string former=_prefs.WindowAppearance;
        _prefs.WindowAppearance="Dark";
        CommitTheme();
        using var capture=new Bitmap(Width,Height);
        DrawToBitmap(capture,ClientRectangle);
        var cli=Environment.GetCommandLineArgs();
        if(cli.Length==3 && cli[1]=="--settings-check")
            capture.Save(Path.ChangeExtension(cli[2],".general.png"));
        _prefs.WindowAppearance=former;
        CommitTheme();
        return choices.Length==7 && choices.All(c=>c.Width==LogicalToDeviceUnits(300) && c.Left==choices[0].Left) &&
            choices[1].Enabled && choices[2].Enabled && !choices[3].Enabled && !choices[5].Enabled &&
            _rows.Controls.OfType<TextBox>().Single().Left==choices[0].Left;
    }
}
