using System.Drawing.Drawing2D;

internal sealed class SaveDownloadSheet : Form
{
    private sealed record Place(string Title, string Path) { public override string ToString() => Title; }
    private sealed record Entry(string Path, bool Folder) {
        public override string ToString() => System.IO.Path.GetFileName(Path);
    }

    private readonly TextBox _name, _location;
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
        ClientSize = new Size(650,411);
        StartPosition = FormStartPosition.CenterParent;
        Font = new Font("Segoe UI", 9);
        BackColor = _palette.Frame;
        ForeColor = _palette.Ink;
        Color sidebar = hc ? SystemColors.Window : palette.Light ? Color.FromArgb(234,234,236) : Color.FromArgb(42,42,43);
        Label LabelAt(string text, int x, int y, int w) => new() {
            Text=text, Bounds=new Rectangle(x,y,w,26), TextAlign=ContentAlignment.MiddleLeft, UseMnemonic=false
        };
        _name = Field("Save As", name, new Rectangle(97,12,536,26),0);
        _location = Field("Current folder", "", new Rectangle(187,49,403,26),2);
        _location.KeyDown += (_,e) => {
            if(e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress=true;
            _ = NavigateAsync(_location.Text);
        };
        _back = ButtonAt("‹","Back",97,46,40,(_,_)=> { if(_history.TryPop(out var dir)) _=NavigateAsync(dir,false); });
        _up = ButtonAt("↑","Enclosing folder",141,46,40,(_,_)=> { if(Path.GetDirectoryName(_folder) is { } dir) _=NavigateAsync(dir); });
        var go=ButtonAt("Go","Go to folder",595,46,38,(_,_)=>_=NavigateAsync(_location.Text));
        var side = new Panel { Bounds=new Rectangle(17,89,157,257), BackColor=sidebar, TabIndex=4 };
        var locations=LabelAt("Favorites",13,3,130);
        locations.ForeColor=_palette.Muted;
        _favorites = MakeList(sidebar,new Rectangle(5,32,147,220),"Favorite folders");
        _favorites.TabIndex=0;
        side.Controls.AddRange([locations,_favorites]);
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
        var newFolder=ButtonAt("New Folder…","New Folder",15,377,116,(_,_)=>CreateFolder());
        var cancel=ButtonAt("Cancel","Cancel",448,377,87,(_,_)=>DialogResult=DialogResult.Cancel);
        var save=ButtonAt("Save","Save",543,377,91,(_,_)=>TrySave(),primary:true);
        newFolder.TabIndex=6; cancel.TabIndex=7; save.TabIndex=8; go.TabIndex=3; _back.TabIndex=9; _up.TabIndex=10;
        Controls.AddRange([LabelAt("Save As:",17,11,78),LabelAt("Where:",17,48,78),_name,_location,_back,_up,go,side,_files,_status,newFolder,cancel,save]);
        AcceptButton=save;
        CancelButton=cancel;
        ScarfariDialog.Attach(this);
        Shown+=(_,_)=>{
            _name.Focus();
            var stem=Path.GetFileNameWithoutExtension(_name.Text);
            _name.Select(0,stem.Length);
            _=NavigateAsync(folder);
        };
    }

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
            else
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
        int request=++_listing;
        string next;
        try{
            string entered=path.Trim();
            if(!IsLocalPath(entered.Replace('/','\\')))throw new ArgumentException();
            next=Path.GetFullPath(entered);
        }catch(ArgumentException){_status.Text="Enter a folder on a drive, such as C:\\Downloads.";return;}
        catch(NotSupportedException){_status.Text="This folder path is not supported.";return;}
        _status.Text="Loading folder…";
        try{
            var result=await Task.Run(()=> {
                var items=Directory.EnumerateFileSystemEntries(next,"*",new EnumerationOptions{
                    RecurseSubdirectories=false,IgnoreInaccessible=false,
                    AttributesToSkip=FileAttributes.Hidden|FileAttributes.System
                }).Take(2001).Select(p=>new Entry(p,Directory.Exists(p))).OrderByDescending(e=>e.Folder)
                    .ThenBy(e=>e.ToString(),StringComparer.CurrentCultureIgnoreCase).ToArray();
                return items;
            });
            if(IsDisposed || Disposing || request!=_listing || DialogResult!=DialogResult.None)return;
            if(record && _folder.Length!=0 && !string.Equals(_folder,next,StringComparison.OrdinalIgnoreCase))_history.Push(_folder);
            _folder=next; _location.Text=next;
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
            _status.Text=result.Length==0?"This folder is empty.":result.Length>2000?"Showing the first 2,000 items. Enter a folder path to go there directly.":"";
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or NotSupportedException){
            if(!IsDisposed && !Disposing && request==_listing)_status.Text="Couldn’t open that folder. Choose another location.";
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
        if(!IsLocalPath(folder) || name.Length is 0 or >255 || name=="." || name==".." ||
            name.EndsWith('.') || name.EndsWith(' ') || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
            name.Any(char.IsControl) ||
            System.Text.RegularExpressions.Regex.IsMatch(name.Split('.')[0].TrimEnd(),
                @"^(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[1-9¹²³]|LPT[1-9¹²³])$",System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            return false;
        path=Path.Combine(folder,name);
        return true;
    }

    private void TrySave()
    {
        if(!string.Equals(_location.Text,_folder,StringComparison.OrdinalIgnoreCase)){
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
            if(replace && Ask("Replace File?", "A file with this name already exists. Replace it?", "Replace", false) is null)return;
            ReplaceExisting=replace;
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
        try{
            using var sheet=new SaveDownloadSheet("photo.png",baseFolder,ChromePalette.Default);
            string? failure=null;
            sheet.Shown+=async (_,_)=>{
                try{
                    await sheet.NavigateAsync(baseFolder);
                    string[] bad=["..","../escape","nested\\x","name:stream","NUL.txt","COM¹.txt","tail.","tail "];
                    if(bad.Any(n=>TryTarget(baseFolder,n,out _)) || TryTarget(@"\\server\share","x",out _) ||
                        sheet.FormBorderStyle!=FormBorderStyle.None || sheet._favorites.Items.Count==0 ||
                        sheet._files.Items.Count!=2 || sheet._name.SelectionLength!=5 ||
                        !Equals(sheet._files.Items[0]?.ToString(),"Nested"))
                        throw new InvalidOperationException("Folder contents, filename validation or save sheet chrome did not match.");
                    using(var frame=new Bitmap(sheet.Width,sheet.Height)){
                        sheet.DrawToBitmap(frame,sheet.ClientRectangle);
                        frame.Save(Path.ChangeExtension(report,".png"));
                    }
                    await sheet.NavigateAsync(sub.FullName);
                    if(!sheet._up.Enabled || !sheet._back.Enabled || sheet._folder!=sub.FullName)
                        throw new InvalidOperationException("Folder navigation did not commit.");
                    sheet._name.Text="Nested";
                    await sheet.NavigateAsync(baseFolder);
                    sheet.TrySave();
                    if(sheet.DialogResult!=DialogResult.None || sheet.Target is not null)
                        throw new InvalidOperationException("Folder was accepted as a file.");
                    sheet._name.Text="photo.png";
                    sheet.TrySave();
                }catch(Exception e){failure=e.Message;sheet.DialogResult=DialogResult.Cancel;}
            };
            var outcome=sheet.ShowDialog();
            using var cancel=new SaveDownloadSheet("unused.txt",baseFolder,ChromePalette.Home);
            cancel.Shown+=(_,_)=>cancel.BeginInvoke(()=>cancel.CancelButton!.PerformClick());
            if(cancel.ShowDialog()!=DialogResult.Cancel || cancel.Target!=null || outcome!=DialogResult.OK ||
                sheet.Target!=Path.Combine(baseFolder,"photo.png") || sheet.ReplaceExisting || File.ReadAllText(existing)!="keep"){
                File.WriteAllText(report,"FAIL: "+(failure??"Save or Cancel returned the wrong result."));
                return false;
            }
            File.WriteAllText(report,"PASS: Save sheet window, filename selection, folder listing/navigation, reserved-name and path rejection, directory collision, Save path and Cancel.");
            return true;
        }finally{
            File.Delete(existing);
            Directory.Delete(sub.FullName);
            Directory.Delete(baseFolder);
        }
    }
}
