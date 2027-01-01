using System.Drawing.Drawing2D;

internal sealed partial class PreferencesWindow
{
    private readonly Button _tabsHelp=new GlassSettingsButton { Text="?",AccessibleName="Tabs help",Visible=false,Anchor=AnchorStyles.Bottom|AnchorStyles.Right };

    private void ConfigureTabsFrame()
    {
        int Px(int n)=>LogicalToDeviceUnits(n);
        PaneSize=new Size(Px(834),Px(309));
        _body.Padding=new Padding(0,Px(17),0,0);
        _rows.ColumnStyles[0].Width=Px(365);
        _tabsHelp.SetBounds(PaneSize.Width-Px(48),PaneSize.Height-Px(42),Px(28),Px(28));
    }

    private void TabsCheck(string label,string text,bool value,Action<bool> update,int top=0)
    {
        var control=new CheckBox {Text=text,AccessibleName=text,Checked=value,Width=LogicalToDeviceUnits(382)};
        control.CheckedChanged+=(_,_)=>{ update(control.Checked); Apply(); };
        GeneralRow(label,control,top,19);
        _rows.RowStyles[_rows.RowCount-1].Height=LogicalToDeviceUnits(22+top);
        _rows.GetControlFromPosition(0,_rows.RowCount-1)!.Margin=new Padding(0,LogicalToDeviceUnits(top),LogicalToDeviceUnits(8),0);
    }

    private void AddTabsRows()
    {
        TabsCheck("","Show color in tab bar",_prefs.TintChrome,b=>_prefs.TintChrome=b);
        TabsCheck("Navigation:","Use Ctrl+1 through Ctrl+9 to switch tabs",_prefs.NumberShortcuts,b=>_prefs.NumberShortcuts=b);
        TabsShortcut("Idle tabs:","Eligible tabs sleep after 15 minutes.");
        TabsShortcut("Ctrl+T:","Opens a new tab.");
        TabsShortcut("Ctrl+N:","Opens a new window.");
        TabsShortcut("Ctrl+Shift+T:","Reopens the last closed tab.");
        TabsShortcut("Ctrl+Tab:","Switches to the next tab.");
        ColorTabsRows();
    }

    private void TabsShortcut(string keys,string detail)
    {
        var label=new Label {Text=detail,Tag="TabsHint",Width=LogicalToDeviceUnits(345),TextAlign=ContentAlignment.MiddleLeft};
        GeneralRow(keys,label,0,17);
        _rows.RowStyles[_rows.RowCount-1].Height=LogicalToDeviceUnits(17);
        _rows.GetControlFromPosition(0,_rows.RowCount-1)!.Margin=new Padding(0,0,LogicalToDeviceUnits(8),0);
    }

    private void ColorTabsRows()
    {
        foreach(Control c in _rows.Controls){
            if(c is Label or CheckBox)
                c.ForeColor=SystemInformation.HighContrast?SystemColors.WindowText:
                    c.Tag is "TabsHint"?(Light?Color.FromArgb(89,89,89):Color.FromArgb(174,174,174)):Ink;
        }
    }

    private void ShowTabsHelp() => ScarfariDialog.Notice(this,
        "Idle background pages can sleep after 15 minutes. Selecting a sleeping tab reloads it and restores its scroll position.\n\nTo keep the tab bar visible with one tab, go to Advanced.",
        "Tabs");

    private bool CheckTabsLayout()
    {
        SelectCategory("Tabs");
        var checks=_rows.Controls.OfType<CheckBox>().ToArray();
        if(checks.Length!=2 || checks.Any(c=>!c.Enabled) || _rows.RowCount!=7 || !_tabsHelp.Visible)return false;
        bool tint=_prefs.TintChrome,number=_prefs.NumberShortcuts;
        checks[0].Checked=!tint; checks[1].Checked=!number;
        bool working=_prefs.TintChrome!=tint && _prefs.NumberShortcuts!=number;
        checks[0].Checked=tint;checks[1].Checked=number;
        string former=_prefs.WindowAppearance;
        try{
            _prefs.WindowAppearance="Dark";CommitTheme();
            using var frame=new Bitmap(Width,Height);DrawToBitmap(frame,ClientRectangle);
            var cli=Environment.GetCommandLineArgs();
            if(cli.Length==3 && cli[1]=="--settings-check")frame.Save(Path.ChangeExtension(cli[2],".tabs.png"));
        } finally {_prefs.WindowAppearance=former;CommitTheme();}
        return working;
    }

}
