using System.Drawing.Drawing2D;

internal sealed partial class PreferencesWindow
{
    private readonly Button _tabsHelp=new GlassSettingsButton { Text="?",AccessibleName="Tabs help",Visible=false,Anchor=AnchorStyles.Bottom|AnchorStyles.Right };

    private void ConfigureTabsFrame()
    {
        int Px(int n)=>LogicalToDeviceUnits(n);
        PaneSize=new Size(Px(834),Px(464));
        _body.Padding=new Padding(0,Px(17),0,0);
        _rows.ColumnStyles[0].Width=Px(365);
        _tabsHelp.SetBounds(PaneSize.Width-Px(48),PaneSize.Height-Px(42),Px(28),Px(28));
    }

    private void TabsCheck(string label,string text,bool value,Action<bool>? update,int top=0)
    {
        // Unavailable native Safari features have truthful, noninteractive status.
        Control control;
        if(update is null) {
            control=new Label { Text=text,AccessibleName=text+" (unavailable)",TextAlign=ContentAlignment.MiddleLeft,
                Width=LogicalToDeviceUnits(385),Padding=new Padding(LogicalToDeviceUnits(21),0,0,0),Tag="TabsMuted" };
            control.Paint+=(_,e)=>{
                int d=LogicalToDeviceUnits(12);
                using var pen=new Pen(SystemInformation.HighContrast?SystemColors.GrayText:Color.Gray);
                e.Graphics.DrawRectangle(pen,1,Math.Max(0,(control.Height-d)/2),d,d);
            };
        } else {
            var check=new CheckBox {Text=text,AccessibleName=text,Checked=value,Width=LogicalToDeviceUnits(382)};
            check.CheckedChanged+=(_,_)=>{ update(check.Checked); Apply(); };
            control=check;
        }
        GeneralRow(label,control,top,19);
        _rows.RowStyles[_rows.RowCount-1].Height=LogicalToDeviceUnits(22+top);
        _rows.GetControlFromPosition(0,_rows.RowCount-1)!.Margin=new Padding(0,LogicalToDeviceUnits(top),LogicalToDeviceUnits(8),0);
    }

    private void AddTabsRows()
    {
        int Px(int n)=>LogicalToDeviceUnits(n);
        GeneralChoice("Open pages in tabs instead of windows:",["Not configurable"],0).Width=Px(147);
        GeneralChoice("Automatically close tabs:",["Manually"],0).Width=Px(147);
        var art=new TabLayoutIllustration(Light) {Width=Px(182),AccessibleName="Tab layout: Separate. Compact is unavailable."};
        GeneralRow("Tab layout:",art,2,67);
        TabsCheck("","Show color in tab bar",_prefs.TintChrome,b=>_prefs.TintChrome=b);
        TabsCheck("","Always show website titles in tabs",false,null);
        TabsCheck("Navigation:","Ctrl-click opens a link in a new tab",false,null,5);
        TabsCheck("","When a new tab or window opens, make it active",false,null);
        TabsCheck("","Use Ctrl+1 through Ctrl+9 to switch tabs",_prefs.NumberShortcuts,b=>_prefs.NumberShortcuts=b);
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
            if(c is TabLayoutIllustration picture){picture.Light=Light;picture.Invalidate();}
            else if(c is Label or CheckBox)
                c.ForeColor=SystemInformation.HighContrast?SystemColors.WindowText:
                    c.Tag is "TabsMuted" or "TabsHint"?(Light?Color.FromArgb(89,89,89):Color.FromArgb(174,174,174)):Ink;
        }
    }

    private void ShowTabsHelp() => ScarfariDialog.Notice(this,
        "Scarfari uses the Separate layout and keeps tabs open until you close them. Compact layout and SafariΓÇÖs link-click options are not available in this preview.\n\nTo keep the tab bar visible with one tab, go to Advanced.",
        "Tabs");

    private bool CheckTabsLayout()
    {
        SelectCategory("Tabs");
        var choices=_rows.Controls.OfType<GlassSettingsChoice>().ToArray();
        if(choices.Length!=2 || choices.Any(c=>c.Enabled) || _rows.Controls.OfType<TabLayoutIllustration>().Count()!=1) return false;
        var checks=_rows.Controls.OfType<CheckBox>().ToArray();
        if(checks.Length!=2 || checks.Any(c=>!c.Enabled) || _rows.RowCount!=12 || !_tabsHelp.Visible)return false;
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

    private sealed class TabLayoutIllustration(bool light):Control
    {
        internal bool Light {get;set;}=light;
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent?.BackColor??SystemColors.Window);
            var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
            int Px(int n)=>LogicalToDeviceUnits(n);
            var ink=SystemInformation.HighContrast?SystemColors.WindowText:Light?Color.FromArgb(34,34,34):Color.FromArgb(235,235,235);
            var muted=SystemInformation.HighContrast?SystemColors.GrayText:Light?Color.FromArgb(90,90,90):Color.FromArgb(173,173,173);
            for(int i=0;i<2;i++){
                var r=new Rectangle(Px(i*94+2),Px(1),Px(74),Px(49));
                using var edge=SafariSearchPopup.Round(r,Px(7));
                using var fill=new SolidBrush(i==0?Color.FromArgb(22,47,64):Color.FromArgb(31,61,77));
                if(SystemInformation.HighContrast)g.FillPath(SystemBrushes.Window,edge);else g.FillPath(fill,edge);
                using(var bar=new SolidBrush(SystemInformation.HighContrast?SystemColors.ControlText:Color.FromArgb(34,40,45)))
                    g.FillRectangle(bar,r.Left+Px(3),r.Top+Px(10),r.Width-Px(6),Px(i==0?26:32));
                using(var pane=new SolidBrush(SystemInformation.HighContrast?SystemColors.Control:Color.FromArgb(17,20,22)))
                    g.FillRectangle(pane,r.Left+Px(3),r.Top+Px(i==0?34:39),r.Width-Px(6),Px(i==0?10:6));
                Color[] dots=[Color.FromArgb(255,95,86),Color.FromArgb(255,190,65),Color.FromArgb(52,199,89)];
                for(int n=0;n<3;n++){
                    using var dot=new SolidBrush(SystemInformation.HighContrast?SystemColors.Highlight:dots[n]);
                    g.FillEllipse(dot,r.Left+Px(7+n*6),r.Top+Px(16),Px(4),Px(4));
                }
                using(var slit=new SolidBrush(SystemInformation.HighContrast?SystemColors.Highlight:Color.FromArgb(110,121,129))){
                    g.FillRectangle(slit,r.Left+Px(30),r.Top+Px(16),Px(29),Px(4));
                    if(i==0)g.FillRectangle(slit,r.Left+Px(7),r.Top+Px(25),Px(41),Px(4));
                }
                using var rim=new Pen(i==0?(SystemInformation.HighContrast?SystemColors.Highlight:Color.FromArgb(10,143,250)):muted,i==0?1.8f:1);
                g.DrawPath(rim,edge);
                TextRenderer.DrawText(g,i==0?"Separate":"Compact",Font,new Rectangle(r.Left, Px(51),r.Width,Px(16)),i==0?ink:muted,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            }
        }
    }
}
