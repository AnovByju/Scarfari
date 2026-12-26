using System.Drawing.Drawing2D;

internal sealed partial class PreferencesWindow : Form
{
    private bool Light => _prefs.SettingsLight;
    private Color Ink => SystemInformation.HighContrast ? SystemColors.WindowText : ThemeCrossfade.SettingsInk(Light);
    private Color Subtle => SystemInformation.HighContrast ? SystemColors.GrayText : Light ? Color.FromArgb(75,86,102) : Color.FromArgb(174,185,205);
    private Color Field => SystemInformation.HighContrast ? SystemColors.Window : Light ? Color.White : Color.FromArgb(48,54,66);
    private Color Blue => LiquidMaterial.AccentInk(Light);
    private readonly System.Windows.Forms.Timer _tintSave=new() { Interval=180 };
    private static readonly (string Name,string Icon)[] Categories = [
        ("General","\uE713"),("Tabs","\uE8A7"),("Search","\uE721"),
        ("Security","\uE72E"),("Privacy","\uE83D"),("Websites","\uE774"),("Profiles","\uE77B"),
        ("Appearance","\uE790"),("Advanced","\uE9E9")
    ];
    private readonly BrowserPreferences _prefs;
    private readonly Action _changed;
    private readonly Func<string> _currentAddress;
    private readonly Action _openAppearance;
    private readonly TableLayoutPanel _nav=new() { ColumnCount=Categories.Length, RowCount=1, Dock=DockStyle.Top, Height=68, Padding=new(17,3,17,4) };
    private readonly List<Button> _buttons=[];
    private readonly Label _title=new() { Dock=DockStyle.Top,Height=34,TextAlign=ContentAlignment.MiddleCenter };
    private readonly Label _status=new() { Dock=DockStyle.Bottom,Height=33,TextAlign=ContentAlignment.MiddleCenter };
    private readonly Panel _body=new() { Dock=DockStyle.Fill,AutoScroll=true,Padding=new(26,20,26,10) };
    private readonly TableLayoutPanel _rows=new() {
        Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=2,Padding=new(12,4,12,4)
    };
    internal string Category {get;private set;}="General";

