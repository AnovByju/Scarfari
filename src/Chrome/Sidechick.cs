using System.Drawing.Drawing2D;

internal sealed class Sidechick : Panel
{
    internal sealed record Entry(Tab Tab,string Title,string Url,bool Active);
    private readonly FlowLayoutPanel _rows;
    private readonly Button _settingsButton;
    private readonly Dictionary<Tab,string> _groups=[];
    private readonly HashSet<Tab> _pinned=[];
    private readonly HashSet<string> _collapsed=new(StringComparer.Ordinal);
    private SavedPages _saved=new();
    private List<(string Title,string Url)> _bookmarks=>_saved.Bookmarks;
    private List<(string Title,string Url)> _reading=>_saved.Reading;
    internal void AttachLibrary(SavedPages library)
    {
        _saved.Changed-=LibraryChanged;
        _saved=library;
        _saved.Changed+=LibraryChanged;
    }
    private void LibraryChanged()
    {
        if(_savedBookmarks || _savedReading)Rebuild();
    }
    internal IEnumerable<(string Title,string Address)> Bookmarks=>_bookmarks;
    internal IEnumerable<(string Title,string Address)> ReadingList=>_reading;
    internal void AddReadingEntry(Entry entry)=>Save(_reading,entry);
    private readonly List<string> _groupNames=["Personal"];
    private Entry[] _entries=[];
    private readonly Dictionary<Tab,SideRow> _tabRows=[];
    private readonly Dictionary<string,SideRow> _groupRows=new(StringComparer.Ordinal);
    private bool _savedBookmarks,_savedReading;
    private ChromePalette _palette=ChromePalette.Default;
    private HomeAppearance? _art;
    private int _reservedTop;
    private bool _safariGlass;
    private readonly ToolTip _tips=new() { InitialDelay=620 };
    private readonly ScarfariContextMenu _menu;
    internal event Action<Tab>? ActivateTab, CloseTab;
    internal event Action<string>? OpenUrl;
    internal event Action? NewTab, HidePanel, OpenSettings;
    internal int TabCount => _entries.Length;
    internal nint RowHandleForFixture(Tab tab) => _tabRows.TryGetValue(tab,out var row) ? row.Handle : 0;
    internal int SidebarWidth => LogicalToDeviceUnits(256);
    internal Panel Header { get; }
    [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<Graphics>? HeaderControlsPaint {get;set;}
    [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Rectangle HeaderControlsBounds {get;set;}
    internal ChromePalette Palette => _palette;
    private Bitmap? _glass;
    private readonly System.Drawing.Imaging.ImageAttributes _glassEdges=CreateGlassEdges();
    private static System.Drawing.Imaging.ImageAttributes CreateGlassEdges(){
        var a=new System.Drawing.Imaging.ImageAttributes();
        a.SetWrapMode(WrapMode.TileFlipXY);
        return a;
    }
    private bool _suppressChildInvalidate;
    internal void SetSuppressChildInvalidate(bool suppress)=>_suppressChildInvalidate=suppress;
    internal Bitmap? CaptureMotionSnapshot(){
        if(Width<3 || Height<3 || !IsHandleCreated)return null;
        var bmp=new Bitmap(Width,Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        try {
            DrawToBitmap(bmp,ClientRectangle);
            return bmp;
        } catch {
            bmp.Dispose();
            return null;
        }
    }

    private int _squeezeX,_squeezeY;
    internal bool SqueezedForFixture=>_squeezeX>0;

    internal void SetMotionSqueeze(double phase)
    {
        // The page edge and the sidebar HWND still follow the same slide.
        // Pinch only the visible glass, so text and hit targets stay full size.
        double pinch=SystemInformation.HighContrast ? 0 : Math.Sin(Math.PI*Math.Clamp(phase,0,1));
        int x=Width<100?0:(int)Math.Round(Math.Min(LogicalToDeviceUnits(42),Width*.17)*pinch);
        int y=Height<130?0:(int)Math.Round(LogicalToDeviceUnits(7)*pinch);
        if(_squeezeX==x && _squeezeY==y)return;
        _squeezeX=x;_squeezeY=y;

        _composedWallpaperFrame=Rectangle.Empty;
        if(!_suppressChildInvalidate) Invalidate(true);
    }

    private Rectangle SqueezedGlass(Rectangle rect)
    {
        int left=_squeezeX*2/3,right=_squeezeX-left;
        return Rectangle.FromLTRB(rect.Left+left,rect.Top+_squeezeY,rect.Right-right,rect.Bottom-_squeezeY);
    }
    private Rectangle _wallpaperFrame;
    private bool HasWallpaper => !SystemInformation.HighContrast && _art is { } a &&
        a!=HomeAppearance.Dark && _wallpaperFrame.Width>0;
    internal void SetWallpaperFrame(Rectangle frame)
    {
        if (_wallpaperFrame==frame) return;
        bool hadWallpaper=HasWallpaper;
        _wallpaperFrame=frame;
        if (hadWallpaper!=HasWallpaper) ClearGlass();
        if (HasWallpaper && !_suppressChildInvalidate) Invalidate(true);
    }
    internal void PaintLayerForCheck(Graphics g) => PaintSurface(g);
    internal void PlaceHeader(int height)
    {
        var b=new Rectangle(0,0,Width,height);
        if (Header.Bounds!=b) Header.Bounds=b;
        if (Padding.Top!=height+4) Padding=new Padding(Padding.Left,height+4,Padding.Right,Padding.Bottom);
        PlaceSettings();
    }
    private void PlaceSettings() {
        _settingsButton.SetBounds(Padding.Left,Math.Max(0,Height-LogicalToDeviceUnits(44)),
            Math.Max(1,Width-Padding.Horizontal),LogicalToDeviceUnits(32));
    }
    internal void ClickSettingsForCheck() => _settingsButton.PerformClick();
    internal bool SettingsAtBottom => _settingsButton.Visible && _settingsButton.Top > Height/2;
    internal void OpenGroupActions() => ShowHeaderMenu();
    internal void OpenToolbarActions(Control anchor) => ShowHeaderMenu(anchor);
    internal bool CheckToolbarMenuForFixture(bool close=true) {
        bool shown=_menu.Visible && _menu.Items.Cast<ToolStripItem>().Any(item=>item.Text=="Show Sidekick") &&
            _menu.Items.Cast<ToolStripItem>().Any(item=>item.Text?.StartsWith("New Tab Group")==true);
        if(close)_menu.Close();return shown;
    }

    internal Sidechick()
    {
        Font=ChromeText.Default;
        Visible=false;
        _rows=new RowSurface(this) { Dock=DockStyle.Fill, FlowDirection=FlowDirection.TopDown, WrapContents=false, AutoScroll=true };
        Width=256;
        AccessibleName="Sidekick";
        _menu=new ScarfariContextMenu(()=>Palette);
        AccessibleRole=AccessibleRole.Pane;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|
            ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        Padding=new Padding(12,9,12,51);
        _rows.Padding=new Padding(0,0,2,8);
        Header=new HeaderSurface(this) { AccessibleName="Sidekick window controls" };
        _settingsButton=new SideRow(this,"Settings","\u2699",false,false,0);
        _settingsButton.Click+=(_,_)=>OpenSettings?.Invoke();
        _tips.SetToolTip(_settingsButton,"Settings (Ctrl+,)");
        Controls.Add(_rows);
        Controls.Add(_settingsButton);
        _settingsButton.BringToFront();
        Controls.Add(Header);
        Header.BringToFront();
        SizeChanged+=(_,_)=>{ ClearGlass(); FitRows(); PlaceSettings(); };
    }

    internal void SetAppearance(ChromePalette palette,HomeAppearance? art,int reservedTop,bool safariGlass=false)
    {
        if (_palette==palette && _art==art && _reservedTop==reservedTop && _safariGlass==safariGlass) return;
        _safariGlass=safariGlass;
        _palette=palette; _art=art; _reservedTop=reservedTop;
        ClearGlass();
        Invalidate(true);
    }
    private bool LightColors => _palette.Light;
    private Color Ink => SystemInformation.HighContrast ? SystemColors.WindowText : _palette.Ink;
    private Color Muted => SystemInformation.HighContrast ? SystemColors.GrayText : _palette.Muted;
    private Color Accent => SystemInformation.HighContrast ? SystemColors.HighlightText :
        LiquidMaterial.AccentInk(_palette.Light);

    internal void SetTabs(IEnumerable<Entry> entries)
    {
        var list=entries.ToArray();
        if (_entries.SequenceEqual(list)) return;
        bool sameTabs = list.Length==_entries.Length;
        for(int i=0;sameTabs && i<list.Length;i++) sameTabs=ReferenceEquals(list[i].Tab,_entries[i].Tab);
        _entries=list;
        if (sameTabs && !_savedBookmarks && !_savedReading && _groupRows.Count==_groupNames.Count) {
            foreach(var entry in list)
                if(_tabRows.TryGetValue(entry.Tab,out var existing))
                    UpdateRow(existing,entry.Title,TabIcon(entry.Tab),entry.Active);
            var selected=list.FirstOrDefault(entry=>entry.Active);
            string? activeGroup=selected is null ? null : _groups.GetValueOrDefault(selected.Tab,"Personal");
            foreach(var (group,row) in _groupRows){
                bool active=group==activeGroup;
                string heading=group=="Personal" ? PersonalTitle() : group;
                UpdateRow(row,heading,GroupIcon(group),active);
            }
            return;
        }
        var live=new HashSet<Tab>(list.Select(e=>e.Tab));
        foreach (var tab in _groups.Keys.Where(t=>!live.Contains(t)).ToArray()) _groups.Remove(tab);
        _pinned.RemoveWhere(t=>!live.Contains(t));
        Rebuild();
    }

    private string PersonalTitle()
    {
        int count=0;
        string single="Tabs";
        foreach(var entry in _entries)if(!_groups.ContainsKey(entry.Tab) || _groups[entry.Tab]=="Personal"){
            single=entry.Title;count++;
        }
        return count>1?$"{count} Tabs":single;
    }
    private string GroupIcon(string group) => group=="Personal" ? "monitor" : _collapsed.Contains(group) ? ">" : "\u25BC";
    private string TabIcon(Tab tab) => tab.ShowsSharedStart ? "\u2606" : _pinned.Contains(tab) ? "\u25C6" : "\u25C9";

    private void UpdateRow(SideRow row,string title,string icon,bool active)
    {
        if(row.Text!=title)_tips.SetToolTip(row,title);
        row.UpdateState(title,icon,active);
    }

    private void FitRows()
    {
        if (_rows is null) return;
        int w=Math.Max(1,_rows.ClientSize.Width-(_rows.VerticalScroll.Visible?SystemInformation.VerticalScrollBarWidth:0)-3);
        foreach(Control child in _rows.Controls) child.Width=w;
    }
    private SideRow Add(string title,string icon,Action click,bool active=false,bool muted=false,int indent=0,int height=30)
    {
        var row=new SideRow(this,title,icon,active,muted,indent) { Height=LogicalToDeviceUnits(height), Margin=new Padding(0,0,0,2) };
        row.Click+=(_,_)=>click();
        _tips.SetToolTip(row,title);
        _rows.Controls.Add(row);
        return row;
    }
    private void Rebuild()
    {
        int previous=-_rows.AutoScrollPosition.Y;
        _rows.SuspendLayout();
        try {
            _tabRows.Clear();
            _groupRows.Clear();
            while (_rows.Controls.Count>0) _rows.Controls[0].Dispose();
            foreach(string group in _groupNames) {
                var tabs=_entries.Where(e=>_groups.GetValueOrDefault(e.Tab,"Personal")==group)
                    .OrderByDescending(e=>_pinned.Contains(e.Tab)).ToArray();
                bool closed=_collapsed.Contains(group);
                string heading = group == "Personal" ? PersonalTitle() : group;
                var groupRow=Add(heading,GroupIcon(group),()=>{
                    if (!_collapsed.Add(group)) _collapsed.Remove(group); Rebuild();
                },active:tabs.Any(t=>t.Active),height:31);
                _groupRows[group]=groupRow;
                groupRow.MouseUp+=(_,e)=>{if(e.Button==MouseButtons.Right)ShowGroupMenu(groupRow,group,e.Location);};
                groupRow.KeyDown+=(_,e)=>{
                    if(e.KeyCode==Keys.Apps || (e.KeyCode==Keys.F10 && e.Shift)) {
                        ShowGroupMenu(groupRow,group,new Point(12,groupRow.Height));
                        e.Handled=e.SuppressKeyPress=true;
                    }
                };
                if (closed) continue;
                foreach (var entry in tabs) {
                    var row=Add(entry.Title,TabIcon(entry.Tab),
                        ()=>ActivateTab?.Invoke(entry.Tab),active:entry.Active,indent:20,height:32);
                    _tabRows[entry.Tab]=row;
                    var tab=entry.Tab;
                    row.BindSiteIcon(tab);
                    row.MouseUp+=(_,args)=>{
                        if(args.Button==MouseButtons.Right && _entries.FirstOrDefault(e=>e.Tab==tab) is {} latest)
                            ShowTabMenu(row,latest);
                    };
                }
            }
            Add("Saved","",()=>{ _savedBookmarks=!_savedBookmarks; _savedReading=_savedBookmarks; Rebuild(); },muted:true,height:25);
            SavedRows("Bookmarks","book",_savedBookmarks,_bookmarks,()=>{_savedBookmarks=!_savedBookmarks;Rebuild();});
            SavedRows("Reading List","glasses",_savedReading,_reading,()=>{_savedReading=!_savedReading;Rebuild();});
            var add=Add("New Tab","＋",()=>NewTab?.Invoke(),muted:true,height:28);
            add.Margin=new Padding(0,8,0,2);
        } finally {
            _rows.ResumeLayout(true);
            FitRows();
            _rows.AutoScrollPosition=new Point(0,previous);
        }
    }
    private void SavedRows(string label,string icon,bool expand,List<(string Title,string Url)> entries,Action toggle)
    {
        Add(label,icon,toggle);
        if(!expand) return;
        if(entries.Count==0) {
            var current=_entries.FirstOrDefault(e=>e.Active && e.Url.Length>0);
            var button=Add(current is null?"No saved pages":"Save This Page","＋",()=>{if(current is not null) Save(entries,current);},muted:true,indent:14,height:28);
            button.Enabled=current is not null;
            return;
        }
        foreach(var item in entries) {
            var row=Add(item.Title,"↗",()=>OpenUrl?.Invoke(item.Url),indent:14,height:28);
            row.MouseUp+=(_,args)=>{if(args.Button==MouseButtons.Right) {
                ResetMenu();
                _menu.Items.Add("Remove",null,(_,_)=>{if(entries.Remove(item))_saved.Commit();});
                _menu.Show(row,args.Location);
            }};
        }
        var active=_entries.FirstOrDefault(e=>e.Active && e.Url.Length>0);
        if(active is not null) Add("Save This Page","＋",()=>Save(entries,active),muted:true,indent:14,height:28);
    }
    internal void AddBookmarkFromShortcut(Entry entry)=>Save(_bookmarks,entry);
    private void Save(List<(string Title,string Url)> list,Entry entry)
    {
        if(BrowserPreferences.ValidateHomepage(entry.Url) is not {} url || list.Any(i=>i.Url==url))return;
        list.Add((entry.Title,url));
        _saved.Commit();
    }
    private void ResetMenu()
    {
        while (_menu.Items.Count>0) { var item=_menu.Items[0]; _menu.Items.RemoveAt(0);item.Dispose(); }
    }
    private void ShowHeaderMenu(Control? anchor=null)
    {
        if(anchor is not null && AnchoredMenuToggle.CloseIfOpen(anchor))return;
        ResetMenu();
        _menu.Items.Add("New Tab",null,(_,_)=>NewTab?.Invoke());
        _menu.Items.Add("New Tab Group…",null,(_,_)=>CreateGroup(_entries.FirstOrDefault(e=>e.Active)?.Tab));
        _menu.Items.Add(anchor is null?"Hide Sidekick":"Show Sidekick",null,(_,_)=>HidePanel?.Invoke());
        if(anchor is null)_menu.Show(Header,new Point(Math.Max(12,Header.Width-84),Header.Height-6));
        else { AnchoredMenuToggle.Track(anchor,_menu); _menu.Show(anchor,new Point(0,anchor.Height+3)); }
    }
    private void PopulateGroupMenu(string group)
    {
        ResetMenu();
        bool personal=group=="Personal";
        _menu.Items.Add(_collapsed.Contains(group)?"Expand Group":"Collapse Group",null,(_,_)=>{
            if (!_collapsed.Add(group)) _collapsed.Remove(group);
            Rebuild();
        });
        if (personal) {
            _menu.Items.Add("New Tab Group...",null,(_,_)=>CreateGroup(null));
        } else {
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("Rename Group...",null,(_,_)=>PromptRenameGroup(group));
            var remove=_menu.Items.Add("Remove Group",null,(_,_)=>RemoveGroup(group));
            remove.ToolTipText="Move its tabs to Personal without closing them.";
        }
    }

    private void ShowGroupMenu(Control row,string group,Point point)
    {
        if(!_groupNames.Contains(group)) return;
        PopulateGroupMenu(group);
        _menu.Show(row,point);
    }

    private bool CanRenameGroup(string group,string name) =>
        group!="Personal" && _groupNames.Contains(group) && name.Length is >0 and <=34 &&
        !_groupNames.Any(existing=>existing!=group && string.Equals(existing,name,StringComparison.OrdinalIgnoreCase));

    private bool RenameGroup(string group,string name)
    {
        name=name.Trim();
        if(!CanRenameGroup(group,name))return false;
        int at=_groupNames.IndexOf(group);
        _groupNames[at]=name;
        foreach(var tab in _groups.Where(item=>item.Value==group).Select(item=>item.Key).ToArray())
            _groups[tab]=name;
        if(_collapsed.Remove(group))_collapsed.Add(name);
        Rebuild();
        return true;
    }

    private void PromptRenameGroup(string group)
    {
        if(group=="Personal" || !_groupNames.Contains(group))return;
        using var dialog=new Form {Text="Rename Tab Group",ClientSize=new Size(340,119),
            FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,
            MinimizeBox=false,MaximizeBox=false,ShowInTaskbar=false,BackColor=_palette.Frame,ForeColor=_palette.Ink};
        var name=new TextBox {Text=group,Location=new Point(14,15),Width=312,MaxLength=34,AccessibleName="Tab group name",
            BackColor=_palette.Face,ForeColor=_palette.Ink};
        var status=new Label {Location=new Point(14,44),Size=new Size(312,24),AutoEllipsis=true,
            AccessibleName="Group name validation"};
        var rename=new Button {Location=new Point(246,77),Width=80,Height=28,Text="Rename",DialogResult=DialogResult.OK};
        var cancel=new Button {Location=new Point(158,77),Width=80,Height=28,Text="Cancel",DialogResult=DialogResult.Cancel};
        foreach(var button in new[]{rename,cancel}) {
            button.UseVisualStyleBackColor=false;button.BackColor=_palette.Face;button.ForeColor=_palette.Ink;
        }
        void ValidateName() {
            var proposed=name.Text.Trim();
            rename.Enabled=CanRenameGroup(group,proposed);
            status.Text=proposed.Length==0?"Enter a group name.":
                rename.Enabled?"":"A group already uses that name.";
        }
        name.TextChanged+=(_,_)=>ValidateName();
        ValidateName();
        dialog.Controls.AddRange([name,status,rename,cancel]);
        dialog.AcceptButton=rename;dialog.CancelButton=cancel;
        dialog.Shown+=(_,_)=>{name.Focus();name.SelectAll();};
        ScarfariDialog.Attach(dialog);
        if(dialog.ShowDialog(FindForm())==DialogResult.OK)RenameGroup(group,name.Text);
    }

    private bool RemoveGroup(string group)
    {
        if(group=="Personal" || !_groupNames.Remove(group))return false;
        bool moved=false;
        foreach(var tab in _groups.Where(item=>item.Value==group).Select(item=>item.Key).ToArray()) {
            _groups.Remove(tab);
            moved=true;
        }
        _collapsed.Remove(group);
        if(moved)_collapsed.Remove("Personal");
        Rebuild();
        return true;
    }

    internal bool CheckGroupMenu()
    {
        if(_entries.FirstOrDefault() is not { } entry)return false;
        var original="Group fixture";
        var renamed="Renamed fixture";
        int initialTabs=_entries.Length;
        _groupNames.Add(original);
        _groups[entry.Tab]=original;
        _collapsed.Add(original);
        Rebuild();
        try {
            var heading=_rows.Controls.OfType<Button>().Single(btn=>btn.Text==original);
            var p=new Point(10,Math.Max(2,heading.Height/2));
            WindowChrome.SendPointerMessage(heading.Handle,0x0204,2,p);
            WindowChrome.SendPointerMessage(heading.Handle,0x0205,0,p);
            bool popup=_menu.Visible && _menu.HasGlassShapeForCheck() && _menu.Items.Cast<ToolStripItem>().Any(item=>item.Text=="Rename Group...") &&
                _menu.Items.Cast<ToolStripItem>().Any(item=>item.Text=="Remove Group");
            _menu.Close();
            if(!popup || RenameGroup(original,"personal") || !RenameGroup(original,renamed) ||
                _groups.GetValueOrDefault(entry.Tab)!=renamed || !_collapsed.Contains(renamed))return false;
            PopulateGroupMenu(renamed);
            _menu.Items.Cast<ToolStripItem>().Single(item=>item.Text=="Remove Group").PerformClick();
            PopulateGroupMenu("Personal");
            return _entries.Length==initialTabs && !_groups.ContainsKey(entry.Tab) && !_groupNames.Contains(renamed) &&
                !_menu.Items.Cast<ToolStripItem>().Any(item=>item.Text=="Remove Group");
        } finally {
            _menu.Close();
            RemoveGroup(original);
            RemoveGroup(renamed);
        }
    }

    private void ShowTabMenu(Control row,Entry entry)
    {
        ResetMenu();
        _menu.Items.Add(_pinned.Contains(entry.Tab)?"Unpin Tab":"Pin Tab",null,(_,_)=>{
            if(!_pinned.Add(entry.Tab)) _pinned.Remove(entry.Tab); Rebuild();
        });
        var move=new ToolStripMenuItem("Move to Tab Group");
        foreach(string group in _groupNames)
            move.DropDownItems.Add(group,null,(_,_)=>{ _groups[entry.Tab]=group; _collapsed.Remove(group); Rebuild(); });
        move.DropDownItems.Add("New Group…",null,(_,_)=>CreateGroup(entry.Tab));
        _menu.Items.Add(move);
        _menu.Items.Add("Add Bookmark",null,(_,_)=>Save(_bookmarks,entry)).Enabled=entry.Url.Length>0;
        _menu.Items.Add("Add to Reading List",null,(_,_)=>Save(_reading,entry)).Enabled=entry.Url.Length>0;
        _menu.Items.Add("Close Tab",null,(_,_)=>CloseTab?.Invoke(entry.Tab));
        _menu.Show(row,new Point(12,row.Height));
    }
    private void CreateGroup(Tab? tab)
    {
        using var dialog=new Form { Text="New Tab Group",ClientSize=new Size(325,112),StartPosition=FormStartPosition.CenterParent,
            MinimizeBox=false,MaximizeBox=false,ShowInTaskbar=false,BackColor=_palette.Frame,ForeColor=_palette.Ink };
        var name=new TextBox { Location=new Point(14,15),Width=296,MaxLength=34,PlaceholderText="Group name",AccessibleName="Group name" };
        var create=new Button { Location=new Point(229,65),Width=80,Text="Create",DialogResult=DialogResult.OK };
        var cancel=new Button { Location=new Point(142,65),Width=80,Text="Cancel",DialogResult=DialogResult.Cancel };
        dialog.Controls.AddRange([name,create,cancel]); dialog.AcceptButton=create;dialog.CancelButton=cancel;
        ScarfariDialog.Attach(dialog);
        if(dialog.ShowDialog(FindForm())!=DialogResult.OK) return;
        var value=name.Text.Trim();
        if(value.Length==0) return;
        if(!_groupNames.Contains(value,StringComparer.OrdinalIgnoreCase)) _groupNames.Add(value);
        else value=_groupNames.First(n=>string.Equals(n,value,StringComparison.OrdinalIgnoreCase));
        if(tab is not null) _groups[tab]=value;
        _collapsed.Remove(value); Rebuild();
    }

    protected override void OnPaintBackground(PaintEventArgs e) => PaintSurface(e.Graphics);

    internal void RepaintMaterial(){ClearGlass();Invalidate(true);}
    private Bitmap? _composedWallpaper;
    private Rectangle _composedWallpaperFrame;
    private void ClearGlass() {
        _glass?.Dispose();
        _glass=null;
        _composedWallpaper?.Dispose();
        _composedWallpaper=null;
    }
    private void PaintSurface(Graphics g)
    {
        if (Width<3 || Height<3) return;
        if (!HasWallpaper || StartWallpaper.FullRasterTimingBaseline) { PaintMaterial(g); return; }
        // The header, buttons and rows share the exact same glass. Compose the
        // wallpaper, its soft sample and tint once per sidebar position.
        if (_composedWallpaper is null) {
            _composedWallpaper=new Bitmap(Width,Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            _composedWallpaperFrame=Rectangle.Empty;
        }
        if (_composedWallpaperFrame!=_wallpaperFrame) {
            using var frame=Graphics.FromImage(_composedWallpaper);
            PaintMaterial(frame);
            _composedWallpaperFrame=_wallpaperFrame;
        }
        StartWallpaper.DrawRasterSlice(g,_composedWallpaper,ClientRectangle,ClientRectangle,opaque:true);
    }

    private void PaintMaterial(Graphics g)
    {
        if(Width<3 || Height<3) return;
        if(_glass is null) {
            _glass=new Bitmap(Width,Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using var cached=Graphics.FromImage(_glass);
            RenderGlass(cached);
        }
        if (HasWallpaper && _art is { } art) {
            StartWallpaper.PaintWindow(g,_wallpaperFrame,ClientRectangle,art);
            // Continue the same toolbar veil through the sidebar gutter;
            // only the tab strip is opaque underneath.
            int chromeHeight=Math.Clamp(_reservedTop,0,Height);
            int toolbarHeight=Math.Min(chromeHeight,Header.Height);
            if(toolbarHeight>0)StartWallpaper.PaintToolbar(g,_wallpaperFrame,new Rectangle(0,0,Width,toolbarHeight),
                art,_palette,bottomEdge:toolbarHeight==chromeHeight&&!_safariGlass,safariGlass:_safariGlass);
            if(chromeHeight>toolbarHeight){
                var row=new Rectangle(0,toolbarHeight,Width,chromeHeight-toolbarHeight);
                if(_safariGlass)StartWallpaper.PaintToolbar(g,_wallpaperFrame,row,art,_palette,safariGlass:true);
                else StartWallpaper.PaintChrome(g,row,_palette,bottomEdge:true);
            }
            var panel=HasWallpaper?Rectangle.Inflate(SqueezedGlass(ClientRectangle),-5,-5):Rectangle.Inflate(ClientRectangle,-5,-5);
            if (panel.Width>=4 && panel.Height>=4) {
                using var glassShape=Pill(panel,16);
                var state=g.Save();
                g.SetClip(glassShape,CombineMode.Intersect);
                g.SetClip(new Rectangle(0,chromeHeight,Width,Height-chromeHeight),CombineMode.Intersect);
                StartWallpaper.PaintSoftWindow(g,_wallpaperFrame,ClientRectangle,art);
                g.Restore(state);
            }
        }
        if(_squeezeX>0 || _squeezeY>0) {
            if(!HasWallpaper){using var matte=new SolidBrush(ReduceBlueCast(_palette.Frame));g.FillRectangle(matte,ClientRectangle);}
            var saved=g.Save();
            g.InterpolationMode=InterpolationMode.Bilinear;
            var lens=SqueezedGlass(ClientRectangle);
            g.DrawImage(_glass,lens,0,0,Width,Height,GraphicsUnit.Pixel,_glassEdges);
            g.Restore(saved);
        }
        else g.DrawImageUnscaled(_glass,0,0);
    }
    // Tone down blue-biased material only, without changing its opacity,
    // wallpaper pixels, the shared toolbar palette, or colored utility icons.
    private static Color ReduceBlueCast(Color color,float remaining=.35f) {
        if(SystemInformation.HighContrast || color.B<=color.R || color.B<color.G) return color;
        int gray=(int)Math.Round(.2126*color.R+.7152*color.G+.0722*color.B);
        int neutral(int component)=>(int)Math.Round(gray+(component-gray)*remaining);
        return Color.FromArgb(color.A,neutral(color.R),neutral(color.G),neutral(color.B));
    }
    internal static bool CheckReducedBlueCastForFixture() {
        if(SystemInformation.HighContrast)return true;
        var sample=Color.FromArgb(49,32,105,239);
        var muted=ReduceBlueCast(sample);
        return muted.A==sample.A && muted.B-muted.R<=Math.Round((sample.B-sample.R)*.36) &&
            ReduceBlueCast(Color.FromArgb(48,48,48))==Color.FromArgb(48,48,48) &&
            ReduceBlueCast(Color.FromArgb(220,145,110))==Color.FromArgb(220,145,110);
    }
    private void RenderGlass(Graphics g)
    {
        var area=ClientRectangle;
        if(area.Width<3 || area.Height<3) return;
        if (!HasWallpaper) {
            using var matte=new SolidBrush(SystemInformation.HighContrast ? SystemColors.Window : ReduceBlueCast(_palette.Frame));
            g.FillRectangle(matte,area);
        }
        g.SmoothingMode=SmoothingMode.AntiAlias;
        var inset=LogicalToDeviceUnits(8);
        var surface=Rectangle.Inflate(area,-inset,-inset);
        if(surface.Width<4||surface.Height<4) return;
        using var path=Pill(surface,LogicalToDeviceUnits(20));
        if(!HasWallpaper && !SystemInformation.HighContrast && _art is { } art && art != HomeAppearance.Dark) {
            var state=g.Save();
            g.SetClip(path,CombineMode.Intersect);
            using var soft=new Bitmap(30,52);
            using (var optical=Graphics.FromImage(soft))
                StartWallpaper.Paint(optical,new Rectangle(0,0,86,52),new Rectangle(0,0,30,52),art);
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.DrawImage(soft,new Rectangle(0,0,area.Width,area.Height));
            g.Restore(state);
        }
        SavedGlassPaint.Shadow(g,surface,DeviceDpi,LogicalToDeviceUnits(20));
        using var body=new LinearGradientBrush(surface,
            SystemInformation.HighContrast?SystemColors.Window:Color.FromArgb(_art.HasValue ? (_palette.Light?151:190) : 241,ReduceBlueCast(_palette.Face)),
            SystemInformation.HighContrast?SystemColors.Window:Color.FromArgb(_art.HasValue ? (_palette.Light?178:225) : 252,ReduceBlueCast(_palette.Frame)),LinearGradientMode.Vertical);
        g.FillPath(body,path);
        using var edge=new Pen(SystemInformation.HighContrast?SystemColors.WindowText:ReduceBlueCast(Color.FromArgb(LiquidMaterial.OutlineAlpha(_palette.Light?102:60),219,230,248)));
        g.DrawPath(edge,path);
        if(!SystemInformation.HighContrast) {
            using var inner=Pill(Rectangle.Inflate(surface,-1,-1),LogicalToDeviceUnits(20)-1);
            SavedGlassPaint.Highlight(g,path,surface,_palette);
            SavedGlassPaint.Rim(g,inner,surface,_palette);
        }
    }
    private static GraphicsPath Pill(Rectangle rect,int radius)
    {
        var p=new GraphicsPath();
        int d=Math.Max(2,Math.Min(radius*2,Math.Min(rect.Width,rect.Height)));
        p.AddArc(rect.Left,rect.Top,d,d,180,90);p.AddArc(rect.Right-d,rect.Top,d,d,270,90);
        p.AddArc(rect.Right-d,rect.Bottom-d,d,d,0,90);p.AddArc(rect.Left,rect.Bottom-d,d,d,90,90);p.CloseFigure();
        return p;
    }

    // Fast slice path for tiny header controls (e.g. moving traffic lights)
    // so we never re-rasterize the 256x1080 frosted body for a 16x16 dot.
    internal void PaintHeaderAt(Graphics g,Point origin,Rectangle targetInParent)
    {
        var state=g.Save();
        g.TranslateTransform(-origin.X,-origin.Y);
        var local=new Rectangle(targetInParent.X+origin.X,targetInParent.Y+origin.Y,targetInParent.Width,targetInParent.Height);
        if(HasWallpaper && _art is { } art){
            int chromeHeight=Math.Clamp(_reservedTop,0,Height);
            int toolbarHeight=Math.Min(chromeHeight,Header.Height);
            StartWallpaper.PaintWindow(g,_wallpaperFrame,local,art);
            if(toolbarHeight>0)
                StartWallpaper.PaintToolbar(g,_wallpaperFrame,Rectangle.Intersect(local,new Rectangle(0,0,Width,toolbarHeight)),
                    art,_palette,bottomEdge:toolbarHeight==chromeHeight&&!_safariGlass,safariGlass:_safariGlass);
            if(_glass is null){
                _glass=new Bitmap(Width,Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using var cached=Graphics.FromImage(_glass);
                RenderGlass(cached);
            }
            if(_squeezeX>0 || _squeezeY>0){
                var lens=SqueezedGlass(ClientRectangle);
                g.SetClip(local,CombineMode.Intersect);
                g.InterpolationMode=InterpolationMode.Bilinear;
                g.DrawImage(_glass,lens,0,0,Width,Height,GraphicsUnit.Pixel,_glassEdges);
            } else {
                StartWallpaper.DrawRasterSlice(g,_glass,ClientRectangle,local);
            }
        } else {
            PaintSurface(g);
        }
        g.Restore(state);
    }

    // Transparent child HWNDs can copy unrelated sibling pixels on WinForms
    // during interactive resizes. Paint the same surface into each opaque HWND.
    internal void PaintAt(Graphics g,Point origin)
    {
        var state=g.Save();
        g.TranslateTransform(-origin.X,-origin.Y);
        PaintSurface(g);
        g.Restore(state);
    }

    private sealed class HeaderSurface : Panel
    {
        private readonly Sidechick _owner;
        internal HeaderSurface(Sidechick owner)
        {
            _owner=owner;
            SetStyle(ControlStyles.UserPaint|ControlStyles.Opaque|ControlStyles.AllPaintingInWmPaint|
                ControlStyles.OptimizedDoubleBuffer,true);
        }
        protected override void OnPaint(PaintEventArgs e){
            _owner.PaintAt(e.Graphics,Location);
            _owner.HeaderControlsPaint?.Invoke(e.Graphics);
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==WindowChrome.HitTestMessage) { m.Result=new IntPtr(-1); return; }
            base.WndProc(ref m);
        }
    }
    private sealed class RowSurface : FlowLayoutPanel
    {
        private readonly Sidechick _owner;
        internal RowSurface(Sidechick owner)
        {
            _owner=owner;
            SetStyle(ControlStyles.UserPaint|ControlStyles.Opaque|ControlStyles.AllPaintingInWmPaint|
                ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        }
        protected override void OnPaint(PaintEventArgs e) => _owner.PaintAt(e.Graphics,Location);
    }

    internal bool CheckSiteIconsForFixture(Tab tab)
    {
        if(SystemInformation.HighContrast)return true;
        if(!_tabRows.TryGetValue(tab,out var row) || row.Width<60)return false;
        // Isolated smoke fixture: a solid test favicon must appear in both
        // the existing tab control and its stable Sidebar row.
        var icon=new Bitmap(24,24);
        using(var g=Graphics.FromImage(icon))g.Clear(Color.FromArgb(5,220,70));
        tab.Strip.SetFavicon(icon);
        try{
            using var result=new Bitmap(row.Width,row.Height);
            row.DrawToBitmap(result,row.ClientRectangle);
            var c=result.GetPixel(row.LogicalToDeviceUnits(9+20+12),row.Height/2);
            return tab.Strip.FaviconCenterForFixture==Color.FromArgb(5,220,70) &&
                c.G>180 && c.R<50 && c.B<100;
        }finally{tab.Strip.SetFavicon(null);}
    }
    internal bool CheckOpaqueRowPaint()
    {
        if (_rows.Controls.OfType<Button>().FirstOrDefault(c=>c.Text=="Saved") is not { } row || row.Width<60 || row.Height<10) return false;
        using var actual=new Bitmap(row.Width,row.Height);
        using var expected=new Bitmap(row.Width,row.Height);
        var p=new Point(_rows.Left+row.Left,_rows.Top+row.Top);
        using (var g=Graphics.FromImage(expected)) PaintAt(g,p);
        using (var g=Graphics.FromImage(actual)) {
            g.Clear(Color.Magenta);
            var dc=g.GetHdc();
            try { WindowChrome.PaintPageClient(row.Handle,dc); }
            finally { g.ReleaseHdc(dc); }
        }
        for(int y=3;y<row.Height-3;y+=2) for(int x=row.Width*2/3;x<row.Width-4;x+=2) {
            var a=actual.GetPixel(x,y); var b=expected.GetPixel(x,y);
            if(Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B)>12) return false;
        }
        return true;
    }

    private sealed class SideRow : Button
    {
        private readonly Sidechick _owner;
        private string _icon;
        private bool _active;
        private readonly bool _muted;
        private readonly int _indent;
        private PointerTransition? _hover;
        private Tab? _siteTab;
        internal void BindSiteIcon(Tab tab){
            if(_siteTab!=null)_siteTab.Strip.SiteIconChanged-=RefreshSiteIcon;
            _siteTab=tab;tab.Strip.SiteIconChanged+=RefreshSiteIcon;
            Invalidate();
        }
        private void RefreshSiteIcon(){if(!IsDisposed)Invalidate();}
        protected override void Dispose(bool disposing)
        {
            if(disposing){
                _hover?.Dispose();
                if(_siteTab!=null)_siteTab.Strip.SiteIconChanged-=RefreshSiteIcon;
                _siteTab=null;
            }
            base.Dispose(disposing);
        }
        internal SideRow(Sidechick owner,string title,string icon,bool active,bool muted,int indent)
        {
            _owner=owner; _icon=icon; _active=active; _muted=muted; _indent=indent;
            SetStyle(ControlStyles.Opaque|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|
                ControlStyles.OptimizedDoubleBuffer,true);
            FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0;
            Text=title;AccessibleName=title;Cursor=Cursors.Hand;
            UseVisualStyleBackColor=false;
            MouseEnter+=(_,_)=>(_hover??=new(this)).MoveTo(1);
            MouseLeave+=(_,_)=>_hover?.MoveTo(0);
            GotFocus+=(_,_)=>Invalidate(); LostFocus+=(_,_)=>Invalidate();
        }
        internal void UpdateState(string title,string icon,bool active)
        {
            if (Text==title && _icon==icon && _active==active) return;
            _icon=icon;_active=active;
            if(Text!=title){Text=title;AccessibleName=title;}
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            var origin=Parent==_owner ? Location : new Point((Parent?.Left??0)+Left,(Parent?.Top??0)+Top);
            _owner.PaintAt(g,origin);
            var rect=Rectangle.Inflate(ClientRectangle,-1,-1);
            if(rect.Width<3 || rect.Height<3) return;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            bool current=_active && _indent>0;
            float hover=_hover?.Value??0;
            if(_active||hover>0||Focused) {
                using var shape=Pill(rect,7);
                SavedGlassPaint.Shadow(g,rect,DeviceDpi,7);
                // Safari's sidebar uses a neutral selected row with blue
                // utility symbols; retain the glass finish and keyboard focus.
                bool light=_owner.LightColors;
                Color selection=SystemInformation.HighContrast?SystemColors.Highlight:
                    Color.FromArgb(light?(current?38:31):(current?55:43),light?Color.Black:Color.White);
                using var brush=new SolidBrush(_active || Focused ? selection : ReduceBlueCast(LiquidMaterial.Hover(light,hover),.10f));
                g.FillPath(brush,shape);
                SavedGlassPaint.Highlight(g,shape,rect,_owner.Palette);
                SavedGlassPaint.Rim(g,shape,rect,_owner.Palette,Focused&&ShowFocusCues);
            }
            int left=LogicalToDeviceUnits(9+_indent), iconWidth=LogicalToDeviceUnits(24);
            Color color=!Enabled||_muted?_owner.Muted:_owner.Ink;
            if(SystemInformation.HighContrast&&(_active||hover>0||Focused)) color=SystemColors.HighlightText;
            const TextFormatFlags flags=TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine;
            if(_icon.Length>0) {
                if (_siteTab is {} site && !site.Strip.IsDisposed) {
                    int size=LogicalToDeviceUnits(14);
                    site.Strip.PaintSiteIcon(g,new Rectangle(left+(iconWidth-size)/2,(Height-size)/2,size,size),color,site.ShowsSharedStart);
                } else if (_icon is "monitor" or "book" or "glasses") {
                    var state=g.Save();
                    g.TranslateTransform(left+iconWidth/3f,Height/2f);
                    g.ScaleTransform(DeviceDpi/96f,DeviceDpi/96f);
                    var symbolInk=SystemInformation.HighContrast?color:_owner.LightColors?Color.FromArgb(0,122,255):Color.FromArgb(92,174,255);
                    using var pen=new Pen(symbolInk,1.35f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round};
                    if(_icon=="monitor"){
                        g.DrawRectangle(pen,-7,-6,14,10);g.DrawLine(pen,0,4,0,6);g.DrawLine(pen,-3,6,3,6);
                    }else if(_icon=="book"){
                        for(int side=-1;side<=1;side+=2){
                            g.DrawBezier(pen,0,-4,2*side,-6,5*side,-6,7*side,-5);
                            g.DrawBezier(pen,0,6,2*side,4,5*side,4,7*side,5);
                            g.DrawLine(pen,7*side,-5,7*side,5);
                        }
                        g.DrawLine(pen,0,-4,0,6);
                    }else{
                        g.DrawEllipse(pen,-8,-3,6,6);g.DrawEllipse(pen,2,-3,6,6);g.DrawArc(pen,-2,-1,4,4,180,180);
                    }
                    g.Restore(state);
                } else TextRenderer.DrawText(g,_icon,Font,new Rectangle(left,0,iconWidth,Height),color,flags);
                left+=iconWidth;
            }
            TextRenderer.DrawText(g,Text,Font,new Rectangle(left,0,Math.Max(1,Width-left-7),Height),color,flags);
        }
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing){_saved.Changed-=LibraryChanged;ClearGlass();_glassEdges.Dispose();_tips.Dispose();_menu.Dispose();}
        base.Dispose(disposing);
    }
}
