using System.Drawing.Drawing2D;

internal sealed class SaveDownloadSheet : Form
{
    private sealed record Place(string Title, string Path) { public override string ToString() => Title; }
    private sealed record Entry(string Path, bool Folder) {
        public override string ToString() => System.IO.Path.GetFileName(Path);
    }

    private readonly TextBox _name, _tags, _location;
    private readonly Label _nameLabel, _tagsLabel, _whereLabel;
    private readonly GlassSettingsChoice _compactWhere;
    private readonly Panel _side;
    private readonly WhereExpandButton _expand;
    private readonly GlassSettingsButton _go, _newFolder, _cancel, _save;
    private bool _expanded, _navigating;
    private int _titleHeight;
    internal IReadOnlyList<string> Tags { get; private set; } = [];
    private readonly Label _status;
    private readonly ListBox _favorites, _files;
    private readonly GlassSettingsButton _back, _up;
    private readonly Stack<string> _history = new();
    private readonly ChromePalette _palette;
    private string _folder = "";
    private int _listing;
    private bool _choosingPlace;
    internal string? Target { get; private set; }
    internal bool ReplaceExisting { get; private set; }

    internal SaveDownloadSheet(string name, string folder, ChromePalette palette)
    {
        bool hc = SystemInformation.HighContrast;
        _palette = hc ? ChromePalette.Default : palette.Light
            ? palette with { Frame = Color.FromArgb(246,246,247), Face = Color.White }
            : palette with { Frame = Color.FromArgb(31,31,32), Face = Color.FromArgb(25,25,26) };
        Text = "Save Download";
        ClientSize = new Size(458,165);
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9);
        BackColor = _palette.Frame;
        ForeColor = _palette.Ink;
        Color sidebar = hc ? SystemColors.Window : palette.Light ? Color.FromArgb(234,234,236) : Color.FromArgb(42,42,43);
        Label LabelAt(string text, int x, int y, int w) => new() {
            Text=text, Bounds=new Rectangle(x,y,w,26), TextAlign=ContentAlignment.MiddleLeft, UseMnemonic=false
        };
        _nameLabel = LabelAt("Save As:",0,0,0);
        _tagsLabel = LabelAt("Tags:",0,0,0);
        _whereLabel = LabelAt("Where:",0,0,0);
        foreach(var label in new[]{_nameLabel,_tagsLabel,_whereLabel}) label.TextAlign=ContentAlignment.MiddleRight;
        _name = Field("Save As", name, Rectangle.Empty,0);
        _tags = Field("Tags","",Rectangle.Empty,1);
        _tags.MaxLength=300;
        _tags.PlaceholderText="Optional, separated by commas";
        _tags.AccessibleDescription="Tags stay in Scarfari’s Downloads list for this session.";
        _compactWhere = new GlassSettingsChoice {
            Compact=true,AccessibleName="Where",
            BackColor=_palette.Face,ForeColor=_palette.Ink,TabIndex=2
        };
        _compactWhere.SelectionChangeCommitted+=(_,_)=>{
            if(_compactWhere.SelectedItem is Place place)_=NavigateAsync(place.Path);
        };
        _expand=new WhereExpandButton { AccessibleName="Show file browser", TabIndex=3 };
        _expand.Click+=async (_,_)=>await ToggleExpandedAsync();
        _location = Field("Current folder", "", new Rectangle(187,49,403,26),2);
        _location.KeyDown += (_,e) => {
            if(e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress=true;
            _ = NavigateAsync(_location.Text);
        };
        _back = ButtonAt("‹","Back",97,46,40,(_,_)=> { if(_history.TryPop(out var dir)) _=NavigateAsync(dir,false); });
        _up = ButtonAt("↑","Enclosing folder",141,46,40,(_,_)=> { if(Path.GetDirectoryName(_folder) is { } dir) _=NavigateAsync(dir); });
        _go=ButtonAt("Go","Go to folder",595,46,38,(_,_)=>_=NavigateAsync(_location.Text));
        _side = new Panel { Bounds=new Rectangle(17,89,157,257), BackColor=sidebar, TabIndex=4 };
        var locations=LabelAt("Favorites",13,3,130);
        locations.ForeColor=_palette.Muted;
        _favorites = MakeList(sidebar,new Rectangle(5,32,147,220),"Favorite folders");
        _favorites.TabIndex=0;
        _side.Controls.AddRange([locations,_favorites]);
        AddPlace("Desktop",Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        AddPlace("Documents",Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        AddPlace("Downloads",DownloadFolder());
        AddPlace("Home",Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        foreach(var drive in DriveInfo.GetDrives().Where(x=>x.DriveType is DriveType.Fixed or DriveType.Removable))
            AddPlace(drive.Name,drive.RootDirectory.FullName,checkExists:false);
        _favorites.SelectedIndexChanged+=(_,_)=> {
            if(!_choosingPlace && _favorites.SelectedItem is Place p) _=NavigateAsync(p.Path);
        };
        _files=MakeList(_palette.Face,new Rectangle(183,89,450,257),"Files and folders");
        _files.TabIndex=5;
        _files.DoubleClick+=(_,_)=>OpenEntry();
        _files.KeyDown+=(_,e)=>{
            if(e.KeyCode!=Keys.Enter)return;
            e.SuppressKeyPress=true;
            OpenEntry();
        };
        _status=LabelAt("",17,351,616);
        _status.ForeColor=_palette.Muted;
        _status.AutoEllipsis=true;
        _newFolder=ButtonAt("New Folder…","New Folder",15,377,116,(_,_)=>CreateFolder());
        _cancel=ButtonAt("Cancel","Cancel",448,377,87,(_,_)=>CancelDownload());
        _save=ButtonAt("Save","Save",543,377,91,(_,_)=>TrySave(),primary:true);
        _newFolder.TabIndex=6; _cancel.TabIndex=7; _save.TabIndex=8; _go.TabIndex=3; _back.TabIndex=9; _up.TabIndex=10;
        Controls.AddRange([_nameLabel,_tagsLabel,_whereLabel,_name,_tags,_compactWhere,_expand,
            _location,_back,_up,_go,_side,_files,_status,_newFolder,_cancel,_save]);
        _save.Enabled=false;
        AcceptButton=_save;
        CancelButton=_cancel;
        SetExpanded(false);
        int clientHeight=ClientSize.Height;
        ScarfariDialog.Attach(this);
        _titleHeight=ClientSize.Height-clientHeight;
        Shown+=(_,_)=>{
            _name.Focus();
            SelectFileStem();
            if(_folder.Length==0 && !_navigating)_=NavigateAsync(folder);
        };
    }

    // This is a separate accessible Button, not part of the destination ComboBox.
    // Its neutral compact material matches Settings' small choices and its chevron
    // denotes whether the file browser (not the place list) will be expanded.
    private sealed class WhereExpandButton : Button
    {
        private bool _expanded, _hot, _down;
        internal WhereExpandButton()
        {
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|
                ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            FlatStyle=FlatStyle.Flat;
            FlatAppearance.BorderSize=1;
            UseVisualStyleBackColor=false;
            UseMnemonic=false;
            Expanded=false;
        }
        [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool Expanded
        {
            get=>_expanded;
            set {
                _expanded=value;
                // Native text remains meaningful in Windows high contrast.
                Text=value ? "▲" : "▼";
                AccessibleName=value ? "Hide file browser" : "Show file browser";
                AccessibleDescription=value ? "Collapse the expanded folder and file list." : "Expand the save sheet to choose a folder.";
                Invalidate();
            }
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);_hot=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);_hot=false;_down=false;Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);_down=e.Button==MouseButtons.Left;Invalidate();}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);_down=false;Invalidate();}
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);_down=false;Invalidate();}
        protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);Invalidate();}
        protected override void OnPaint(PaintEventArgs e)
        {
            if(SystemInformation.HighContrast){base.OnPaint(e);return;}
            var background=Parent?.BackColor ?? SystemColors.Window;
            e.Graphics.Clear(background);
            var bounds=Rectangle.Inflate(ClientRectangle,-1,-1);
            if(bounds.Width<4 || bounds.Height<4)return;
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            bool light=background.GetBrightness()>.5f;
            var baseFill=light?Color.FromArgb(226,226,226):Color.FromArgb(48,48,48);
            var fillColor=Enabled&&(_hot||_down)
                ? ChromePalette.Mix(baseFill,light?Color.Black:Color.White,_down?.14f:.09f) : baseFill;
            var ink=light?(Enabled?Color.FromArgb(25,25,25):Color.FromArgb(87,87,87)):
                Enabled?Color.FromArgb(242,242,242):Color.FromArgb(172,172,172);
            using var path=SafariSearchPopup.Round(bounds,LogicalToDeviceUnits(5));
            using(var fill=new SolidBrush(fillColor))e.Graphics.FillPath(fill,path);
            if(Focused && ShowFocusCues){
                using var focus=new Pen(light?Color.FromArgb(0,102,211):Color.FromArgb(32,150,220),1.4f);
                e.Graphics.DrawPath(focus,path);
            }
            float x=Width*.5f,y=Height*.5f,d=LogicalToDeviceUnits(4),h=LogicalToDeviceUnits(2);
            using var chevron=new Pen(ink,Math.Max(1.3f,LogicalToDeviceUnits(1))){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
            float direction=_expanded?-1f:1f;
            e.Graphics.DrawLines(chevron,[new PointF(x-d,y-direction*h),new PointF(x,y+direction*h),new PointF(x+d,y-direction*h)]);
        }
    }

    private async Task ToggleExpandedAsync()
    {
        SetExpanded(!_expanded);
        if(_expanded && _folder.Length!=0 && !_navigating)await NavigateAsync(_folder,false);
    }

    private void SelectFileStem() => _name.Select(0,Path.GetFileNameWithoutExtension(_name.Text).Length);
    private void CancelDownload() => DialogResult=DialogResult.Cancel;

    private void SetExpanded(bool expanded)
    {
        _expanded=expanded;
        SuspendLayout();
        try {
            int S(int value) => LogicalToDeviceUnits(value);
            void Box(Control c,int x,int y,int w,int h) => c.SetBounds(S(x),S(y),S(w),S(h));
            ClientSize=new Size(S(expanded?650:458),S(expanded?445:165)+_titleHeight);
            Box(_nameLabel,15,11,74,25); Box(_tagsLabel,15,45,74,25); Box(_whereLabel,15,79,74,25);
            Box(_name,97,12,expanded?536:343,26); Box(_tags,97,46,expanded?536:343,26);
            _compactWhere.ItemHeight=S(20);
            Box(_compactWhere,97,80,306,26);
            Box(_expand,expanded?603:410,80,30,26);
            _expand.Expanded=expanded;
            _compactWhere.Visible=!expanded;
            foreach(var item in new Control[]{_location,_back,_up,_go,_side,_files,_newFolder})item.Visible=expanded;
            Box(_back,97,77,40,29); Box(_up,141,77,40,29);
            Box(_location,187,80,366,26); Box(_go,559,77,38,29);
            Box(_side,17,122,157,257); Box(_files,183,122,450,257);
            Box(_status,17,expanded?384:108,expanded?616:423,22);
            Box(_newFolder,15,410,116,29);
            Box(_cancel,expanded?448:265,expanded?410:133,87,26);
            Box(_save,expanded?543:360,expanded?410:133,80,26);
            if(!expanded)_location.Text=_folder;
            if(Visible) {
                var work=Screen.FromRectangle(Bounds).WorkingArea;
                Left=Math.Clamp(Left,work.Left,Math.Max(work.Left,work.Right-Width));
                Top=Math.Clamp(Top,work.Top,Math.Max(work.Top,work.Bottom-Height));
            }
        } finally { ResumeLayout(true); }
    }

    private void RefreshCompactWhere()
    {
        _compactWhere.Items.Clear();
        var places=_favorites.Items.Cast<Place>().ToList();
        if(_folder.Length!=0 && !places.Any(p=>string.Equals(p.Path,_folder,StringComparison.OrdinalIgnoreCase))) {
            string name=Path.GetFileName(Path.TrimEndingDirectorySeparator(_folder));
            places.Insert(0,new Place(name.Length==0?_folder:name,_folder));
        }
        _compactWhere.Items.AddRange(places.Cast<object>().ToArray());
        _compactWhere.SelectedItem=places.Find(p=>string.Equals(p.Path,_folder,StringComparison.OrdinalIgnoreCase));
    }

    internal static string[] NormalizeTags(string value) => value.Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)
        .Select(label=>new string(label.Where(c=>!char.IsControl(c) && char.GetUnicodeCategory(c)!=System.Globalization.UnicodeCategory.Format)
            .Take(36).ToArray()).Trim())
        .Where(label=>label.Length!=0).Distinct(StringComparer.CurrentCultureIgnoreCase).Take(8).ToArray();

    internal static string DownloadFolder()
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads");
        return Directory.Exists(folder) ? folder : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    }

    private TextBox Field(string label,string value,Rectangle bounds,int tab) => new() {
        Text=value, Bounds=bounds, AccessibleName=label, TabIndex=tab, ForeColor=_palette.Ink,
        BackColor=_palette.Face, BorderStyle=BorderStyle.FixedSingle
    };

    private GlassSettingsButton ButtonAt(string caption,string label,int x,int y,int w,EventHandler click,bool primary=false)
    {
        var button=new GlassSettingsButton{Text=caption,AccessibleName=label,Bounds=new Rectangle(x,y,w,29),Primary=primary};
        button.Click+=click;
        return button;
    }

    private ListBox MakeList(Color color,Rectangle bounds,string name)
    {
        var list=new ListBox { Bounds=bounds, AccessibleName=name, DrawMode=DrawMode.OwnerDrawFixed, ItemHeight=25,
            BackColor=color, ForeColor=_palette.Ink, BorderStyle=BorderStyle.None, IntegralHeight=false };
        list.DrawItem+=(_,e)=>{
            if(e.Index<0 || e.Index>=list.Items.Count)return;
            bool selected=(e.State&DrawItemState.Selected)!=0;
            bool hc=SystemInformation.HighContrast;
            var ink=selected ? Color.White : _palette.Ink;
            if(hc && selected)ink=SystemColors.HighlightText;
            using(var b=new SolidBrush(list.BackColor))e.Graphics.FillRectangle(b,e.Bounds);
            var row=Rectangle.Inflate(e.Bounds,-3,-1);
            if(selected){
                using var fill=new SolidBrush(hc?SystemColors.Highlight:Color.FromArgb(0,92,191));
                using var shape=SafariSearchPopup.Round(row,4);
                e.Graphics.FillPath(fill,shape);
            }
            object item=list.Items[e.Index]!;
            bool folder=item is not Entry entry || entry.Folder;
            int x=row.Left+8,y=row.Top+(row.Height-13)/2;
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            using var icon=new Pen(selected || hc ? ink : _palette.Light ? Color.FromArgb(39,106,176) : Color.FromArgb(111,180,247),1.25f);
            if(folder)
                e.Graphics.DrawPolygon(icon,(Point[])[new Point(x,y+2),new Point(x+5,y+2),new Point(x+7,y+4),new Point(x+15,y+4),new Point(x+15,y+12),new Point(x,y+12)]);
            else if(item is not Entry fileEntry || !DownloadFileIcons.Paint(e.Graphics,fileEntry.Path,new Rectangle(x,row.Top+(row.Height-19)/2,17,19)))
                e.Graphics.DrawPolygon(icon,(Point[])[new Point(x+3,y),new Point(x+10,y),new Point(x+14,y+4),new Point(x+14,y+13),new Point(x+3,y+13)]);
            TextRenderer.DrawText(e.Graphics,item.ToString(),list.Font,new Rectangle(x+24,row.Top,Math.Max(1,row.Right-x-31),row.Height),ink,
                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            if(list.Focused && selected)e.DrawFocusRectangle();
        };
        return list;
    }

    private void AddPlace(string title,string? path,bool checkExists=true)
    {
        if(!string.IsNullOrWhiteSpace(path) && (!checkExists || Directory.Exists(path))) _favorites.Items.Add(new Place(title,path));
    }

    internal static bool IsLocalPath(string path) =>
        path.Length>=3 && char.IsAsciiLetter(path[0]) && path[1]==':' && path[2]=='\\' && !path.AsSpan(2).Contains(':');

    private async Task NavigateAsync(string path,bool record=true)
    {
        string next;
        try{
            string entered=path.Trim();
            if(!IsLocalPath(entered.Replace('/','\\')))throw new ArgumentException();
            next=Path.GetFullPath(entered);
        }catch(ArgumentException){_status.Text="Enter a folder on a drive, such as C:\\Downloads.";return;}
        catch(NotSupportedException){_status.Text="This folder path is not supported.";return;}
        int request=++_listing;
        _navigating=true;
        _save.Enabled=false;
        _status.Text="Loading folder.";
        bool showListing=_expanded;
        try{
            var result=await Task.Run(()=> {
                if(!Directory.Exists(next))throw new DirectoryNotFoundException();
                if(!showListing)return Array.Empty<Entry>();
                var items=Directory.EnumerateFileSystemEntries(next,"*",new EnumerationOptions{
                    RecurseSubdirectories=false,IgnoreInaccessible=false,
                    AttributesToSkip=FileAttributes.Hidden|FileAttributes.System
                }).Take(2001).Select(p=>new Entry(p,Directory.Exists(p))).OrderByDescending(e=>e.Folder)
                    .ThenBy(e=>e.ToString(),StringComparer.CurrentCultureIgnoreCase).ToArray();
                return items;
            });
            if(IsDisposed || Disposing || request!=_listing || DialogResult!=DialogResult.None)return;
            if(record && _folder.Length!=0 && !string.Equals(_folder,next,StringComparison.OrdinalIgnoreCase))_history.Push(_folder);
            _folder=next; _location.Text=next; RefreshCompactWhere();
            _back.Enabled=_history.Count>0;_up.Enabled=Path.GetDirectoryName(next)!=null;
            _choosingPlace=true;
            try {
                _favorites.SelectedIndex=-1;
                for(int i=0;i<_favorites.Items.Count;i++)
                    if(_favorites.Items[i] is Place p && string.Equals(p.Path,next,StringComparison.OrdinalIgnoreCase)){_favorites.SelectedIndex=i;break;}
            } finally { _choosingPlace=false; }
            _files.BeginUpdate();
            try {_files.Items.Clear();_files.Items.AddRange(result.Take(2000).Cast<object>().ToArray());}
            finally {_files.EndUpdate();}
            if(_expanded && !showListing){_=NavigateAsync(next,false);return;}
            _status.Text=!showListing?"":result.Length==0?"This folder is empty.":result.Length>2000?"Showing the first 2,000 items. Enter a folder path to go there directly.":"";
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or NotSupportedException){
            if(!IsDisposed && !Disposing && request==_listing) {
                _status.Text="Couldn't open that folder. Choose another location.";
                RefreshCompactWhere();
            }
        }finally{
            if(!IsDisposed && !Disposing && request==_listing){_navigating=false; _save.Enabled=_folder.Length!=0;}
        }
    }

    private void OpenEntry()
    {
        if(_files.SelectedItem is not Entry entry)return;
        if(entry.Folder)_=NavigateAsync(entry.Path);
        else{_name.Text=entry.ToString();_name.Focus();_name.SelectAll();}
    }

    internal static bool TryTarget(string folder,string name,out string path)
    {
        path="";
        if(!IsLocalPath(folder) || !DownloadFileNamePolicy.Valid(name))
            return false;
        path=Path.Combine(folder,name);
        return true;
    }

    private enum CollisionChoice { Cancel, Rename, Replace }

    // Inspect every candidate rather than trusting File.Exists (which hides access errors).
    // The final download still uses an atomic no-overwrite move for Rename.
    private static string? NextAvailableTarget(string folder,string filename)
    {
        string extension=Path.GetExtension(filename), stem=Path.GetFileNameWithoutExtension(filename);
        if(stem.Length==0){stem=filename;extension="";}
        long first=1;
        int separator=stem.LastIndexOf('_');
        if(separator>0 && long.TryParse(stem.AsSpan(separator+1),System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,out long previous) && previous>0 && previous<long.MaxValue-10000){
            stem=stem[..separator];
            first=previous+1;
        }
        for(long n=first;n<first+10000;n++){
            string suffix="_"+n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            int limit=255-extension.Length-suffix.Length;
            if(limit<1)return null;
            string shortStem=stem.Length>limit?stem[..limit]:stem;
            if(shortStem.Length>0 && char.IsHighSurrogate(shortStem[^1]))shortStem=shortStem[..^1];
            if(shortStem.Length==0 || !TryTarget(folder,shortStem+suffix+extension,out var candidate))return null;
            try { _=File.GetAttributes(candidate); }
            catch(FileNotFoundException){return candidate;}
        }
        return null;
    }

    private void TrySave(Func<string,string?,CollisionChoice>? chooseCollision=null)
    {
        if(_navigating)return;
        if(_expanded && !string.Equals(_location.Text,_folder,StringComparison.OrdinalIgnoreCase)){
            _status.Text="Choose Go to open that folder before saving.";return;
        }
        if(!TryTarget(_folder,_name.Text,out var path)){
            _status.Text="Enter a valid file name without slashes or reserved characters.";
            _name.Focus();return;
        }
        try{
            if(!Directory.Exists(_folder)){_status.Text="Choose an available folder.";return;}
            bool replace=false;
            try{
                var attributes=File.GetAttributes(path);
                if((attributes&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0){
                    _status.Text="Choose a different name. This one belongs to a folder or link.";return;
                }
                replace=true;
            }catch(FileNotFoundException){}
            if(replace){
                string? renamed=NextAvailableTarget(_folder,_name.Text);
                var choice=(chooseCollision??AskCollision)(Path.GetFileName(path),renamed is null?null:Path.GetFileName(renamed));
                if(choice==CollisionChoice.Cancel)return;
                if(choice==CollisionChoice.Rename){
                    // Recheck after the modal closes. Do not enable overwrite for a renamed target.
                    renamed=NextAvailableTarget(_folder,_name.Text);
                    if(renamed is null){_status.Text="Choose another file name.";return;}
                    path=renamed;
                    _name.Text=Path.GetFileName(path);
                    replace=false;
                }else if(choice!=CollisionChoice.Replace)return;
            }
            Tags=NormalizeTags(_tags.Text); ReplaceExisting=replace;
            Target=path;
            DialogResult=DialogResult.OK;
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or NotSupportedException){
            _status.Text="Couldn’t use that file name or location.";
        }
    }

    private void CreateFolder()
    {
        if(_folder.Length==0 || !string.Equals(_location.Text,_folder,StringComparison.OrdinalIgnoreCase))return;
        if(Ask("New Folder","Name:","Create",true) is not { } name)return;
        if(!TryTarget(_folder,name,out string path)){_status.Text="Enter a valid folder name.";return;}
        try{
            if(Directory.Exists(path) || File.Exists(path)){_status.Text="An item with that name already exists.";return;}
            Directory.CreateDirectory(path);
            _=NavigateAsync(path);
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or NotSupportedException){
            _status.Text="Couldn’t create a folder here.";
        }
    }

    private CollisionChoice AskCollision(string filename,string? renamed)
    {
        using var dialog=CreateCollisionDialog(filename,renamed);
        return dialog.ShowDialog(this) switch {
            DialogResult.Yes=>CollisionChoice.Rename,
            DialogResult.No=>CollisionChoice.Replace,
            _=>CollisionChoice.Cancel
        };
    }

    private Form CreateCollisionDialog(string filename,string? renamed)
    {
        var dialog=new Form {Text="File Already Exists",ClientSize=new Size(420,148),
            StartPosition=FormStartPosition.CenterParent,Font=Font,BackColor=BackColor,ForeColor=ForeColor};
        var label=new Label{Text="A file named \""+filename+"\" already exists in this folder.",
            Bounds=new Rectangle(18,9,384,47),UseMnemonic=false,AutoEllipsis=true};
        var detail=new Label{Text=renamed is null?"Choose Replace to overwrite the existing file.":"Rename will save as \""+renamed+"\".",
            Bounds=new Rectangle(18,58,384,36),UseMnemonic=false,AutoEllipsis=true};
        var cancel=ButtonAt("Cancel","Cancel",101,105,94,(_,_)=>dialog.DialogResult=DialogResult.Cancel);
        var rename=ButtonAt("Rename","Rename and keep both files",201,105,96,(_,_)=>dialog.DialogResult=DialogResult.Yes,primary:true);
        rename.Enabled=renamed is not null;
        var replace=ButtonAt("Replace","Replace existing file",303,105,99,(_,_)=>dialog.DialogResult=DialogResult.No);
        cancel.TabIndex=0;rename.TabIndex=1;replace.TabIndex=2;
        dialog.Controls.AddRange([label,detail,cancel,rename,replace]);
        dialog.AcceptButton=cancel;dialog.CancelButton=cancel;
        dialog.Shown+=(_,_)=>cancel.Focus();
        ScarfariDialog.Attach(dialog);
        return dialog;
    }

    private string? Ask(string title,string message,string action,bool input)
    {
        using var dialog=new Form { Text=title, ClientSize=new Size(395,input?122:100),
            StartPosition=FormStartPosition.CenterParent, Font=Font, BackColor=BackColor, ForeColor=ForeColor };
        var label=new Label{Text=message,Location=new Point(18,9),Size=new Size(359,27),UseMnemonic=false};
        var field=Field("Folder name","",new Rectangle(18,40,359,25),0);
        int y=input?81:58;
        var cancel=ButtonAt("Cancel","Cancel",183,y,91,(_,_)=>dialog.DialogResult=DialogResult.Cancel);
        var ok=ButtonAt(action,action,279,y,98,(_,_)=>dialog.DialogResult=DialogResult.OK,primary:true);
        dialog.Controls.AddRange([label,cancel,ok]);
        if(input)dialog.Controls.Add(field);
        dialog.AcceptButton=input?ok:cancel;
        dialog.CancelButton=cancel;
        dialog.Shown+=(_,_)=>{if(input)field.Focus();else cancel.Focus();};
        ScarfariDialog.Attach(dialog);
        try {return dialog.ShowDialog(this)==DialogResult.OK?input?field.Text:"":null;}
        finally {if(!input)field.Dispose();}
    }


    internal static bool RunFixture(string report)
    {
        string baseFolder=Path.Combine(Path.GetDirectoryName(report)!,"save-fixture-"+Guid.NewGuid().ToString("N"));
        var sub=Directory.CreateDirectory(Path.Combine(baseFolder,"Nested"));
        var existing=Path.Combine(baseFolder,"existing.txt");
        File.WriteAllText(existing,"keep");
        try {
            using var sheet=new SaveDownloadSheet("photo.png",baseFolder,ChromePalette.Default);
            using var cancel=new SaveDownloadSheet("unused.txt",baseFolder,ChromePalette.Home);
            using var loop=new ApplicationContext();
            using var timer=new System.Windows.Forms.Timer { Interval=1 };
            string? failure=null;
            sheet.CreateControl();
            cancel.CreateControl();
            timer.Tick+=async (_,_)=>{
                timer.Stop();
                try {
                    await sheet.NavigateAsync(baseFolder);
                    int compactWidth=sheet.ClientSize.Width, compactHeight=sheet.ClientSize.Height;
                    bool compact=!sheet._expanded && sheet._files.Items.Count==0 &&
                        sheet._compactWhere.SelectedItem is Place initial && initial.Path==baseFolder &&
                        sheet._nameLabel.Text=="Save As:" && sheet._tagsLabel.Text=="Tags:" && sheet._whereLabel.Text=="Where:" &&
                        sheet.AcceptButton==sheet._save && sheet.CancelButton==sheet._cancel &&
                        sheet._compactWhere.Compact && sheet._compactWhere.DropDownStyle==ComboBoxStyle.DropDownList &&
                        !sheet._expand.Expanded && sheet._expand.AccessibleName=="Show file browser" &&
                        sheet._expand.Top==sheet._compactWhere.Top && Math.Abs(sheet._expand.Height-sheet._compactWhere.Height)<=3;
                    if(!compact)throw new InvalidOperationException("The compact sheet or destination didn't initialize.");
                    sheet.SelectFileStem();
                    if(sheet._name.SelectionLength!=5)throw new InvalidOperationException("The suggested filename stem wasn't selected.");
                    string[] bad=["..","../escape","nested\\x","name:stream","NUL.txt","COM1.txt","tail.","tail "];
                    if(!DownloadFileNamePolicy.Check() || bad.Any(n=>TryTarget(baseFolder,n,out _)) || TryTarget(@"\\server\share","x",out _) ||
                        sheet.FormBorderStyle!=FormBorderStyle.None || sheet._favorites.Items.Count==0)
                        throw new InvalidOperationException("Unsafe filenames or document chrome were accepted.");
                    sheet._tags.Text=" Work, project, work, ";
                    await sheet.ToggleExpandedAsync();
                    if(!sheet._expanded || sheet.ClientSize.Width<=compactWidth || sheet.ClientSize.Height<=compactHeight ||
                        sheet._files.Items.Count!=2 || !Equals(sheet._files.Items[0]?.ToString(),"Nested") ||
                        !sheet._expand.Expanded || sheet._expand.AccessibleName!="Hide file browser")
                        throw new InvalidOperationException("The expanded file browser didn't list the destination.");
                    await sheet.NavigateAsync(sub.FullName);
                    if(!sheet._up.Enabled || !sheet._back.Enabled || sheet._folder!=sub.FullName)
                        throw new InvalidOperationException("Folder navigation did not commit.");
                    sheet._name.Text="Nested";
                    await sheet.NavigateAsync(baseFolder);
                    sheet.TrySave();
                    if(sheet.DialogResult!=DialogResult.None || sheet.Target is not null)
                        throw new InvalidOperationException("A folder was accepted as a file.");
                    await sheet.ToggleExpandedAsync();
                    if(sheet._expanded || sheet._tags.Text!=" Work, project, work, " ||
                        sheet._compactWhere.SelectedItem is not Place current || current.Path!=baseFolder ||
                        sheet._expand.Expanded || sheet._expand.AccessibleName!="Show file browser")
                        throw new InvalidOperationException("Collapse did not preserve fields and destination.");
                    foreach(var filename in new[]{"file.pdf","file_1.pdf","file_3.pdf","report.final.pdf","report.final_1.pdf","archive.tar.gz","README"})
                        File.WriteAllText(Path.Combine(sub.FullName,filename),"keep");
                    Directory.CreateDirectory(Path.Combine(sub.FullName,"file_2.pdf"));
                    if(NextAvailableTarget(sub.FullName,"file.pdf")!=Path.Combine(sub.FullName,"file_4.pdf") ||
                        NextAvailableTarget(sub.FullName,"file_3.pdf")!=Path.Combine(sub.FullName,"file_4.pdf") ||
                        NextAvailableTarget(sub.FullName,"report.final.pdf")!=Path.Combine(sub.FullName,"report.final_2.pdf") ||
                        NextAvailableTarget(sub.FullName,"archive.tar.gz")!=Path.Combine(sub.FullName,"archive.tar_1.gz") ||
                        NextAvailableTarget(sub.FullName,"README")!=Path.Combine(sub.FullName,"README_1"))
                        throw new InvalidOperationException("Renaming did not skip occupied candidates or preserve the extension.");
                    File.Delete(Path.Combine(sub.FullName,"file_1.pdf"));
                    if(NextAvailableTarget(sub.FullName,"file.pdf")!=Path.Combine(sub.FullName,"file_1.pdf"))
                        throw new InvalidOperationException("Renaming didn't choose the first available suffix.");
                    foreach(var palette in new[]{ChromePalette.Default,ChromePalette.Home}){
                        using var collision=new SaveDownloadSheet("file.pdf",sub.FullName,palette);
                        collision.CreateControl();
                        await collision.NavigateAsync(sub.FullName);
                        using var dialog=collision.CreateCollisionDialog("file.pdf","file_1.pdf");
                        var buttons=dialog.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<GlassSettingsButton>()).ToArray();
                        if(!buttons.Select(b=>b.Text).SequenceEqual(new[]{"Cancel","Rename","Replace"}) ||
                            dialog.AcceptButton!=dialog.CancelButton || dialog.BackColor!=collision.BackColor ||
                            dialog.ForeColor!=collision.ForeColor || dialog.FormBorderStyle!=FormBorderStyle.None)
                            throw new InvalidOperationException("Collision dialog styling, actions or safe default were wrong.");
                        collision.TrySave((_,_)=>CollisionChoice.Cancel);
                        if(collision.Target!=null || collision.DialogResult!=DialogResult.None || collision.ReplaceExisting)
                            throw new InvalidOperationException("Cancel approved a collision.");
                        collision.TrySave((filename,renamed)=>{
                            if(filename!="file.pdf" || renamed!="file_1.pdf")throw new InvalidOperationException("Incorrect rename suggestion.");
                            return CollisionChoice.Rename;
                        });
                        if(collision.Target!=Path.Combine(sub.FullName,"file_1.pdf") || collision.DialogResult!=DialogResult.OK || collision.ReplaceExisting)
                            throw new InvalidOperationException("Rename approved overwrite or the wrong path.");
                        using var replaceSheet=new SaveDownloadSheet("file.pdf",sub.FullName,palette);
                        replaceSheet.CreateControl();
                        await replaceSheet.NavigateAsync(sub.FullName);
                        replaceSheet.TrySave((_,_)=>CollisionChoice.Replace);
                        if(replaceSheet.Target!=Path.Combine(sub.FullName,"file.pdf") || replaceSheet.DialogResult!=DialogResult.OK || !replaceSheet.ReplaceExisting)
                            throw new InvalidOperationException("Explicit Replace did not approve the selected filename.");
                        if(File.ReadAllText(Path.Combine(sub.FullName,"file.pdf"))!="keep")
                            throw new InvalidOperationException("Save sheet modified an existing file before transfer.");
                    }
                    sheet._name.Text="photo.png";
                    sheet.TrySave();
                    cancel.CancelDownload();
                    if(cancel.DialogResult!=DialogResult.Cancel || cancel.Target!=null ||
                        sheet.DialogResult!=DialogResult.OK || sheet.Target!=Path.Combine(baseFolder,"photo.png") ||
                        !sheet.Tags.SequenceEqual(new[]{"Work","project"}) || sheet.ReplaceExisting || File.ReadAllText(existing)!="keep")
                        throw new InvalidOperationException("Save, tags, or Cancel returned the wrong result.");
                } catch(Exception e) { failure=e.ToString(); }
                finally { loop.ExitThread(); }
            };
            timer.Start();
            Application.Run(loop); // exercise the sheet logic without showing or activating any window
            File.WriteAllText(report,failure is null
                ? "PASS: compact Save As, Tags, Settings-style Where and aligned expand button; accessible expand/collapse; real folder listing/navigation; invalid path/name rejection; directory collision; Rename with reserved names/gaps/multipart names; dark/light collision dialogs; explicit Replace; Save target and normalized tags; Cancel leaves files unchanged."
                : "FAIL: "+failure);
            return failure is null;
        } finally {
            File.Delete(existing);
            foreach(var filename in new[]{"file.pdf","file_1.pdf","file_3.pdf","report.final.pdf","report.final_1.pdf","archive.tar.gz","README"})
                File.Delete(Path.Combine(sub.FullName,filename));
            string occupied=Path.Combine(sub.FullName,"file_2.pdf");
            if(Directory.Exists(occupied))Directory.Delete(occupied);
            Directory.Delete(sub.FullName);
            Directory.Delete(baseFolder);
        }
    }
}