    internal PreferencesWindow(BrowserPreferences prefs,Action changed,Func<string> currentAddress,Action openAppearance)
    {
        _prefs=prefs; _changed=changed; _currentAddress=currentAddress; _openAppearance=openAppearance;
        Text="Scarfari Settings";
        AccessibleName=Text;
        AutoScaleMode=AutoScaleMode.Dpi;
        Font=new Font("Segoe UI",10);
        RefreshTheme();
        _tintSave.Tick+=(_,_)=>CommitTint();
        FormClosing+=(_,_)=>CommitTint();
        DoubleBuffered=true;
        ClientSize=new Size(818,444);
        FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.CenterParent;
        ShowInTaskbar=false;
        KeyPreview=true;
        KeyDown+=(_,e)=>{ if(e.KeyCode==Keys.Escape){ e.Handled=true; Close(); } };
        _title.Font=new Font("Segoe UI Semibold",10);
        _status.Font=new Font("Segoe UI",9);
        _status.ForeColor=Subtle;
        _title.MouseDown+=(_,e)=>{
            if(e.Button!=MouseButtons.Left) return;
            ReleaseCapture();
            SendMessage(Handle,0xA1,new(2),IntPtr.Zero);
        };
        _rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,42));
        _rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,58));
        _body.Controls.Add(_rows);
        Controls.AddRange([_body,_status,_nav,_title,_tabsHelp,_searchHelp]);
        _tabsHelp.Click+=(_,_)=>ShowTabsHelp();
        _tabsHelp.BringToFront();
        _searchHelp.Click+=(_,_)=>ShowSearchHelp();
        _searchHelp.BringToFront();
        ScarfariDialog.Lights(this,_title,"Close Settings");
        for(int i=0;i<Categories.Length;i++) {
            var item=Categories[i];
            _nav.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/Categories.Length));
            var tile=new CategoryButton(item.Name,item.Icon) { Dock=DockStyle.Fill, Margin=new(2) };
            tile.Click+=(_,_)=>OpenSettingsTab(item.Name);
            _buttons.Add(tile); _nav.Controls.Add(tile,i,0);
        }
        Resize+=(_,_)=>UpdateRegion();
        SelectCategory("General");
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint SendMessage(nint hwnd,int msg,nint w,nint l);
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); RefreshTheme(); UpdateRegion(); }
    private bool? _paintedLight;
    private void RefreshTheme()
    {
        bool light=Light;
        bool change=_paintedLight is bool former && former!=light;
        _paintedLight=light;
        ThemeCrossfade.Change(change,CommitTheme,this);
    }
    private void CommitTheme()
    {
        ForeColor=Ink;
                BackColor=SystemInformation.HighContrast ? SystemColors.Window : (Category is "General" or "Tabs" or "Search" or "Security" or "Privacy" or "Websites" or "Profiles" or "Appearance" or "Advanced") ? (Light?Color.FromArgb(244,244,244):Color.FromArgb(29,29,29)) : ThemeCrossfade.SettingsCanvas(Light);
        _title.BackColor=_nav.BackColor=(Category is "General" or "Tabs" or "Search" or "Security" or "Privacy" or "Websites" or "Profiles" or "Appearance" or "Advanced") ? BackColor : SystemInformation.HighContrast?SystemColors.Window:ThemeCrossfade.SettingsHeader(Light);
        _status.ForeColor=Subtle;
        foreach(var combo in _rows.Controls.OfType<ComboBox>()){combo.BackColor=Field;combo.ForeColor=Ink;}
        if(Category=="General") ColorGeneralRows();
        if(Category=="Tabs") ColorTabsRows();
        if(Category=="Search") ColorSearchRows();
        if(Category=="Security") ColorSecurityRows();
        if(Category=="Privacy") ColorPrivacyRows();
        if(Category=="Websites") ColorWebsitesRows();
        if(Category=="Appearance") ColorAppearanceRows();
        if(Category=="Advanced") ColorAdvancedRows();
        if(IsHandleCreated) WindowChrome.SetDarkBorder(Handle,!Light);
        Invalidate(true);
    }
    private void CommitTint()
    {
        if(!_tintSave.Enabled) return;
        _tintSave.Stop();
        Apply();
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing) _tintSave.Dispose();
        base.Dispose(disposing);
    }
    private void UpdateRegion()
    {
        if(ClientSize.Width<2 || ClientSize.Height<2) return;
        var old=Region;
        if(SystemInformation.HighContrast || !_prefs.RoundedCorners) Region=null;
        else { using var path=Shape(new RectangleF(0,0,ClientSize.Width,ClientSize.Height),LogicalToDeviceUnits(13)); Region=new Region(path); }
        old?.Dispose();
    }
    private static GraphicsPath Shape(RectangleF r,int radius)
    {
        var path=new GraphicsPath();
        float d=Math.Max(1,Math.Min(radius*2,Math.Min(r.Width,r.Height)));
        path.AddArc(r.Left,r.Top,d,d,180,90);path.AddArc(r.Right-d,r.Top,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
        path.CloseFigure(); return path;
    }

    internal void ClickAppearanceControlsForCheck(){SelectCategory("Appearance");_rows.Controls.OfType<Button>().Single().PerformClick();}
    internal void RefreshAppearanceControls(){RefreshTheme();if(Category=="Appearance") SelectCategory(Category);}
    private static readonly bool SettingsFixture=Environment.GetCommandLineArgs().Skip(1).FirstOrDefault()=="--settings-check";
    // Lay out the incoming pane at its final size without moving the native window.
    private Size? _layoutSize;
    private Size PaneSize {
        get=>_layoutSize ?? ClientSize;
        set { if(_layoutSize.HasValue)_layoutSize=value; else ClientSize=value; }
    }
    public override Rectangle DisplayRectangle=>_layoutSize is Size size
        ? new Rectangle(Point.Empty,size) : base.DisplayRectangle;

    private void OpenSettingsTab(string page)
    {
        if(SettingsFixture){SelectCategory(page);return;}
        if(page==Category && ThemeCrossfade.PaneActive(_body))return;
        if(page==Category){SelectCategory(page);return;}
        ThemeCrossfade.ChangeSettingsPane(this,_body,()=>{
            _layoutSize=ClientSize;
            try {
                SelectCategory(page);
                PerformLayout();_body.PerformLayout();_rows.PerformLayout();
                return PaneSize;
            } finally { _layoutSize=null; }
        });
    }
    internal void SelectCategory(string page)
    {
        CommitTint();
        Category=page; _title.Text=page; _status.Text="";
        ConfigureGeneralFrame(page is "General" or "Tabs" or "Search" or "Security" or "Privacy" or "Websites" or "Profiles" or "Appearance" or "Advanced");
        if(page=="Tabs") ConfigureTabsFrame();
        _tabsHelp.Visible=page=="Tabs";
        if(page=="Search") ConfigureSearchFrame();
        if(page=="Security") ConfigureSecurityFrame();
        if(page=="Websites") ConfigureWebsitesFrame();
        ConfigurePrivacyFrame(page=="Privacy");
        if(page=="Profiles") ConfigureProfilesFrame();
        if(page=="Appearance") ConfigureAppearanceFrame();
        if(page=="Advanced") ConfigureAdvancedFrame();
        _searchHelp.Visible=page=="Search";
        foreach(var button in _buttons) button.Invalidate();
        _rows.SuspendLayout();
        try {
            while(_rows.Controls.Count>0) _rows.Controls[0].Dispose();
            _rows.RowStyles.Clear(); _rows.RowCount=0;
            switch(page) {
                case "General": AddGeneralRows(); break;
                case "Appearance": AddAppearanceRows(); break;
                case "Tabs": AddTabsRows(); break;
                case "Search": AddSearchRows(); break;
                case "Privacy": AddPrivacyRows(); break;
                case "Security": AddSecurityRows(); break;
                case "Websites": AddWebsitesRows(); break;
                case "Advanced": AddAdvancedRows(); break;
                case "Profiles": AddProfilesRows(); break;
            }
        } finally { _rows.ResumeLayout(true); _body.AutoScrollPosition=Point.Empty; }
    }

    private void ReviewCrashReport()
    {
        var report=CrashDiagnostics.Latest();
        if(report is null) { _status.Text="No local crash report found."; return; }
        using var dialog=new Form {
            Text="Local Crash Report", StartPosition=FormStartPosition.CenterParent,
            ClientSize=new Size(560,330), MinimizeBox=false, MaximizeBox=false, ShowInTaskbar=false,
            BackColor=BackColor, ForeColor=ForeColor, Padding=new Padding(12)
        };
        using var close=new GlassSettingsButton { Text="Close", Dock=DockStyle.Bottom, Height=33, DialogResult=DialogResult.Cancel };
        var view=new TextBox { Text=report, ReadOnly=true, Multiline=true, ScrollBars=ScrollBars.Both,
            WordWrap=false, Dock=DockStyle.Fill, BackColor=Field, ForeColor=Ink, AccessibleName="Crash report text" };
        dialog.Controls.Add(view);
        dialog.Controls.Add(close);
        dialog.CancelButton=close;
        ScarfariDialog.Attach(dialog);
        dialog.ShowDialog(this);
    }

    private void Apply()
    {
        try { _changed(); _status.Text=""; }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { _status.Text="Changes apply for now, but couldn’t be saved."; }
    }
    private void Row(string name,Control control)
    {
        int row=_rows.RowCount++;
        _rows.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var label=new Label { Text=name,TextAlign=ContentAlignment.MiddleRight,Dock=DockStyle.Fill,
            AutoSize=true,MinimumSize=new Size(0,27),Margin=new(4,4,9,5) };
        control.Dock=DockStyle.Top; control.Margin=new Padding(1,5,28,5);
        _rows.Controls.Add(label,0,row); _rows.Controls.Add(control,1,row);
    }
    private void Choice(string title,string[] labels,int index,Action<int> update)
    {
        var c=new GlassSettingsChoice { DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Field,ForeColor=Ink,
            FlatStyle=FlatStyle.Flat,AccessibleName=title.TrimEnd(':') };
        c.Items.AddRange(labels);c.SelectedIndex=Math.Max(0,index);
        c.SelectedIndexChanged+=(_,_)=>{if(c.SelectedIndex>=0){update(c.SelectedIndex);Apply();}};
        Row(title,c);
    }
    private void Check(string title,string text,bool value,Action<bool> update)
    {
        var choice=new CheckBox { Text=text,Checked=value,AccessibleName=text,AutoSize=true,MinimumSize=new Size(0,24) };
        choice.CheckedChanged+=(_,_)=>{update(choice.Checked);Apply();};
        Row(title,choice);
    }
    private void Note(string note) => Info("",note);
    private void Info(string title,string message) =>
        Row(title,new Label { Text=message,AutoSize=true,MaximumSize=new Size(350,0),ForeColor=Subtle,Padding=new(0,4,0,4) });
    private Button ActionButton(string label,Action action)
    {
        var button=new GlassSettingsButton { Text=label,Height=30,BackColor=Field,ForeColor=Ink,FlatStyle=FlatStyle.Flat,
            TextAlign=ContentAlignment.MiddleLeft,AccessibleName=label };
        button.FlatAppearance.BorderSize=0;button.Click+=(_,_)=>action();return button;
    }
    private bool CheckCompactPane(string extension)
    {
        _rows.PerformLayout();_body.PerformLayout();PerformLayout();
        if(_rows.Top+_rows.Height>_body.ClientSize.Height || _body.VerticalScroll.Visible)return false;
        var cli=Environment.GetCommandLineArgs();
        if(cli.Length!=3 || cli[1]!="--settings-check")return true;
        string former=_prefs.WindowAppearance;
        try{
            _prefs.WindowAppearance="Dark";CommitTheme();
            using var screenshot=new Bitmap(Width,Height);
            DrawToBitmap(screenshot,ClientRectangle);
            screenshot.Save(Path.ChangeExtension(cli[2],extension));
        }finally{_prefs.WindowAppearance=former;CommitTheme();}
        return true;
    }
    internal bool CheckNavigationAndValues()
    {
        if (!_buttons.Select(b=>b.Text).SequenceEqual(["General","Tabs","Search","Security","Privacy","Websites","Profiles","Appearance","Advanced"])) return false;
        if(Categories.Single(c=>c.Name=="Security").Icon==Categories.Single(c=>c.Name=="Privacy").Icon)return false;
        foreach (var c in Categories) {
            _buttons[Array.FindIndex(Categories,x=>x.Name==c.Name)].PerformClick();
            if(Category!=c.Name || _rows.RowCount==0) return false;
            if(c.Name=="Advanced") {
                var text=_rows.Controls.Cast<Control>().Select(control=>control.Text).ToArray();
                if(!text.Any(t=>t.Contains("Sidekick",StringComparison.Ordinal)) ||
                    text.Any(t=>t.Contains("sidebar",StringComparison.OrdinalIgnoreCase))) return false;
            }
        }
        if(!CheckTabsLayout() || !CheckSecurityLayout()) return false;
        SelectCategory("Appearance");
        if(!CheckCompactPane(".appearance.png"))return false;
        if(_rows.Controls.OfType<AppearanceModeCards>().SingleOrDefault() is not { } appearance ||
            _rows.Controls.OfType<TintPreview>().SingleOrDefault() is not { } preview ||
            _rows.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<TrackBar>()).SingleOrDefault() is not { } slider)
            return false;
        appearance.ClickForCheck("Dark");
        if(Light || _prefs.WindowAppearance!="Dark") return false;
        appearance.ClickForCheck("Light");
        if(!Light || _prefs.WindowAppearance!="Light") return false;
        appearance.ClickForCheck("Automatic");
        if(Light!=ThemeCrossfade.SettingsLight("Automatic") || _prefs.WindowAppearance!="Automatic") return false;
        appearance.ClickForCheck("Light");
        slider.Value=0;
        var low=preview.Sample();
        slider.Value=35;
        if(!SystemInformation.HighContrast && preview.Sample().ToArgb()==low.ToArgb()) return false;
        var rounding=_rows.Controls.OfType<CheckBox>().Single();
        rounding.Checked=false;
        if(Region is not null) return false;
        rounding.Checked=true;
        SelectCategory("Search");
        if(!CheckSearchLayout() || !CheckWebsitesLayout()) return false;
        SelectCategory("Advanced");
        if(!CheckCompactPane(".advanced.png"))return false;
        if(!_rows.Controls.OfType<Label>().Any(c=>c.Text=="Created by Anov Byju, with the help of Robot.") ||
            _rows.Controls.OfType<Button>().SingleOrDefault(c=>c.Tag is "CreatorLink") is not {} github)return false;
        var previousOpen=OpenAboutLink;
        string? clicked=null;
        try{OpenAboutLink=address=>clicked=address;github.PerformClick();}
        finally{OpenAboutLink=previousOpen;}
        if(clicked!=CreatorGitHub)return false;
        var full=_rows.Controls.OfType<CheckBox>().Single(c=>c.Text=="Show full website address");
        full.Checked=true;
        SelectCategory("General");
        var home=_rows.Controls.OfType<TextBox>().Single();
        if (!CheckGeneralLayout()) return false;
        if(_rows.Controls.OfType<Button>().SingleOrDefault(b=>b.Tag is "DefaultBrowser") is not {} makeDefault)return false;
        var formerDefaultRequest=DefaultBrowserRequested;bool requested=false;
        try{DefaultBrowserRequested=()=>requested=true;makeDefault.PerformClick();}
        finally{DefaultBrowserRequested=formerDefaultRequest;}
        if(!requested || !InstalledBrowserActivation.CheckFixture())return false;
        var use=_rows.Controls.OfType<Button>().Single(b=>b.Text=="Set to Current Page");
        use.PerformClick();
        return _prefs.SearchEngine=="DuckDuckGo" && _prefs.FullAddress && home.Text=="https://example.test/" &&
            _prefs.Homepage=="https://example.test/" && Category=="General";
    }

    private sealed class TintPreview(BrowserPreferences prefs) : Control
    {
        private static readonly Color Swatch=Color.FromArgb(102,162,248);
        private ChromePalette Palette => ChromePalette.Window(Swatch,false,false,prefs.WindowAppearance,prefs.GlassTint);
        internal Color Sample() => Palette.Face;
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            int h=Height-3,w=Math.Min(Width-2,LogicalToDeviceUnits(256));
            if(w<32||h<28)return;
            var colors=Palette;
            var frame=new Rectangle(1,1,w,h);
            using var outline=Shape(frame,prefs.RoundedCorners?LogicalToDeviceUnits(15):1);
            var state=g.Save();
            g.SetClip(outline);
            using var wall=new LinearGradientBrush(frame,colors.Frame,
                ChromePalette.Mix(colors.Frame,Swatch,Math.Clamp(prefs.GlassTint,0,100)*.004f),35f);
            if(SystemInformation.HighContrast)g.FillRectangle(SystemBrushes.Window,frame);else g.FillRectangle(wall,frame);
            int gap=LogicalToDeviceUnits(5), top=frame.Top+gap, left=frame.Left+gap;
            var sidebar=new Rectangle(left,top,w/4,h-gap*2);
            var field=new Rectangle(w/3,top+gap,w/2,Math.Max(8,h/4));
            using var sidePath=Shape(sidebar,8);
            using var fieldPath=Shape(field,field.Height/2);
            LiquidMaterial.Paint(g,sidePath,sidebar,!colors.Light,palette:colors);
            LiquidMaterial.Paint(g,fieldPath,field,!colors.Light,palette:colors);
            using var ink=new SolidBrush(colors.Muted);
            for(int i=0;i<3;i++) {
                int d=LogicalToDeviceUnits(5);
                g.FillEllipse(ink,left+gap+i*(d+3),top+gap,d,d);
            }
            for(int i=0;i<2;i++)g.FillRectangle(ink,field.Left+gap,field.Bottom+gap*(2+i*2),field.Width/(2+i),2);
            g.Restore(state);
            LiquidMaterial.Rim(g,outline,frame,colors);
        }
    }

    private sealed class CategoryButton : Button
    {
        private readonly string _glyph;
        private readonly Font _icon=new("Segoe MDL2 Assets",16);
        public CategoryButton(string name,string glyph) {
            Text=name;AccessibleName=name;_glyph=glyph;
            FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseVisualStyleBackColor=false;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            MouseEnter+=(_,_)=>Invalidate();MouseLeave+=(_,_)=>Invalidate();
            GotFocus+=(_,_)=>Invalidate();LostFocus+=(_,_)=>Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e) {
            e.Graphics.Clear(FindForm()?.BackColor ?? SystemColors.Window);
            if(Width<4 || Height<4) return;
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            var window=FindForm() as PreferencesWindow;
            bool light=window?.Light ?? false;
            bool active=window?.Category==Text;
            bool hover=ClientRectangle.Contains(PointToClient(MousePosition));
            if(window?.Category is not ("General" or "Tabs" or "Search" or "Security" or "Privacy" or "Websites" or "Profiles" or "Appearance" or "Advanced") && (active||hover||Focused)){
                using var path=Shape(Rectangle.Inflate(ClientRectangle,-2,-2),8);
                using var fill=new SolidBrush(active || Focused ? LiquidMaterial.Selection(light) : LiquidMaterial.Hover(light));
                using var line=new Pen(SystemInformation.HighContrast?SystemColors.HighlightText:Color.FromArgb(95,LiquidMaterial.Accent(light)));
                e.Graphics.FillPath(fill,path); if(active||Focused)e.Graphics.DrawPath(line,path);
            }
            var color=SystemInformation.HighContrast && (active||hover||Focused)? SystemColors.HighlightText : (active ? window?.Blue : window?.Ink) ?? SystemColors.WindowText;
            if(window?.Category is "General" or "Tabs" or "Search" or "Security" or "Privacy" or "Websites" or "Profiles" or "Appearance" or "Advanced"){
                var r=Rectangle.Inflate(ClientRectangle,-1,-1);
                if(active||hover||Focused) {
                    using var panel=Shape(r,LogicalToDeviceUnits(8));
                    SavedGlassPaint.Shadow(e.Graphics,r,DeviceDpi,LogicalToDeviceUnits(8));
                    using var fill=new SolidBrush(SystemInformation.HighContrast?SystemColors.Highlight:
                        light?Color.FromArgb(229,229,229):Color.FromArgb(38,38,38));
                    using var rim=new Pen(SystemInformation.HighContrast?SystemColors.HighlightText:
                        light?Color.FromArgb(211,211,211):Color.FromArgb(59,59,59));
                    e.Graphics.FillPath(fill,panel);
                    if(SystemInformation.HighContrast)e.Graphics.DrawPath(rim,panel);
                    else {
                        var palette=ChromePalette.Matching(window?.BackColor??BackColor);
                        SavedGlassPaint.Highlight(e.Graphics,panel,r,palette);
                        SavedGlassPaint.Rim(e.Graphics,panel,r,palette,Focused&&ShowFocusCues);
                    }
                }
                var ink=SystemInformation.HighContrast && (active||hover||Focused)?SystemColors.HighlightText:
                    active?(light?Color.FromArgb(0,95,190):Color.FromArgb(32,155,255)):
                    light?Color.FromArgb(82,82,82):Color.FromArgb(177,177,177);
                var layout=TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine;
                using var caption=new Font("Segoe UI",8.1f);
                TextRenderer.DrawText(e.Graphics,_glyph,_icon,new Rectangle(0,2,Width,Height-20),ink,layout);
                TextRenderer.DrawText(e.Graphics,Text,caption,new Rectangle(0,Height-19,Width,16),ink,layout);
                return;
            }
            var flags=TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(e.Graphics,_glyph,_icon,new Rectangle(0,3,Width,Math.Max(12,Height-24)),color,flags);
            TextRenderer.DrawText(e.Graphics,Text,Font,new Rectangle(0,Height-22,Width,19),color,flags);
        }
        protected override void Dispose(bool disposing) { if(disposing)_icon.Dispose();base.Dispose(disposing); }
    }
}
