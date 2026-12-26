using System.Drawing.Drawing2D;

// One window-owned Start Page. Its controls and preferences survive tab switches,
// and no website process needs to run to draw it or receive a click.
internal sealed partial class StartSurface : Panel
{
    private Button[] _tiles=[];
    private readonly Button _edit;
    private readonly Button _privacyMore, _clearRecent;
    private readonly Button[] _recentButtons;
    private string[] _recentPages=[];
    private bool _privacyExpanded;
    private int _recentTop, _scrollGrab=-1;
    private Rectangle _privacyCard;
    internal event Action<int>? ReopenRecent;
    internal event Action? ClearRecent;
    internal void SetRecentPages(string[] names)
    {
        if(_recentPages.SequenceEqual(names))return;
        _recentPages=names;
        _recentRevision++;
        for(int i=0;i<_recentButtons.Length;i++){
            string label=i<names.Length?names[i]:"";
            _recentButtons[i].Text=_recentButtons[i].AccessibleName=label;
        }
        PerformLayout();
        Invalidate(true);
    }
    private readonly StartEditorPanel _options;
    private readonly CheckBox _favorites = new GlassToggle() { Text = "Favorites", Checked = true };
    private readonly CheckBox _privacy = new GlassToggle() { Text = "Privacy Report", Checked=false };
    private readonly CheckBox _background = new GlassToggle() { Text = "Background Image", Checked = true };
    private readonly Button[] _papers;
    private readonly ToolTip _wallpaperTooltips = new();
    private readonly Button _custom;
    private readonly Button _wallpaperPrevious, _wallpaperNext;
    private readonly GalleryScrollbar _galleryScrollbar;
    private int _wallpaperIndex;
    private int GalleryMaximum => Math.Max(0,_papers.Length+1-VisibleSwatches);
    private const int VisibleSwatches=4;
    private Section[] _sectionOrder=LegacyOrder(false);
    private readonly Dictionary<Section,SectionGrip> _sectionGrips=new();
    private readonly Label _wallpaperStatus=new GlassLabel() { AutoEllipsis=true };
    private bool _saveCustomChoice;
    private readonly Label _heading = new GlassLabel() { Text = "Drag to Reorder", TextAlign = ContentAlignment.MiddleLeft };
    private HomeAppearance _last = HomeAppearance.Pastel;
    private int _tileSide;
    private int _offset, _limit, _left, _top, _width, _privacyTop;
    private Rectangle _wallpaperFrame;
    internal void SetWallpaperFrame(Rectangle frame) {
        if(_wallpaperFrame==frame) return;
        _wallpaperFrame=frame; Invalidate(true);
    }
    private (int Closed,int Opened,double Progress)? _sidebarFavorites;
    internal void SetSidebarFavoritesMotion(int closed,int opened,double progress,bool enabled)
    {
        var next=enabled && !Editing && !EditorAnimating && !SystemInformation.HighContrast && closed>0 && opened>0
            ? ((int Closed,int Opened,double Progress)?)(closed,opened,Math.Clamp(progress,0,1)) : null;
        if(_sidebarFavorites==next)return;
        bool modeChanged=_sidebarFavorites.HasValue!=next.HasValue;
        _sidebarFavorites=next;
        if(modeChanged) {
            foreach(var tile in _tiles) tile.Visible=next is null && _favorites.Checked;
        }
        Invalidate();
    }

    private readonly record struct FavoriteGrid(int Columns,int Width,int Left,int Top,int Row,int Side,int Limit,int Grid,int PrivacyTop,int ViewedTop,int SuggestionsTop,int RecentTop,int ReadingTop)
    {
        internal Rectangle Slot(int index,int firstRowOffset)
        {
            int column=index%Columns;
            return new(Left+column*Width/Columns,Top+firstRowOffset+index/Columns*Row,
                (column+1)*Width/Columns-column*Width/Columns,Row);
        }
    }

    private FavoriteGrid GetFavoriteGrid(int width)
    {
        bool small=width<Px(720);
        int slotWidth=Px(small?81:94);
        int cols=Math.Clamp((width-Px(small?36:56))/slotWidth,1,8);
        int gridWidth=Math.Max(1,Math.Min(width,cols*slotWidth));
        int rows=(_tiles.Length+cols-1)/cols;
        int row=Px(small?110:131);
        int side=Math.Min(Px(small?57:72),Math.Max(1,gridWidth/cols-Px(8)));
        int grid=_favorites.Checked ? Px(35)+row*rows+Px(39) : 0;
        int privacyExtent=_privacy.Checked ? Px(42+260+38) : 0;
        int recentExtent=ExtraExtent;
        int top=Px(small?44:68);
        int limit=Math.Max(0,top+grid+privacyExtent+recentExtent+Px(44)-Height);
        int origin=top-Math.Min(_offset,limit);
        int favoriteTop=origin,privacyTop=origin,viewedTop=origin,suggestionsTop=origin,recentTop=origin,readingTop=origin;
        int y=origin;
        foreach(var section in _sectionOrder){
            switch(section){
                case Section.Favorites:favoriteTop=y;y+=grid;break;
                case Section.Privacy:privacyTop=y;y+=privacyExtent;break;
                case Section.Viewed:viewedTop=y;y+=ViewedExtent;break;
                case Section.Suggestions:suggestionsTop=y;y+=SuggestionExtent;break;
                case Section.Recent:recentTop=y;y+=RecentExtent;break;
                case Section.Reading:readingTop=y;y+=ReadingExtent;break;
            }
        }
        return new(cols,gridWidth,(width-gridWidth)/2,favoriteTop,row,side,limit,grid,privacyTop,viewedTop,suggestionsTop,recentTop,readingTop);
    }

    private static int SlideBetween(int a,int b,double t)=>(int)Math.Round(a+(b-a)*t);
    private void PaintSlidingFavorites(Graphics g,Rectangle clip,FavoriteGrid from,FavoriteGrid to,double t)
    {
        int offset=Px(36), side=SlideBetween(from.Side,to.Side,t);
        for(int index=0;index<_tiles.Length;index++) {
            if(_tiles[index] is not HomeButton tile)continue;
            var first=from.Slot(index,offset);
            var last=to.Slot(index,offset);
            var bounds=new Rectangle(SlideBetween(first.X,last.X,t),SlideBetween(first.Y,last.Y,t),
                SlideBetween(first.Width,last.Width,t),SlideBetween(first.Height,last.Height,t));
            if(clip.IntersectsWith(bounds))tile.PaintFavorite(g,bounds,side,0);
        }
    }

    internal bool SidebarOwnsFavoritePaintForFixture =>
        _sidebarFavorites.HasValue && _tiles.Length>0 && _tiles.All(tile=>!tile.Visible);
    private bool _placing;
    internal HomeAppearance Appearance { get; private set; } = HomeAppearance.Pastel;
    internal event Action<string>? Open;
    internal event Action? AppearanceChanged;

    internal Button Edit => _edit;
    internal Button Favorite(int index) => _tiles[index];
    internal bool Editing => _editorOpen;
    private int Px(int size) => LogicalToDeviceUnits(size);
    private bool Dark => Appearance == HomeAppearance.Dark;
    internal bool PlainLight => Dark && _editorPalette is {Light:true} && !SystemInformation.HighContrast;
    private Color Ink => SystemInformation.HighContrast ? SystemColors.WindowText :
        (Dark ? !PlainLight : StartWallpaper.IsDarkPreset(Appearance)) || Appearance==HomeAppearance.Custom && StartWallpaper.CustomUsesLightInk ? Color.WhiteSmoke : Color.FromArgb(30,38,48);

    private Color WallpaperInkAt(Point location)
    {
        if (SystemInformation.HighContrast || !StartWallpaper.HasVectorArt(Appearance)) return Ink;
        var frame=_wallpaperFrame.Width>0 ? _wallpaperFrame : ClientRectangle;
        if (frame.Width<1 || frame.Height<1) return Ink;
        var color=StartWallpaper.At((location.X-frame.Left)/(float)frame.Width,
            (location.Y-frame.Top)/(float)frame.Height,Appearance);
        static double Linear(byte c) {
            double value=c/255d;
            return value<=.04045 ? value/12.92 : Math.Pow((value+.055)/1.055,2.4);
        }
        var luminance=.2126*Linear(color.R)+.7152*Linear(color.G)+.0722*Linear(color.B);
        return luminance<.19 ? Color.White : Color.FromArgb(20,25,31);
    }

    internal StartSurface()
    {
        Visible = false;
        Dock = DockStyle.Fill;
        AccessibleName = "Start Page";
        DoubleBuffered = true;
        ResizeRedraw = true;
        SetStyle(ControlStyles.Opaque, true);
        SuspendLayout();
        _options = new StartEditorPanel(this) { Visible = false, AutoScroll = true, AccessibleName = "Customize Start Page" };
        SetProfileFavoriteTiles(StartPage.Favorites);
        _privacyMore=new StartLink(this,"Show More");
        _privacyMore.Click+=(_,_)=>{
            _privacyExpanded=!_privacyExpanded;
            _privacyMore.Text=_privacyMore.AccessibleName=_privacyExpanded?"Show Less":"Show More";
            Invalidate();
        };
        _clearRecent=new StartLink(this,"Clear All");
        _clearRecent.Click+=(_,_)=>ClearRecent?.Invoke();
        Controls.AddRange([_privacyMore,_clearRecent]);
        _recentButtons=Enumerable.Range(0,3).Select(index=>{
            var button=new StartLink(this,"",chip:true);
            button.Click+=(_,_)=>ReopenRecent?.Invoke(index);
            Controls.Add(button);
            return (Button)button;
        }).ToArray();
        _edit = new HomeButton(this,-1,"Edit");
        _edit.Click += (_,_) => {
            if (Editing) CloseEditor(animate:true);
            else OpenEditor(animate:true);
        };
        Controls.Add(_edit);
        _edit.BringToFront();
        Controls.Add(_options);
        _options.Font=ChromeText.Default;
        Browser.ClipRound(_options,Px(20));
        _heading.Font = new Font("Segoe UI Semibold",8f);
        _wallpaperStatus.Visible=false;
        _custom = new WallpaperSwatch(this,HomeAppearance.Custom){ AccessibleName="Custom Wallpaper" };
        _wallpaperTooltips.SetToolTip(_custom,"Choose a custom wallpaper");
        _options.Controls.AddRange([_heading,_favorites,_privacy,_background,_custom,_wallpaperStatus]);
        InitializeExtraSections();
        foreach(var section in _sectionOrder){
            var grip=AddSectionGrip(section);
            _sectionGrips.Add(section,grip);
            _options.Controls.Add(grip);
        }
        _papers = new[] { HomeAppearance.Pastel,HomeAppearance.Pink,HomeAppearance.FoldedLight,HomeAppearance.FoldedDark,HomeAppearance.TidalCoast,HomeAppearance.BotanicalSketch,HomeAppearance.MidnightAurora,HomeAppearance.TerrazzoStudio,HomeAppearance.NightGrid }.Select(mode => {
            var b = new WallpaperSwatch(this,mode);
            _wallpaperTooltips.SetToolTip(b,b.Text);
            b.Click += (_,_) => SetAppearance(mode);
            _options.Controls.Add(b);
            Browser.ClipRound(b,Px(14));
            return b;
        }).ToArray();
        _wallpaperPrevious=AddGalleryArrow(-1);
        _wallpaperNext=AddGalleryArrow(1);
        _galleryScrollbar=new GalleryScrollbar(this);
        _options.Controls.Add(_galleryScrollbar);
        foreach(var swatch in _papers.Prepend(_custom))
            swatch.MouseWheel+=(_,e)=>ScrollGallery(-Math.Sign(e.Delta));
        _custom.Click+=(_,_)=>ChooseCustomWallpaper();
        Browser.ClipRound(_custom,Px(14));
        _favorites.CheckedChanged += (_,_) => { Relayout(); SaveSectionOptions(); };
        _privacy.CheckedChanged += (_,_) => { Relayout(); SaveSectionOptions(); };
        _background.CheckedChanged += (_,_) => SetAppearance(_background.Checked ? _last : HomeAppearance.Dark);
        SetAppearance(Appearance);
        ResumeLayout();
    }

    private void Relayout()
    {
        _offset = 0;
        _options?.ResetPopupScene();
        PerformLayout();
        Invalidate(true);
    }

    private string SectionOptionsFile => Path.Combine(BrowserPreferences.DataFolder,"Appearance","StartPageSections.txt");
    private static int NormalizeSectionOptions(int flags)=>flags is >=0 and <=1023
        ? (flags==7?DefaultSectionOptions:flags<=15?flags|16|32|64|256|512:(flags&512)==0?flags|256|512:flags)
        : DefaultSectionOptions;
    private static (int Flags,Section[] Order) ReadSectionOptions(string path)
    {
        try{
            var lines=File.ReadAllLines(path);
            int flags=lines.Length>0 && int.TryParse(lines[0],out int raw)?NormalizeSectionOptions(raw):DefaultSectionOptions;
            var fallback=LegacyOrder((flags&8)!=0);
            if(lines.Length<2)return(flags,fallback);
            var parts=lines[1].Split(',');
            var known=Enum.GetValues<Section>();
            if(parts.Length!=known.Length)return(flags,fallback);
            var order=new Section[known.Length];
            for(int i=0;i<parts.Length;i++)
                if(!Enum.TryParse(parts[i],out order[i]) || !known.Contains(order[i]))return(flags,fallback);
            return order.Distinct().Count()==known.Length?(flags,order):(flags,fallback);
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){return(DefaultSectionOptions,LegacyOrder(false));}
    }
    private static void WriteSectionOptions(string path,int flags,Section[] order)
    {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path,flags.ToString(System.Globalization.CultureInfo.InvariantCulture)+Environment.NewLine+string.Join(",",order));
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
    private int CurrentSectionOptions => (_favorites.Checked?1:0) | (_background.Checked?2:0) |
        (_privacy.Checked?4:0) | (Array.IndexOf(_sectionOrder,Section.Privacy)<Array.IndexOf(_sectionOrder,Section.Favorites)?8:0) |
        (_showSuggestions.Checked?16:0) | (_showRecentlyClosed.Checked?32:0) | (_showReading.Checked?64:0) | 128 | (_showViewed.Checked?256:0) | 512;
    private void SaveSectionOptions()
    {
        if (_saveCustomChoice) WriteSectionOptions(SectionOptionsFile,CurrentSectionOptions,_sectionOrder);
    }
    internal void RestoreSavedAppearance()
    {
        var (flags,order)=ReadSectionOptions(SectionOptionsFile);
        _sectionOrder=order;
        _favorites.Checked=(flags&1)!=0;
        _privacy.Checked=(flags&4)!=0;
        _showSuggestions.Checked=(flags&16)!=0;
        _showRecentlyClosed.Checked=(flags&32)!=0;
        _showReading.Checked=(flags&64)!=0;
        _showViewed.Checked=(flags&256)!=0;
        if(StartWallpaper.RestoreWallpaperChoice() is { } saved) SetAppearance(saved);
        if ((flags&2)==0) SetAppearance(HomeAppearance.Dark);
        _saveCustomChoice=true;
        Relayout();
    }

    private SectionGrip AddSectionGrip(Section section)
    {
        var button=new SectionGrip { AccessibleName="Move "+SectionToggle(section).Text,
            AccessibleDescription="Drag to reorder. Click to move down, or use Up and Down arrow keys." };
        _wallpaperTooltips.SetToolTip(button,"Drag to reorder; click to move down; Up / Down keys");
        int dragIndex=-1;
        button.DragStarted=()=>dragIndex=Array.IndexOf(_sectionOrder,section);
        button.DragMoved=delta=>{
            if(dragIndex>=0)MoveSection(section,dragIndex+(int)Math.Round(delta/(double)Px(25),MidpointRounding.AwayFromZero));
        };
        button.Step=direction=>MoveSection(section,Array.IndexOf(_sectionOrder,section)+direction);
        button.Click+=(_,_)=>{
            int index=Array.IndexOf(_sectionOrder,section);
            MoveSection(section,(index+1)%_sectionOrder.Length);
        };
        return button;
    }

    private Button AddGalleryArrow(int direction) {
        var arrow=new GalleryArrow(direction) { AccessibleName=direction<0?"Previous wallpapers":"More wallpapers" };
        arrow.Click+=(_,_)=>ScrollGallery(direction);
        _options.Controls.Add(arrow);
        return arrow;
    }
    private void RevealSelectedSwatch()
    {
        int selected=Array.FindIndex(_papers,button=>button is WallpaperSwatch tile && tile.Mode==Appearance)+1;
        if(selected<_wallpaperIndex)_wallpaperIndex=selected;
        else if(selected>=_wallpaperIndex+VisibleSwatches)_wallpaperIndex=selected-VisibleSwatches+1;
    }

    private void ScrollGallery(int change)
    {
        int next=Math.Clamp(_wallpaperIndex+change,0,GalleryMaximum);
        if (next==_wallpaperIndex) return;
        _wallpaperIndex=next;
        PerformLayout();
        _galleryScrollbar.PositionChanged();
        _options.Invalidate(true);
    }

    private bool MoveSection(Section section,int target)
    {
        int source=Array.IndexOf(_sectionOrder,section);
        target=Math.Clamp(target,0,_sectionOrder.Length-1);
        if(source<0 || target==source)return false;
        var order=_sectionOrder.ToList();
        order.RemoveAt(source);
        order.Insert(target,section);
        _sectionOrder=order.ToArray();
        _recentRevision++;
        _startTexture?.Dispose();_startTexture=null;
        Relayout();
        SaveSectionOptions();
        AppearanceChanged?.Invoke();
        return true;
    }

    private void ChooseCustomWallpaper()
    {
        using var picker=new OpenFileDialog {
            Title="Choose a custom wallpaper",
            Filter="Picture files (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp",
            CheckFileExists=true, Multiselect=false, DereferenceLinks=true, RestoreDirectory=true
        };
        if(picker.ShowDialog(FindForm())!=DialogResult.OK)return;
        _wallpaperStatus.Text=StartWallpaper.ImportCustom(picker.FileName) ? "" :
            "Couldn't use that image. Try a PNG, JPG, or BMP under 25 MB.";
        _wallpaperStatus.Visible=_wallpaperStatus.Text.Length>0;
        if(_wallpaperStatus.Text.Length==0)SetAppearance(HomeAppearance.Custom);
        Relayout();
    }

    internal void SetAppearance(HomeAppearance mode)
    {
        if (mode==HomeAppearance.Custom && !StartWallpaper.HasCustom) return;
        Appearance = mode;
        if (!Dark) _last = mode;
        if (_background.Checked == Dark) {
            _background.Checked = !Dark; // CheckedChanged applies the new appearance.
            return;
        }
        _options.BackColor = EditorPalette.Frame;
        _options.ForeColor = EditorPalette.Ink;
        if(_saveCustomChoice)StartWallpaper.SaveWallpaperChoice(Dark ? _last : mode);
        SaveSectionOptions();
        StyleCustomButton();
        foreach(var swatch in _papers) {
            swatch.AccessibleDescription=swatch is WallpaperSwatch tile && tile.Mode==mode ? "Selected" : "Set Start Page background";
            swatch.Invalidate();
        }
        if (Editing) PerformLayout();
        Invalidate(true);
        AppearanceChanged?.Invoke();
    }

    private void StyleCustomButton()
    {
        var p=EditorPalette;
        _custom.Invalidate();
        _heading.ForeColor=p.Muted;
        _wallpaperStatus.ForeColor=p.Ink;
    }

    private ChromePalette? _editorPalette;
    internal void SetEditorPalette(ChromePalette palette)
    {
        if(_editorPalette==palette)return;
        _startTexture?.Dispose();_startTexture=null;
        _options.ResetPopupScene();
        _editorPalette=palette;
        _options.BackColor=EditorPalette.Frame;
        _options.ForeColor=EditorPalette.Ink;
        StyleCustomButton();
        Invalidate(true);
    }
    private ChromePalette EditorPalette => LiquidMaterial.NeutralStartPalette(PopupMaterial.GlassPalette(_editorPalette ??
        (Dark || StartWallpaper.IsDarkPreset(Appearance) ? ChromePalette.Default : ChromePalette.Home)));
    private sealed class StartEditorPanel(StartSurface owner) : Panel
    {
        private Bitmap? _surface,_shadow;
        private bool _captureWeak;
        private Point SceneLocation=>owner._editorPreparing?owner.EditorLayoutLocation:Location;
        internal Bitmap CaptureMotionFrame(bool weak)
        {
            _captureWeak=weak;
            _surface?.Dispose();_surface=null;
            var frame=new Bitmap(Width,Height,System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            try{
                DrawToBitmap(frame,ClientRectangle);
                // WM_PRINT can lose wallpaper GDI raster writes. Paint
                // visible swatches onto the opaque snapshot directly.
                using var g=Graphics.FromImage(frame);
                foreach(var swatch in Controls.OfType<WallpaperSwatch>()){
                    if(!swatch.Visible || !swatch.Bounds.IntersectsWith(ClientRectangle))continue;
                    var state=g.Save();
                    g.SetClip(swatch.Bounds);
                    g.TranslateTransform(swatch.Left,swatch.Top);
                    swatch.PaintSnapshot(g);
                    g.Restore(state);
                }
                return frame;
            }
            catch{frame.Dispose();throw;}
            finally{_captureWeak=false;_surface?.Dispose();_surface=null;}
        }
        private GlassBackdrop? _popupScene;
        private (int WidthBand,int HeightBand,int ContentOffset,HomeAppearance Art,int Revision,bool Favorites,bool Privacy) _popupSceneKey;
        internal void ResetPopupScene()
        {
            _popupScene?.Dispose();
            _popupScene=null;
            _surface?.Dispose();
            _surface=null;
        }
        private GlassBackdrop? GetPopupScene()
        {
            if(!PopupMaterial.AllowsTransparency || owner.Width<20 || owner.Height<20 ||
                (long)owner.Width*owner.Height>4_500_000)return null;
            // Browser resize can invalidate the backing on every pixel. Reuse
            // the small soft scene within a size band and reproject it instead.
            var key=(owner.Width/128,owner.Height/96,owner._offset,owner.Appearance,StartWallpaper.Revision,
                owner._favorites.Checked,owner._privacy.Checked);
            if(_popupScene is null || _popupSceneKey!=key) {
                _popupScene?.Dispose();
                _popupScene=owner.CaptureEditorScene();
                _popupSceneKey=key;
            }
            return _popupScene;
        }
        private (Size Size,int Dpi) _shadowKey;
        private int OutlineRadius=>LogicalToDeviceUnits(10);
        internal void PaintShadow(Graphics graphics)
        {
            if(Width<8 || Height<8 || SystemInformation.HighContrast)return;
            var key=(ClientSize,DeviceDpi);
            if(_shadow is null || _shadowKey!=key){
                _shadow?.Dispose();
                _shadow=PopupShadow.CreateRounded(ClientSize,OutlineRadius,DeviceDpi);
                _shadowKey=key;
            }
            int pad=PopupShadow.PaddingFor(DeviceDpi);
            graphics.DrawImageUnscaled(_shadow,Left-pad,Top-pad);
        }
        private (Size Size,Point Offset,Point Scroll,Rectangle Frame,HomeAppearance Art,ChromePalette Palette,bool HighContrast,bool Transparency,int WallpaperRevision,int ContentOffset,bool Favorites,bool Privacy) _key;
        protected override void OnPaintBackground(PaintEventArgs e)=>PaintSurface(e.Graphics,Point.Empty);
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            UpdateOutline();
        }
        protected override void OnSystemColorsChanged(EventArgs e)
        {
            base.OnSystemColorsChanged(e);
            UpdateOutline();
            Invalidate(true);
        }
        private void UpdateOutline()
        {
            var old=Region;
            if(SystemInformation.HighContrast || Width<8 || Height<8)Region=null;
            else {
                using var shape=SafariSearchPopup.Round(ClientRectangle,OutlineRadius);
                Region=new Region(shape);
            }
            old?.Dispose();
        }
        internal void PaintSurface(Graphics graphics,Point offset)
        {
            var bounds=ClientRectangle;
            if(bounds.Width<4 || bounds.Height<4)return;
            var palette=owner.EditorPalette;
            var frame=owner._wallpaperFrame;
            var key=(ClientSize,SceneLocation,AutoScrollPosition,frame,owner.Appearance,palette,SystemInformation.HighContrast,PopupMaterial.AllowsTransparency,StartWallpaper.Revision,owner._offset,owner._favorites.Checked,owner._privacy.Checked);
            if(_surface is null || _key!=key){
                _surface?.Dispose();
                _surface=new Bitmap(Width,Height);
                _key=key;
                using var g=Graphics.FromImage(_surface);
                Render(g,bounds,palette,frame);
            }
            graphics.DrawImageUnscaled(_surface,-offset.X,-offset.Y);
        }
        private void Render(Graphics g,Rectangle bounds,ChromePalette palette,Rectangle frame)
        {
            var backdrop=GetPopupScene();
            using var shape=SafariSearchPopup.Round(bounds,OutlineRadius);
            PopupMaterial.PaintWebMenuFrost(g,shape,bounds,palette,drawUnderlay: canvas=>{
                                if(backdrop is not null){
                    if(_captureWeak)backdrop.PaintDownloadsBase(canvas,SceneLocation);
                    else backdrop.PaintDownloadsFrost(canvas,SceneLocation);
                    return;
                }
                if(owner.Dark)return;
                var source=frame.Width<=0 ? owner.ClientRectangle : frame;
                source.Offset(-SceneLocation.X,-SceneLocation.Y);
                StartWallpaper.PaintSoftWindow(canvas,source,ClientRectangle,owner.Appearance,forPopup:true);
            },startScene:backdrop is not null,extraTint:false);
            PopupMaterial.Separator(g,palette,LogicalToDeviceUnits(12),Width-LogicalToDeviceUnits(12),
                AutoScrollPosition.Y+LogicalToDeviceUnits(150));
        }
        internal ChromePalette Colors => owner.EditorPalette;
        protected override void Dispose(bool disposing){if(disposing){ResetPopupScene();_shadow?.Dispose();}base.Dispose(disposing);}
    }

    private sealed class GlassLabel : Label
    {
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if(Parent is StartEditorPanel panel) panel.PaintSurface(e.Graphics,Location);
            else base.OnPaintBackground(e);
        }
    }

    private sealed class WallpaperSwatch : Button
    {
        private readonly StartSurface _owner;
        private bool _hover;
        internal HomeAppearance Mode { get; }
        internal WallpaperSwatch(StartSurface owner,HomeAppearance mode)
        {
            _owner=owner; Mode=mode;
            Text=mode switch { HomeAppearance.TerrazzoStudio=>"Terrazzo Studio", HomeAppearance.NightGrid=>"Night Grid", HomeAppearance.TidalCoast=>"Tidal Coast", HomeAppearance.BotanicalSketch=>"Botanical Sketch", HomeAppearance.MidnightAurora=>"Midnight Aurora", HomeAppearance.Dark=>"None", HomeAppearance.Custom=>"+", HomeAppearance.FoldedRose=>"Folded Paper (Rose)", HomeAppearance.FoldedGold=>"Folded Paper (Gold)", HomeAppearance.FoldedLight=>"Folded Paper (Light)", HomeAppearance.FoldedDark=>"Folded Paper (Dark)", _=>mode.ToString() };
            AccessibleName=Text+" background";
            FlatStyle=FlatStyle.Flat;
            Cursor=Cursors.Hand;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            MouseEnter+=(_,_)=>{_hover=true;Invalidate();};MouseLeave+=(_,_)=>{_hover=false;Invalidate();};
            GotFocus+=(_,_)=>Invalidate();LostFocus+=(_,_)=>Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)=>PaintTile(e.Graphics,false);
        internal void PaintSnapshot(Graphics g)=>PaintTile(g,true);
        private void PaintTile(Graphics g,bool snapshot)
        {
            if(Width<6 || Height<6)return;
            if(Parent is StartEditorPanel panel)panel.PaintSurface(g,Location);
            var rect=Rectangle.Inflate(ClientRectangle,-2,-2);
            using var path=SafariSearchPopup.Round(rect,LogicalToDeviceUnits(6));
            var state=g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.SetClip(path,CombineMode.Intersect);
            bool high=SystemInformation.HighContrast;
            if(high)g.FillPath(SystemBrushes.Window,path);
            else if(Mode==HomeAppearance.Dark)g.FillRectangle(Brushes.DimGray,rect);
            else if(Mode==HomeAppearance.Custom && !StartWallpaper.HasCustom) {
                using var face=new SolidBrush(ChromePalette.Mix(_owner.EditorPalette.Face,_owner.EditorPalette.Ink,.07f));
                g.FillPath(face,path);
            } else if(snapshot) StartWallpaper.Paint(g,rect,rect,Mode);
            else StartWallpaper.PaintStart(g,rect,rect,Mode);
            g.Restore(state);
            var colors=_owner.EditorPalette;
            bool selected=Mode==_owner.Appearance;
            using var outline=new Pen(selected||Focused?LiquidMaterial.Accent(colors.Light):
                high?SystemColors.WindowText:Color.FromArgb(_hover?190:95,colors.Muted),selected?2:1);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.DrawPath(outline,path);
            if(Mode==HomeAppearance.Custom) {
                int x=rect.Left+rect.Width/2, y=rect.Top+rect.Height/2, arm=LogicalToDeviceUnits(6);
                using var pen=new Pen(Mode==_owner.Appearance && StartWallpaper.HasCustom ? Color.White :
                    high ? SystemColors.WindowText : colors.Ink,LogicalToDeviceUnits(2)){StartCap=LineCap.Round,EndCap=LineCap.Round};
                if(Mode==_owner.Appearance && StartWallpaper.HasCustom) {
                    using var badge=new SolidBrush(Color.FromArgb(170,0,0,0));
                    int diameter=arm*4;
                    g.FillEllipse(badge,x-diameter/2,y-diameter/2,diameter,diameter);
                }
                g.DrawLine(pen,x-arm,y,x+arm,y);
                g.DrawLine(pen,x,y-arm,x,y+arm);
            } else if(high || Mode==HomeAppearance.Dark)
                TextRenderer.DrawText(g,Text,Font,rect,high?SystemColors.WindowText:Color.White,
                    TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.NoPadding);
            if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(rect,-4,-4));
        }
    }

    // Meridian's picker uses a thin pill on a transparent track. Keep that
    // silhouette, with a larger WinForms target for dragging and focus.
    private sealed class GalleryScrollbar : Control
    {
        private readonly StartSurface _owner;
        private bool _hover, _dragging;
        private int _grab;
        internal GalleryScrollbar(StartSurface owner)
        {
            _owner=owner;
            AccessibleName="Wallpaper choices scroll bar";
            AccessibleRole=AccessibleRole.ScrollBar;
            TabStop=true;
            Cursor=Cursors.Hand;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|
                ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
        }

        internal Rectangle Thumb {
            get {
                int gutter=LogicalToDeviceUnits(2), track=Math.Max(1,Width-gutter*2);
                int width=Math.Min(track,Math.Max(LogicalToDeviceUnits(26),
                    track*VisibleSwatches/(VisibleSwatches+_owner.GalleryMaximum)));
                int x=gutter+(int)Math.Round((track-width)*_owner._wallpaperIndex/(double)Math.Max(1,_owner.GalleryMaximum));
                int h=Math.Min(Height,LogicalToDeviceUnits(5));
                return new Rectangle(x,(Height-h)/2,width,h);
            }
        }

        internal void PositionChanged()
        {
            Invalidate();
            if(IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.ValueChange,-1);
        }
        protected override AccessibleObject CreateAccessibilityInstance() => new GalleryAccessibility(this);
        private sealed class GalleryAccessibility(GalleryScrollbar scrollbar) : ControlAccessibleObject(scrollbar)
        {
            public override string? Value {
                get=>$"{scrollbar._owner._wallpaperIndex+1} of {scrollbar._owner.GalleryMaximum+1}";
                set { if(int.TryParse(value,out int position) && position>=1 && position<=scrollbar._owner.GalleryMaximum+1)
                    scrollbar._owner.ScrollGallery(position-1-scrollbar._owner._wallpaperIndex); }
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if(Parent is StartEditorPanel panel)panel.PaintSurface(e.Graphics,Location);
            else base.OnPaintBackground(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if(Parent is not StartEditorPanel panel || Width<2 || Height<2)return;
            var thumb=Thumb;
            var palette=panel.Colors;
            bool active=_hover||_dragging||Focused;
            bool high=SystemInformation.HighContrast;
            int edge=LogicalToDeviceUnits(2);
            if(active||high)FillRound(e.Graphics,new Rectangle(edge,thumb.Top,Math.Max(1,Width-edge*2),thumb.Height),
                LogicalToDeviceUnits(3),high?SystemColors.WindowText:Color.FromArgb(palette.Light?29:42,palette.Ink));
            var color=high ? SystemColors.Highlight : palette.Light
                ? (active ? Color.FromArgb(173,37,48,70) : Color.FromArgb(122,53,63,82))
                : (active ? Color.FromArgb(179,241,245,255) : Color.FromArgb(120,229,233,245));
            FillRound(e.Graphics,thumb,LogicalToDeviceUnits(3),color);
            if(Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(ClientRectangle,-1,-1));
        }

        protected override void OnMouseEnter(EventArgs e) { _hover=true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover=false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if(e.Button==MouseButtons.Left) {
                Focus();
                var thumb=Thumb;
                _grab=e.X>=thumb.Left && e.X<thumb.Right ? e.X-thumb.Left : thumb.Width/2;
                _dragging=true;
                Capture=true;
                MoveThumb(e.X);
                Invalidate();
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if(_dragging)MoveThumb(e.X);
            base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if(e.Button==MouseButtons.Left && _dragging) { MoveThumb(e.X); _dragging=false; Capture=false; Invalidate(); }
            base.OnMouseUp(e);
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if(!Capture) { _dragging=false; Invalidate(); }
            base.OnMouseCaptureChanged(e);
        }
        protected override void OnMouseWheel(MouseEventArgs e) => _owner.ScrollGallery(-Math.Sign(e.Delta));

        private void MoveThumb(int pointerX)
        {
            int edge=LogicalToDeviceUnits(2);
            int travel=Math.Max(1,Width-edge*2-Thumb.Width);
            double position=Math.Clamp((pointerX-_grab-edge)/(double)travel,0,1);
            _owner.ScrollGallery((int)Math.Round(position*_owner.GalleryMaximum)-_owner._wallpaperIndex);
        }
        protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or
            Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown || base.IsInputKey(keyData);
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int step=e.KeyCode switch {
                Keys.Left=>-1, Keys.Right=>1, Keys.Home=>-_owner._wallpaperIndex,
                Keys.End=>_owner.GalleryMaximum-_owner._wallpaperIndex, Keys.PageUp=>-VisibleSwatches,
                Keys.PageDown=>VisibleSwatches, _=>int.MinValue
            };
            if(step!=int.MinValue) { _owner.ScrollGallery(step); e.Handled=true; e.SuppressKeyPress=true; }
            else base.OnKeyDown(e);
        }
    }

    private sealed class GalleryArrow(int direction) : Button
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Parent is not StartEditorPanel panel) { base.OnPaint(e); return; }
            var g=e.Graphics;
            panel.PaintSurface(g,Location);
            int x=Width/2, y=Height/2, dx=LogicalToDeviceUnits(3), dy=LogicalToDeviceUnits(5);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var ink=Enabled?panel.Colors.Ink:Color.FromArgb(80,panel.Colors.Muted);
            using var pen=new Pen(ink,1.5f) { StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round };
            g.DrawLines(pen,new Point[]{new(x-direction*dx,y-dy),new(x+direction*dx,y),new(x-direction*dx,y+dy)});
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-1,-2));
        }
    }

    private sealed class SectionGrip : Button
    {
        internal Action? DragStarted;
        internal Action<int>? DragMoved,Step;
        private Point? _down;
        private bool _dragged;
        public SectionGrip() {
            FlatStyle=FlatStyle.Flat;
            Cursor=Cursors.SizeNS;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
        }
        protected override bool IsInputKey(Keys keyData)=> (keyData&Keys.KeyCode) is Keys.Up or Keys.Down || base.IsInputKey(keyData);
        protected override void OnKeyDown(KeyEventArgs e){
            if(e.KeyCode is Keys.Up or Keys.Down){Step?.Invoke(e.KeyCode==Keys.Up?-1:1);e.Handled=true;e.SuppressKeyPress=true;return;}
            base.OnKeyDown(e);
        }
        protected override void WndProc(ref Message m){
            if(m.Msg is 0x0201 or 0x0203){
                if(Enabled){Focus();Capture=true;_down=PointToScreen(WindowChrome.ScreenPoint(m.LParam));_dragged=false;DragStarted?.Invoke();}
                m.Result=0;return;
            }
            if(m.Msg==0x0200 && _down is {} down && Capture && (m.WParam.ToInt64()&1)!=0){
                int delta=PointToScreen(WindowChrome.ScreenPoint(m.LParam)).Y-down.Y;
                if(_dragged || Math.Abs(delta)>=LogicalToDeviceUnits(13)){_dragged=true;DragMoved?.Invoke(delta);}
                m.Result=0;return;
            }
            if(m.Msg==0x0202 && _down is not null){
                var point=WindowChrome.ScreenPoint(m.LParam);
                bool click=!_dragged && ClientRectangle.Contains(point) && Enabled;
                _down=null;_dragged=false;Capture=false;
                if(click)OnClick(EventArgs.Empty);
                m.Result=0;return;
            }
            base.WndProc(ref m);
        }
        protected override void OnMouseCaptureChanged(EventArgs e){
            if(!Capture){_down=null;_dragged=false;}
            base.OnMouseCaptureChanged(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Parent is not StartEditorPanel panel) { base.OnPaint(e); return; }
            panel.PaintSurface(e.Graphics,Location);
            var g=e.Graphics;
            using var pen=new Pen(panel.Colors.Muted) { StartCap=LineCap.Round,EndCap=LineCap.Round };
            int x=Width/2,y=Height/2,dx=LogicalToDeviceUnits(4),dy=LogicalToDeviceUnits(3);
            for (int i=-1;i<=1;i++) g.DrawLine(pen,x-dx,y+i*dy,x+dx,y+i*dy);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-2,-2));
        }
    }

    private sealed class GlassToggle : CheckBox
    {
        private bool _hover;
        internal GlassToggle(){
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            MouseEnter+=(_,_)=>{_hover=true;Invalidate();};MouseLeave+=(_,_)=>{_hover=false;Invalidate();};
            GotFocus+=(_,_)=>Invalidate();LostFocus+=(_,_)=>Invalidate();
            CheckedChanged+=(_,_)=>Invalidate();
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if(Parent is StartEditorPanel panel)panel.PaintSurface(e.Graphics,Location);
            else base.OnPaintBackground(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if(Parent is not StartEditorPanel panel){base.OnPaint(e);return;}
            panel.PaintSurface(e.Graphics,Location);
            bool high=SystemInformation.HighContrast;
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            var colors=panel.Colors;
            int box=LogicalToDeviceUnits(15),left=LogicalToDeviceUnits(2),top=(Height-box)/2;
            if(_hover || (Focused && ShowFocusCues)){
                using var band=SafariSearchPopup.Round(Rectangle.Inflate(ClientRectangle,-1,-3),7);
                using var feedback=new SolidBrush(LiquidMaterial.Hover(colors.Light));
                g.FillPath(feedback,band);
            }
            var toggle=new Rectangle(left,top,box,box);
            using var shape=SafariSearchPopup.Round(toggle,4);
            using var fill=new SolidBrush(Checked ? LiquidMaterial.SelectionSolid(colors.Light) :
                high ? SystemColors.Window : Color.FromArgb(colors.Light?60:66,colors.Ink));
            using var border=new Pen(high?SystemColors.WindowText:Color.FromArgb(119,colors.Muted));
            g.FillPath(fill,shape);if(!Checked)g.DrawPath(border,shape);
            if(Checked) {
                using var tick=new Pen(high?SystemColors.HighlightText:Color.White,1.5f){StartCap=LineCap.Round,EndCap=LineCap.Round};
                g.DrawLines(tick,[new PointF(toggle.Left+box*.24f,toggle.Top+box*.50f),
                    new PointF(toggle.Left+box*.43f,toggle.Top+box*.69f),new PointF(toggle.Left+box*.78f,toggle.Top+box*.30f)]);
            }
            int x=left+box+LogicalToDeviceUnits(8);
            var ink=high && (_hover || (Focused && ShowFocusCues)) ? SystemColors.HighlightText : colors.Ink;
            TextRenderer.DrawText(g,Text,Font,new Rectangle(x,0,Math.Max(1,Width-x),Height),ink,
                TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
        }
    }

    internal void CloseEditor(bool animate=false)
    {
        if(!Editing && !EditorAnimating)return;
        if(animate && CanAnimateEditor && Editing){
            _editorOpen=false;
            if(BeginEditorMotion(false)){_edit.Focus();return;}
        }
        SnapEditor(false);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && Editing) { CloseEditor(animate:true); return true; }
        if(Editing && _background.Checked && keyData is Keys.Left or Keys.Right &&
            (_custom.Focused||_papers.Any(p=>p.Focused)||_wallpaperPrevious.Focused||_wallpaperNext.Focused)) {
            int direction=keyData==Keys.Left?-1:1;
            var tiles=_papers.Prepend(_custom).ToArray();
            int focused=Array.FindIndex(tiles,p=>p.Focused);
            int target=focused<0 ? _wallpaperIndex+ (direction<0?0:VisibleSwatches-1) : Math.Clamp(focused+direction,0,tiles.Length-1);
            if(target<_wallpaperIndex)ScrollGallery(target-_wallpaperIndex);
            if(target>=_wallpaperIndex+VisibleSwatches)ScrollGallery(target-_wallpaperIndex-VisibleSwatches+1);
            tiles[target].Focus();
            return true;
        }
        if (!Editing && keyData is Keys.PageUp or Keys.PageDown) {
            ScrollBy((keyData == Keys.PageUp ? -1 : 1) * Math.Max(Px(70),Height-Px(80)));
            return true;
        }
        return base.ProcessCmdKey(ref msg,keyData);
    }

    private Rectangle ScrollThumb {
        get {
            if(_limit==0 || Height<2)return Rectangle.Empty;
            int size=Math.Clamp((int)((long)Height*Height/(Height+_limit)),Math.Min(Px(28),Height),Height);
            return new Rectangle(Width-Px(12),_offset*(Height-size)/_limit,Px(8),size);
        }
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        CloseEditor(animate:true);
        if(e.Button==MouseButtons.Left && _limit>0 && e.X>=Width-Px(16)){
            var thumb=ScrollThumb;
            _scrollGrab=thumb.Contains(e.Location)?e.Y-thumb.Top:thumb.Height/2;
            Capture=true;
            MovePageThumb(e.Y);
        }
        base.OnMouseDown(e);
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if(_scrollGrab>=0 && Capture)MovePageThumb(e.Y);
        base.OnMouseMove(e);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if(_scrollGrab>=0){_scrollGrab=-1;Capture=false;}
        base.OnMouseUp(e);
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if(!Capture)_scrollGrab=-1;
        base.OnMouseCaptureChanged(e);
    }
    private void MovePageThumb(int y)
    {
        int travel=Height-ScrollThumb.Height;
        if(travel>0)ScrollBy((int)Math.Round((y-_scrollGrab)*_limit/(double)travel)-_offset);
    }

    protected override void OnMouseWheel(MouseEventArgs e) => ScrollBy(-Math.Sign(e.Delta)*Px(80));
    private void ScrollBy(int amount)
    {
        int next = Math.Clamp(_offset+amount,0,_limit);
        if (next == _offset) return;
        _offset = next;
        PerformLayout();
        Invalidate(true);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_placing || _editorMotionPlacing || _papers is null || Width < 1 || Height < 1) return;
        _placing = true;
        try {
            var grid=GetFavoriteGrid(Width);
            _width=grid.Width; _left=grid.Left; _tileSide=grid.Side; _limit=grid.Limit;
            if(!_sidebarFavorites.HasValue)_offset=Math.Min(_offset,_limit);
            _top=grid.Top; _privacyTop=grid.PrivacyTop;
            int recentExtent=RecentExtent;
            if(!_sidebarFavorites.HasValue)
                for (int i=0;i<_tiles.Length;i++) {
                    _tiles[i].Bounds=grid.Slot(i,Px(36));
                    _tiles[i].Visible=_favorites.Checked;
                }
            _edit.SetBounds(Width-Px(77),Height-Px(38),Px(61),Px(32));
            int inset=Px(11), contentX=_left+inset, contentW=Math.Max(1,_width-inset*2);

            _privacyCard=new Rectangle(contentX,_privacyTop+Px(42),contentW,Px(260));
            _privacyMore.SetBounds(contentX+Px(38),_privacyCard.Bottom-Px(46),Math.Min(Px(125),contentW),Px(30));
            _privacyMore.Visible=_privacy.Checked && _privacyMore.Bounds.IntersectsWith(ClientRectangle);
            PlaceViewedCards(contentX,contentW,grid.ViewedTop);
            PlaceExtraCards(contentX,contentW,grid.SuggestionsTop,grid.RecentTop,grid.ReadingTop);
            _clearRecent.SetBounds(contentX+Math.Max(0,contentW-Px(71)),_recentTop-Px(4),Px(70),Px(29));
            _clearRecent.Visible=_showRecentlyClosed.Checked && _recentPages.Length>0 && _clearRecent.Bounds.IntersectsWith(ClientRectangle);
            for(int i=0;i<_recentButtons.Length;i++){
                int columns=Math.Max(1,_recentPages.Length);
                var button=_recentButtons[i];
                button.SetBounds(contentX+i*contentW/columns,_recentTop+Px(35),Math.Max(1,contentW/columns-Px(9)),Px(35));
                button.Visible=_showRecentlyClosed.Checked && i<_recentPages.Length && button.Bounds.IntersectsWith(ClientRectangle);
            }
            if (!Editing) return;
            bool gallery=_background.Checked;
            bool showError=gallery && _wallpaperStatus.Text.Length>0;
            int fullHeight=Px(showError?304:gallery?273:209);
            int w=Math.Max(1,Math.Min(Px(284),Width-Px(20)));
            int h=Math.Max(1,Math.Min(fullHeight,_edit.Top-Px(10)));
            _editorLayoutBounds=new Rectangle(_edit.Right-w,Math.Max(0,_edit.Top-h-Px(7)),w,h);
            _options.Bounds=_editorPreparing?new Rectangle(Width+Px(32),_editorLayoutBounds.Y,w,h):_editorLayoutBounds;
            _options.AutoScrollMinSize=new Size(0,fullHeight);
            int inner=Math.Max(1,w-Px(24)-(h<fullHeight?SystemInformation.VerticalScrollBarWidth:0));
            int y=_options.AutoScrollPosition.Y;
            int x=Px(12), grip=Px(23);
            _heading.SetBounds(x,y+Px(5),inner,Px(19));
            for(int i=0;i<_sectionOrder.Length;i++){
                var section=_sectionOrder[i];
                int rowY=y+Px(24+25*i);
                var toggle=SectionToggle(section);
                var handle=_sectionGrips[section];
                toggle.SetBounds(x,rowY,Math.Max(1,inner-grip),Px(25));
                handle.SetBounds(x+inner-grip,rowY,grip,Px(25));
                toggle.TabIndex=i*2+1;handle.TabIndex=i*2+2;
            }
            _background.TabIndex=13;
            _background.SetBounds(x,y+Px(179),inner,Px(24));
            int nav=Px(17);
            int slot=Math.Max(1,(inner-2*nav)/VisibleSwatches);
            _wallpaperPrevious.SetBounds(x,y+Px(205),nav,Px(43));
            _wallpaperNext.SetBounds(x+inner-nav,y+Px(205),nav,Px(43));
            _wallpaperPrevious.Visible=_wallpaperNext.Visible=gallery;
            _wallpaperPrevious.Enabled=_wallpaperIndex>0;
            _wallpaperNext.Enabled=_wallpaperIndex+VisibleSwatches<_papers.Length+1;
            for(int i=0;i<=_papers.Length;i++){
                var tile=i==0?_custom:_papers[i-1];
                int index=i-_wallpaperIndex;
                tile.Visible=gallery && index>=0 && index<VisibleSwatches;
                if(tile.Visible)tile.SetBounds(x+nav+index*slot,y+Px(205),Math.Max(1,slot-Px(4)),Px(43));
            }
            _wallpaperStatus.Visible=showError;
            _galleryScrollbar.Visible=gallery && GalleryMaximum>0;
            _galleryScrollbar.SetBounds(x+nav,y+Px(249),Math.Max(1,inner-2*nav-Px(4)),Px(15));
            _wallpaperStatus.SetBounds(x,y+Px(264),inner,Px(31));
        } finally { _placing = false; }
    }

    internal void PaintBackdrop(Graphics g, Rectangle region)
    {
        var frame=_wallpaperFrame.Width>0 ? _wallpaperFrame : ClientRectangle;
        var state=g.Save();
        g.TranslateTransform(-region.X,-region.Y);
        StartWallpaper.PaintStart(g,frame,region,Appearance,PlainLight);
        g.Restore(state);
    }

    private GlassBackdrop? _startTexture;
    private (Size Size,Rectangle Wallpaper,int Dpi,int Revision,HomeAppearance Art,int Sections,int Scroll,bool Expanded,int Recent) _startKey;
    private int _recentRevision;
    internal int SceneCapturesForCheck {get;private set;}
    internal GlassBackdrop? PopupTexture(Rectangle frame)
    {
        if(Editing || !Visible || !PopupMaterial.AllowsTransparency)return null;
        var key=(ClientSize,_wallpaperFrame,DeviceDpi,StartWallpaper.Revision,Appearance,CurrentSectionOptions,_offset,_privacyExpanded,_recentRevision);
        if(_startTexture is null || _startKey!=key) {
            _startTexture?.Dispose();
            _startTexture=null;
            _startTexture=CaptureEditorScene();
            _startKey=key;
            SceneCapturesForCheck++;
        }
        return _startTexture?.CloneAt(frame);
    }
    private GlassBackdrop? CaptureEditorScene()
    {
        if(Width<20 || Height<20 || (long)Width*Height>4_500_000)return null;
        // Draw only Start Page content into this offscreen scene. The editor,
        // its shadow and their child HWNDs are intentionally never sampled.
        using var surface=new Bitmap(Width,Height);
        using(var canvas=Graphics.FromImage(surface)){
            PaintScene(new PaintEventArgs(canvas,ClientRectangle));
            if(_favorites.Checked)foreach(var tile in _tiles) {
                if(!tile.Visible || tile.Width<1 || tile.Height<1 || !tile.Bounds.IntersectsWith(ClientRectangle))continue;
                using var icon=new Bitmap(tile.Width,tile.Height);
                tile.DrawToBitmap(icon,tile.ClientRectangle);
                canvas.DrawImageUnscaled(icon,tile.Location);
            }
        }
        return new GlassBackdrop(surface,ClientRectangle);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        PaintScene(e);
        if(EditorAnimating) _editorMotionView?.PaintShadow(e.Graphics); else if(_options.Visible) _options.PaintShadow(e.Graphics);
    }

    private void PaintScene(PaintEventArgs e)
    {
        if (Width < 1 || Height < 1) return;
        var frame=_wallpaperFrame.Width>0 ? _wallpaperFrame : ClientRectangle;
        StartWallpaper.PaintStart(e.Graphics,frame,e.ClipRectangle,Appearance,PlainLight);
        using var heading=new Font("Segoe UI",Px(22),FontStyle.Bold,GraphicsUnit.Pixel);
        void Title(string text,int y)=>TextRenderer.DrawText(e.Graphics,text,heading,
            new Point(_left+Px(11),y-Px(2)),WallpaperInkAt(new Point(_left+Px(25),y+Px(10))),TextFormatFlags.NoPadding);
        if(_favorites.Checked) {
            if(_sidebarFavorites is {} motion) {
                var from=GetFavoriteGrid(motion.Closed);var to=GetFavoriteGrid(motion.Opened);
                int x=SlideBetween(from.Left,to.Left,motion.Progress), y=SlideBetween(from.Top,to.Top,motion.Progress);
                TextRenderer.DrawText(e.Graphics,"Favorites",heading,new Point(x+Px(11),y-Px(2)),
                    WallpaperInkAt(new Point(x+Px(25),y+Px(10))),TextFormatFlags.NoPadding);
                PaintSlidingFavorites(e.Graphics,e.ClipRectangle,from,to,motion.Progress);
            } else Title("Favorites",_top);
        }
        if(_privacy.Checked) {
            Title("Privacy Report",_privacyTop);
            var rect=_privacyCard;
            bool dark=!EditorPalette.Light;
            bool high=SystemInformation.HighContrast;
            FillRound(e.Graphics,rect,Px(20),high?SystemColors.Control:
                Dark && !PlainLight?Color.FromArgb(71,71,71):dark?Color.FromArgb(229,77,77,77):Color.FromArgb(202,253,252,251));
            using var body=new Font("Segoe UI",Px(17),FontStyle.Regular,GraphicsUnit.Pixel);
            var ink=high?SystemColors.ControlText:dark?Color.WhiteSmoke:Color.FromArgb(27,29,34);
            DrawShield(e.Graphics,new Rectangle(rect.Left+Px(42),rect.Top+Px(40),Px(42),Px(50)),ink);
            string note=_privacyExpanded
                ?"Scarfari has no tracker report or IP masking. Private tabs use temporary site storage; regular tabs may retain sign-ins when a persistent profile is enabled."
                :"Scarfari does not collect a tracker count for this Start Page.";
            var bodyBounds=new Rectangle(rect.Left+Px(40),rect.Top+Px(108),Math.Max(1,rect.Width-Px(80)),Px(108));
            if(rect.Width<Px(400))bodyBounds=Rectangle.FromLTRB(rect.Left+Px(20),bodyBounds.Top,Math.Max(rect.Left+Px(21),rect.Right-Px(20)),bodyBounds.Bottom);
            TextRenderer.DrawText(e.Graphics,note,body,bodyBounds,ink,TextFormatFlags.WordBreak|TextFormatFlags.NoPadding);
        }
        PaintExtraTitles(e.Graphics,Title);
        if(_limit>0){
            var thumb=ScrollThumb;
            FillRound(e.Graphics,new Rectangle(thumb.X,0,thumb.Width,Height),Px(4),Color.FromArgb(75,Color.Black));
            FillRound(e.Graphics,thumb,Px(4),Color.FromArgb(127,Ink));
        }
    }

    private static void DrawShield(Graphics g,Rectangle b,Color ink)
    {
        if(b.Width<2||b.Height<2)return;
        var state=g.Save();
        g.TranslateTransform(b.X,b.Y);
        g.ScaleTransform(b.Width/40f,b.Height/48f);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using var path=new GraphicsPath();
        path.AddLines([new PointF(20,1),new PointF(38,7),new PointF(38,29)]);
        path.AddBezier(38,29,38,38,28,43,20,47);
        path.AddBezier(20,47,11,43,2,38,2,29);
        path.AddLine(2,29,2,7);
        path.CloseFigure();
        using var face=new LinearGradientBrush(new Rectangle(0,0,40,48),Color.FromArgb(131,221,200),Color.FromArgb(44,183,52),90);
        using var pen=new Pen(SystemInformation.HighContrast?ink:Color.FromArgb(166,235,203),1.6f);
        g.FillPath(face,path);
        var clip=g.Save();
        g.SetClip(path,CombineMode.Intersect);
        using var shade=new SolidBrush(Color.FromArgb(132,26,38,47));
        g.FillRectangle(shade,20,0,20,48);
        g.Restore(clip);
        g.DrawPath(pen,path);
        g.Restore(state);
    }

    private sealed class StartLink : Button
    {
        private readonly StartSurface _page;
        private readonly bool _chip;
        internal StartLink(StartSurface page,string title,bool chip=false)
        {
            _page=page;_chip=chip;
            Text=AccessibleName=title;
            UseMnemonic=false;
            Cursor=Cursors.Hand;
            SetStyle(ControlStyles.Opaque|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            GotFocus+=(_,_)=>Invalidate();
            LostFocus+=(_,_)=>Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            var save=g.Save();
            g.TranslateTransform(-Left,-Top);
            _page.PaintScene(new PaintEventArgs(g,Bounds));
            g.Restore(save);
            var ink=SystemInformation.HighContrast?SystemColors.HotTrack:
                !_page.EditorPalette.Light?Color.FromArgb(105,176,255):Color.FromArgb(0,91,173);
            if(_chip){
                FillRound(g,ClientRectangle,Height/2,Color.FromArgb(24,_page.EditorPalette.Light?Color.Black:Color.White));
                ink=_page.Ink;
            }
            using var font=new Font("Segoe UI",LogicalToDeviceUnits(13),FontStyle.Regular,GraphicsUnit.Pixel);
            var text=_chip?Rectangle.Inflate(ClientRectangle,-6,0):ClientRectangle;
            TextRenderer.DrawText(g,Text,font,text,ink,TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);
            if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-1,-1));
        }
    }

    private static void FillRound(Graphics g, Rectangle r, int radius, Color color)
    {
        int d = Math.Min(radius*2,Math.Min(r.Width,r.Height));
        if (d < 1) return;
        using var path = new GraphicsPath();
        path.AddArc(r.Left,r.Top,d,d,180,90);
        path.AddArc(r.Right-d,r.Top,d,d,270,90);
        path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
        path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
        path.CloseFigure();
        using var brush = new SolidBrush(color);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillPath(brush,path);
    }

    private sealed class HomeButton : Button
    {
        private readonly StartSurface _page;
        private readonly int _index;
        private bool _over;
        private PointerTransition? _pointer;
        private void Feedback(float state)=>(_pointer??=new(this)).MoveTo(state);
        private Bitmap? _tileFace;
        private (int Side,int Offset,int Color) _tileFaceKey;
        private static readonly bool RedrawUncachedTile=Environment.GetEnvironmentVariable("SCARFARI_QA_SIDEBAR_OLD_CLOSE")=="1";

        private void PaintTileFace(Graphics g,Rectangle box,int shadowOffset,int bg)
        {
            if (RedrawUncachedTile) { RenderTileFace(g,box,shadowOffset,bg); return; }
            // The wallpaper and tile center move, but six antialiased
            // paths (including the shadows) are identical for this size.
            const int pad=6;
            int side=box.Width;
            var key=(side,shadowOffset,bg);
            if (_tileFace is null || _tileFaceKey!=key) {
                _tileFace?.Dispose();
                _tileFace=new Bitmap(side+2*pad,side+2*pad+shadowOffset,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                _tileFaceKey=key;
                using var canvas=Graphics.FromImage(_tileFace);
                RenderTileFace(canvas,new Rectangle(pad,pad,side,side),shadowOffset,bg);
            }
            g.DrawImageUnscaled(_tileFace,box.X-pad,box.Y-pad);
        }

        private static void RenderTileFace(Graphics g,Rectangle box,int shadowOffset,int bg)
        {
            int side=box.Width;
            for (int i=1;i<=5;i++) {
                var shadow=Rectangle.Inflate(box,i,i);
                shadow.Offset(0,shadowOffset);
                FillRound(g,shadow,side/4+i,Color.FromArgb(5,17,33,58));
            }
            FillRound(g,box,side/4,Color.FromArgb(bg|unchecked((int)0xff000000)));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) {_tileFace?.Dispose();_pointer?.Dispose();}
            base.Dispose(disposing);
        }
        internal HomeButton(StartSurface page,int index,string label)
        {
            _page = page;
            _index = index;
            Text = AccessibleName = label;
            Cursor = Cursors.Hand;
            UseMnemonic = false;
            SetStyle(ControlStyles.Opaque|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            MouseEnter += (_,_) => { _over=true;Feedback(1); };
            MouseLeave += (_,_) => { _over=false;Feedback(0); };
            MouseDown += (_,e) => { if(e.Button==MouseButtons.Left)Feedback(2); };
            MouseUp += (_,_) => Feedback(_over?1:0);
            MouseCaptureChanged+=(_,_)=>{if(!Capture && _pointer!=null)Feedback(_over?1:0);};
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int P(int x) => LogicalToDeviceUnits(x);
            _page.PaintBackdrop(g,Bounds);
            var ink = _page.Ink;
            bool high = SystemInformation.HighContrast;
            const TextFormatFlags center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            using var label = new Font("Segoe UI Semibold",P(12),_index<0?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
            float level=_pointer?.Value??0;
            var box = Rectangle.Inflate(ClientRectangle,-P(6),-P(6));
            if (_index < 0) {
                var colors=_page.EditorPalette;
                ink=high ? SystemColors.ControlText : colors.Ink;
                box=Rectangle.Inflate(ClientRectangle,-P(3),-P(2));
                if(high)FillRound(g,box,box.Height/2,SystemColors.Control);
                else if(!colors.Light){
                    FillRound(g,box,box.Height/2,ChromePalette.Mix(Color.FromArgb(147,147,151),Color.FromArgb(173,173,177),Math.Min(1,level)));
                    ink=Color.FromArgb(18,18,19);
                }
                else if(box.Width>3 && box.Height>3) {
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    using var lens=SafariSearchPopup.Round(box,box.Height/2);
                    using var tint=LiquidMaterial.StartGlassFace(box,colors,hovered:_over || Focused);
                    g.FillPath(tint,lens);
                    LiquidMaterial.StartGlassHighlight(g,lens,box,colors);
                    LiquidMaterial.Rim(g,lens,box,colors,focused:Focused && ShowFocusCues,neutral:true);
                }
                TextRenderer.DrawText(g,"Edit",label,ClientRectangle,ink,center);
            } else {
                box=PaintFavorite(g,ClientRectangle,_page._tileSide,level,Location);
            }
            if (Focused && ShowFocusCues || high)
                ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(box,2,2),ink,_page.BackColor);
        }

        internal Rectangle PaintFavorite(Graphics g,Rectangle slot,int side,float level,Point? origin=null)
        {
            int P(int x)=>LogicalToDeviceUnits(x);
            bool high=SystemInformation.HighContrast;
            const TextFormatFlags center=TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|
                TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix;
            using var label=new Font("Segoe UI Semibold",P(12),FontStyle.Regular,GraphicsUnit.Pixel);
            Point wallpaperOrigin=origin??slot.Location;

                var f = _page._profileFavoriteItems[_index];
                int pad = side < P(50) ? P(3) : P(6);
                float lift=-P(2)*Math.Min(level,1)+P(3)*Math.Max(level-1,0);
                var box = new Rectangle(slot.X+(slot.Width-side)/2,slot.Y+pad+(int)MathF.Round(lift),side,side);
                var (bg,fg,mark,size) = f.Tone switch {
                    "google" => (0xfafafd,0x4285f4,"G",40),
                    "apple" => (0xfafafd,0x686869,"",36),
                    "cloud" => (0xfafafd,0x188ceb,"☁",39),
                    "yahoo" => (0x7529f5,0xffffff,"!",54),
                    "bing" => (0x218def,0xffffff,"B",39),
                    "wiki" => (0xfafafd,0x22232a,"W",33),
                    "facebook" => (0x0866ff,0xffffff,"f",48),
                    "youtube" => (0xfafafd,0xff1733,"▶",27),
                    "x" => (0x000000,0xffffff,f.Mark,43),
                    "linkedin" => (0x0679ad,0xffffff,"L",42),
                    "weather" => (0x063da2,0xffffff,"The\nWeather\nChannel",11),
                    "yelp" => (0xe8334e,0xffffff,f.Mark,39),
                    "tripadvisor" => (0x33db9e,0x101514,"",39),
                    "duckduckgo" => (0xfafafd,0xde5833,"D",39),
                    "reddit" => (0xfafafd,0xff4500,"R",39),
                    "fitgirl" => (0x5b2e9d,0xffffff,"FG",30),
                    "surprise" => (0x713ed3,0xffda51,"★",39),
                    _ => (0xdae8ff,0x38598a,f.Mark.Length>0?f.Mark:"?",33)
                };
                var color = high ? SystemColors.HighlightText : Color.FromArgb(fg|unchecked((int)0xff000000));
                if (high) FillRound(g,box,side/4,SystemColors.Highlight);
                else PaintTileFace(g,box,P(3),bg);
                if(!high && FavoriteLogo.Paint(g,box,f.Tone)){}
                else if (f.Tone == "apple") DrawApple(g,box,color);
                else if(f.Tone=="tripadvisor")DrawOwl(g,box,color);
                else {
                    using var symbol = new Font(f.Tone == "wiki" ? "Georgia" : f.Tone is "cloud" or "youtube" or "webkit" ?
                        "Segoe UI Symbol" : "Segoe UI",size*side/67f, f.Tone is "wiki" or "cloud" ? FontStyle.Regular : FontStyle.Bold,GraphicsUnit.Pixel);
                    TextRenderer.DrawText(g,mark,symbol,box,color,center);
                }
                if(!high && level>1)FillRound(g,box,side/4,Color.FromArgb((int)(32*(level-1)),Color.Black));
                var labelInk=_page.WallpaperInkAt(new Point(wallpaperOrigin.X+slot.Width/2,wallpaperOrigin.Y+side+pad+P(11)));
                TextRenderer.DrawText(g,Text,label,new Rectangle(slot.X,slot.Y+side+pad+P(6),slot.Width,Math.Max(0,slot.Height-side-pad-P(6))),labelInk,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.WordBreak|TextFormatFlags.NoPadding);
            return box;
        }

        private static void DrawOwl(Graphics g,Rectangle box,Color ink)
        {
            var state=g.Save();
            g.TranslateTransform(box.X+box.Width*.13f,box.Y+box.Height*.24f);
            g.ScaleTransform(box.Width/72f,box.Height/72f);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using var pen=new Pen(ink,3.3f){LineJoin=LineJoin.Round};
            using var face=new SolidBrush(ink);
            g.DrawLines(pen,[new PointF(2,12),new PointF(1,5),new PointF(13,6),new PointF(26,1),
                new PointF(40,6),new PointF(52,5),new PointF(51,12)]);
            g.DrawEllipse(pen,2,8,24,23);
            g.DrawEllipse(pen,28,8,24,23);
            g.FillEllipse(face,10,15,8,8);
            g.FillEllipse(face,36,15,8,8);
            g.FillPolygon(face,[new PointF(22,26),new PointF(32,26),new PointF(27,34)]);
            g.Restore(state);
        }

        private static void DrawApple(Graphics g,Rectangle box,Color ink)
        {
            var saved = g.Save();
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TranslateTransform(box.Left+box.Width*.20f,box.Top+box.Height*.17f);
            g.ScaleTransform(box.Width/67f,box.Height/67f);
            using var brush = new SolidBrush(ink);
            using var shape = new GraphicsPath();
            shape.AddBezier(24,14,28,8,36,9,40,14);
            shape.AddBezier(40,14,33,20,34,28,40,31);
            shape.AddBezier(40,31,34,48,30,43,22,41);
            shape.AddBezier(22,41,14,43,10,49,2,28);
            shape.AddBezier(2,28,0,15,7,7,16,11);
            shape.CloseFigure();
            shape.AddBezier(22,11,22,5,27,1,33,1);
            shape.AddBezier(33,1,33,6,29,10,22,11);
            g.FillPath(brush,shape);
            g.Restore(saved);
        }
    }

    internal string EditorDiagnostic {get;private set;}="";
    internal bool CheckSafariStartLayout(string capture)
    {
        if(SystemInformation.HighContrast)return true;
        var prior=Appearance;
        var privacy=_privacy.Checked;
        try {
            _privacy.Checked=true;
            SetAppearance(HomeAppearance.Dark);
            var originalPalette=_editorPalette;
            try {
                SetEditorPalette(ChromePalette.Matching(StartWallpaper.PlainLight));
                using var light=new Bitmap(Width,Height);
                DrawToBitmap(light,ClientRectangle);
                light.Save(Path.ChangeExtension(capture,".light.png"));
                if(light.GetPixel(Px(7),Px(7)).ToArgb()!=StartWallpaper.PlainLight.ToArgb() ||
                    light.GetPixel(_privacyCard.Left+Px(12),_privacyCard.Top+Px(70)).R<235 || Ink.R>100)return false;
                SetEditorPalette(ChromePalette.Matching(StartWallpaper.SolidStartChrome));
                using var bitmap=new Bitmap(Width,Height);
                DrawToBitmap(bitmap,ClientRectangle);
                bitmap.Save(capture);
            return _tiles.Select(t=>t.Text).SequenceEqual(new[]{"Apple","iCloud","Wikipedia","Google","YouTube","DuckDuckGo","FitGirl","Reddit","Surprise"}) &&
                _tiles[0].Top==_tiles[7].Top && _tiles[8].Top>_tiles[0].Top &&
                _privacyCard.Top>_tiles[8].Bottom && _limit>0 && _edit.Right<=Width &&
                bitmap.GetPixel(Px(7),Px(7)).ToArgb()==StartWallpaper.SolidStartColor.ToArgb() &&
                bitmap.GetPixel(_privacyCard.Left+Px(12),_privacyCard.Top+Px(70)).ToArgb()==Color.FromArgb(71,71,71).ToArgb();
            }finally{SetEditorPalette(originalPalette??ChromePalette.Default);}
        } finally {
            SetAppearance(prior);
            _privacy.Checked=privacy;
        }
    }

    private bool CheckEditorSurface()
    {
        if(_options.Width<40 || _options.Height<100 || SystemInformation.HighContrast)return true;
        using var underlay=new Bitmap(_options.Width,_options.Height);
        using(var canvas=Graphics.FromImage(underlay))_options.PaintSurface(canvas,Point.Empty);
        foreach(var row in new Control[]{_heading,_privacy,_background}){
            if(row.Width<30 || row.Height<3 || row.Bottom>=_options.Height)continue;
            using var rendered=new Bitmap(row.Width,row.Height);
            row.DrawToBitmap(rendered,row.ClientRectangle);
            // Sample to the right of the labels and away from hover/focus radius.
            var x=row.Width-3;
            if(rendered.GetPixel(x,1).ToArgb()!=underlay.GetPixel(row.Left+x,row.Top+1).ToArgb()){
                EditorDiagnostic=$"{row.Text}: pixel {rendered.GetPixel(x,1)} versus panel {underlay.GetPixel(row.Left+x,row.Top+1)}";
                return false;
            }
        }
        return true;
    }

    private bool CheckCustomWallpaper()
    {
        if(!_custom.Visible || _custom.AccessibleName!="Custom Wallpaper")return false;
        var folder=Path.Combine(Path.GetTempPath(),"Scarfari-wallpaper-check-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var input=Path.Combine(folder,"input.png");
        var imported=Path.Combine(folder,"wallpaper.png");
        try {
            using(var sample=new Bitmap(90,30)) {
                using(var draw=Graphics.FromImage(sample)) {
                    draw.Clear(Color.FromArgb(29,96,163));
                    draw.FillRectangle(Brushes.Firebrick,0,0,25,30);
                    draw.FillRectangle(Brushes.ForestGreen,65,0,25,30);
                }
                sample.Save(input,System.Drawing.Imaging.ImageFormat.Png);
            }
            if(!StartWallpaper.ImportCustom(input,imported) || !File.Exists(imported))return false;
            SetAppearance(HomeAppearance.Custom);
            if(Appearance!=HomeAppearance.Custom)return false;
            var target=new Rectangle(0,0,72,72);
            using var full=new Bitmap(target.Width,target.Height);
            using(var g=Graphics.FromImage(full))StartWallpaper.PaintWindow(g,target,target,HomeAppearance.Custom);
            using var slice=new Bitmap(30,target.Height);
            using(var g=Graphics.FromImage(slice))
                StartWallpaper.PaintWindow(g,new Rectangle(-22,0,target.Width,target.Height),new Rectangle(0,0,30,target.Height),HomeAppearance.Custom);
            if(!SystemInformation.HighContrast && (full.GetPixel(4,30).ToArgb()!=Color.FromArgb(29,96,163).ToArgb() ||
                full.GetPixel(30,36).ToArgb()!=slice.GetPixel(8,36).ToArgb()))return false;
            _background.Checked=false;
            if(!Dark)return false;
            _background.Checked=true;
            return Appearance==HomeAppearance.Custom;
        } finally {
            SetAppearance(HomeAppearance.Pastel);
            foreach(var f in new[]{input,imported})File.Delete(f);
            Directory.Delete(folder);
        }
    }

    private bool CheckFoldedPaperPicker()
    {
        var light=_papers.OfType<WallpaperSwatch>().Single(tile=>tile.Mode==HomeAppearance.FoldedLight);
        var dark=_papers.OfType<WallpaperSwatch>().Single(tile=>tile.Mode==HomeAppearance.FoldedDark);
        int Luminance(Color c)=>(c.R*2126+c.G*7152+c.B*722)/10000;
        bool Valid(WallpaperSwatch tile) {
            int target=Array.IndexOf(_papers,tile)+1;
            for (int attempt=0;!tile.Visible && attempt<_papers.Length;attempt++) {
                if(target<_wallpaperIndex)_wallpaperPrevious.PerformClick();
                else _wallpaperNext.PerformClick();
            }
            if(!tile.Visible)return false;
            tile.PerformClick();
            bool active=Appearance==tile.Mode && _background.Checked && tile.AccessibleDescription=="Selected";
            if(active && tile.Mode is HomeAppearance.FoldedLight or HomeAppearance.FoldedDark or
                HomeAppearance.TidalCoast or HomeAppearance.BotanicalSketch or HomeAppearance.MidnightAurora or
                HomeAppearance.TerrazzoStudio or HomeAppearance.NightGrid &&
                Environment.GetEnvironmentVariable("SCARFARI_QA_EDITOR_CAPTURES") is { } folder &&
                Path.IsPathFullyQualified(folder) && Directory.Exists(folder)) {
                using var picture=new Bitmap(Width,Height);
                DrawToBitmap(picture,ClientRectangle);
                picture.Save(Path.Combine(folder,tile.Mode+"-editor.png"));
            }
            return active;
        }
        // Legacy choices must keep restoring from disk, but no longer occupy slots.
        var retired=new[]{HomeAppearance.FoldedRose,HomeAppearance.FoldedGold};
        if(_papers.OfType<WallpaperSwatch>().Any(tile=>retired.Contains(tile.Mode)) ||
            retired.Any(mode=>!StartWallpaper.CheckBuiltInChoiceOnDisk(mode)) || !Valid(light) || !Valid(dark))return false;
        if(!SystemInformation.HighContrast) {
            using var frame=new Bitmap(480,300);
            using var g=Graphics.FromImage(frame);
            var bounds=new Rectangle(Point.Empty,frame.Size);
            StartWallpaper.PaintStart(g,bounds,bounds,Appearance);
            var darkColors=new[]{ frame.GetPixel(32,16),frame.GetPixel(90,136),frame.GetPixel(123,274),frame.GetPixel(447,270) };
            if(darkColors.Distinct().Count()!=4 || darkColors.Any(c=>Luminance(c)>140) || !Valid(light))return false;
            StartWallpaper.PaintStart(g,bounds,bounds,Appearance);
            var lightColors=new[]{ frame.GetPixel(32,16),frame.GetPixel(90,136),frame.GetPixel(123,274),frame.GetPixel(447,270) };
            if(lightColors.Distinct().Count()!=4 || lightColors.Zip(darkColors).Any(p=>Luminance(p.First)<=Luminance(p.Second)+16))return false;
        }
        if(!Valid(dark))return false;
        _background.Checked=false;
        _background.Checked=true;
        if(Appearance!=HomeAppearance.FoldedDark)return false;
        var newMotifs=new[]{HomeAppearance.TidalCoast,HomeAppearance.BotanicalSketch,HomeAppearance.MidnightAurora,HomeAppearance.TerrazzoStudio,HomeAppearance.NightGrid};
        foreach(var mode in newMotifs){
            var tile=_papers.OfType<WallpaperSwatch>().Single(candidate=>candidate.Mode==mode);
            if(!Valid(tile) || !StartWallpaper.CheckBuiltInChoiceOnDisk(mode))return false;
        }
        if(!SystemInformation.HighContrast && !CheckMotifColors())return false;
        ScrollGallery(-_wallpaperIndex);
        return true;
    }

    private static bool CheckMotifColors()
    {
        var water=StartWallpaper.At(.10f,.05f,HomeAppearance.TidalCoast);
        var sand=StartWallpaper.At(.85f,.92f,HomeAppearance.TidalCoast);
        var paper=StartWallpaper.At(.50f,.52f,HomeAppearance.BotanicalSketch);
        var night=StartWallpaper.At(.50f,.92f,HomeAppearance.MidnightAurora);
        var plaster=StartWallpaper.At(.51f,.41f,HomeAppearance.TerrazzoStudio);
        var blueprint=StartWallpaper.At(.45f,.81f,HomeAppearance.NightGrid);
        return plaster.R>plaster.B+10 && blueprint.B>blueprint.R+12 && blueprint.G<80 &&
            water.B>water.R+20 && sand.R>sand.B+20 &&
            paper.R>175 && paper.G>175 && night.B>night.R && night.G<55;
    }

    private bool CheckSections()
    {
        var flags=CurrentSectionOptions;
        var initial=_sectionOrder.ToArray();
        var originalViewed=_viewed;
        var fixture=Path.Combine(Path.GetTempPath(),"Scarfari-StartPage-"+Guid.NewGuid().ToString("N")+".txt");
        int Top(Section section)=>section switch{
            Section.Favorites=>_top,Section.Privacy=>_privacyTop,Section.Viewed=>_viewedTop,
            Section.Suggestions=>_suggestionsTop,Section.Recent=>_recentTop,Section.Reading=>_readingTop,_=>-1
        };
        bool Positions(){
            var grid=GetFavoriteGrid(Width);
            int Extent(Section section)=>section switch{
                Section.Favorites=>grid.Grid,Section.Privacy=>_privacy.Checked?Px(340):0,
                Section.Viewed=>ViewedExtent,Section.Suggestions=>SuggestionExtent,Section.Recent=>RecentExtent,Section.Reading=>ReadingExtent,_=>0
            };
            for(int i=0;i<_sectionOrder.Length;i++){
                var section=_sectionOrder[i];
                var toggle=SectionToggle(section);var grip=_sectionGrips[section];
                if(toggle.Top!=grip.Top || toggle.Right>grip.Left || toggle.Height!=grip.Height ||
                    (i>0 && SectionToggle(_sectionOrder[i-1]).Bottom>toggle.Top) ||
                    (i>0 && Top(section)!=Top(_sectionOrder[i-1])+Extent(_sectionOrder[i-1])))return false;
            }
            return _background.Top>=SectionToggle(_sectionOrder[^1]).Bottom;
        }
        try{
            foreach(var section in initial)SectionToggle(section).Checked=true;
            SetViewedSites([new ViewedSite("example.test","https://example.test/",DateTimeOffset.UtcNow,1,null)]);
            if(_sectionGrips.Count!=6 || !Positions())return false;
            // Each real grip moves its associated whole row. Cycling through
            // every row also tests the last row's wrap to the first slot.
            foreach(var section in initial){
                int before=Array.IndexOf(_sectionOrder,section);
                _sectionGrips[section].PerformClick();
                if(Array.IndexOf(_sectionOrder,section)!=(before+1)%6 || !Positions())return false;
            }
            // Start on the first row and drag across the entire list, using
            // synthetic HWND mouse messages; the real cursor never moves.
            var moving=_sectionOrder[0];var grip=_sectionGrips[moving];
            var start=grip.PointToScreen(new Point(grip.Width/2,grip.Height/2));
            void Send(int message,int buttons,Point screen){
                var pt=grip.PointToClient(screen);
                WindowChrome.SendPointerMessage(grip.Handle,message,buttons,pt);
            }
            Send(0x0201,1,start);
            var finish=new Point(start.X,start.Y+Px(125));
            Send(0x0200,1,finish);
            Send(0x0202,0,finish);
            if(_sectionOrder[^1]!=moving || !Positions())return false;
            grip.Step?.Invoke(-1);
            if(_sectionOrder[4]!=moving || !Positions())return false;
            // Hidden content contributes no height; it still has an editor grip.
            SectionToggle(moving).Checked=false;
            _sectionGrips[moving].PerformClick();
            if(_sectionOrder[^1]!=moving || !Positions())return false;
            int limit=_limit;ScrollBy(int.MaxValue);
            if(_offset!=limit || !Positions())return false;
            ScrollBy(-_offset);
            WriteSectionOptions(fixture,CurrentSectionOptions,_sectionOrder);
            var saved=ReadSectionOptions(fixture);
            if(saved.Flags!=CurrentSectionOptions || !saved.Order.SequenceEqual(_sectionOrder))return false;
            File.WriteAllText(fixture,"15");
            var legacy=ReadSectionOptions(fixture);
            if(!legacy.Order.SequenceEqual(LegacyOrder(true)) || (legacy.Flags&8)==0)return false;
            File.WriteAllText(fixture,"7");
            if(!ReadSectionOptions(fixture).Order.SequenceEqual(LegacyOrder(false)))return false;
            File.WriteAllText(fixture,"15"+Environment.NewLine+"Favorites,Favorites,Viewed,Recent,Reading,Suggestions");
            if(!ReadSectionOptions(fixture).Order.SequenceEqual(LegacyOrder(true)))return false;
            // The existing content/branding fixtures expect the old default order.
            _sectionOrder=LegacyOrder(false);Relayout();
            return CheckExtraSections();
        }finally{
            _sectionOrder=initial;
            _favorites.Checked=(flags&1)!=0;
            _privacy.Checked=(flags&4)!=0;
            _showSuggestions.Checked=(flags&16)!=0;
            _showRecentlyClosed.Checked=(flags&32)!=0;
            _showReading.Checked=(flags&64)!=0;
            _showViewed.Checked=(flags&256)!=0;
            SetViewedSites(originalViewed);Relayout();
            if(File.Exists(fixture))File.Delete(fixture);
        }
    }

    private bool CheckOptionsGeometry()
    {
        if (FindForm() is not { } form) return false;
        var size=form.ClientSize;
        var focus=FindForm()?.ActiveControl;
        try {
            bool AtSize() => _options.Right==_edit.Right && _options.Bottom<_edit.Top &&
                _options.Left>=0 && _options.Top>=0 && !_options.HorizontalScroll.Visible &&
                _background.ClientRectangle.Width>=Px(120) && _galleryScrollbar.Visible &&
                _options.ClientRectangle.Contains(_galleryScrollbar.Bounds) &&
                _papers.Prepend(_custom).Count(tile=>tile.Visible)==VisibleSwatches &&
                _papers.Prepend(_custom).Where(tile=>tile.Visible)
                    .All(tile=>_options.ClientRectangle.Contains(tile.Bounds));
            if(!AtSize()) return false;
            form.ClientSize=new Size(Px(570),Px(390));
            PerformLayout();
            return AtSize();
        } finally { form.ClientSize=size; PerformLayout(); focus?.Focus(); }
    }

    private bool CheckNativeGalleryScrollbar()
    {
        if(!_galleryScrollbar.Visible || _wallpaperIndex!=0 ||
            _galleryScrollbar.AccessibilityObject.Role!=AccessibleRole.ScrollBar)return false;
        var thumb=_galleryScrollbar.Thumb;
        int y=thumb.Top+thumb.Height/2;
        int center=thumb.Left+thumb.Width/2;
        int right=_galleryScrollbar.Width-2;
        var control=_galleryScrollbar.Handle;
        if(WindowChrome.TestImmediateChild(_options.Handle,new Point(_galleryScrollbar.Left+center,_galleryScrollbar.Top+y))!=control)return false;
        var choice=Appearance;
        void Send(int message,int buttons,int x)=>WindowChrome.SendPointerMessage(control,message,buttons,new Point(x,y));
        Send(0x0201,1,center); // Press inside the thumb.
        Send(0x0200,1,right);
        Send(0x0202,0,right);
        if(_wallpaperIndex!=GalleryMaximum || !_papers[^1].Visible || Appearance!=choice)return false;
        Send(0x0201,1,2);      // Click the track left of the thumb.
        Send(0x0202,0,2);
        if(_wallpaperIndex!=0 || !_custom.Visible || Appearance!=choice)return false;
        Send(0x0201,1,right);  // Click at the other end without dragging.
        Send(0x0202,0,right);
        if(_wallpaperIndex!=GalleryMaximum || Appearance!=choice)return false;
        _galleryScrollbar.AccessibilityObject.Value="1";
        return _wallpaperIndex==0 && _custom.Visible && Appearance==choice;
    }

    internal bool CheckEditor(Func<bool>? verifySolid=null)
    {
        if(!CheckEditorAnimationForFixture())return false;
        _editorSnapForFixture=true;
        try{return CheckEditorControls(verifySolid);}
        finally{_editorSnapForFixture=false;}
    }
    private bool CheckEditorControls(Func<bool>? verifySolid)
    {
        _edit.PerformClick();
        ScrollGallery(-_wallpaperIndex);
        if (!Editing || !CheckOptionsGeometry() || !CheckNativeGalleryScrollbar() || !CheckCustomWallpaper() || !CheckSections()) return false;
        if(!CheckFoldedPaperPicker())return false;
        _papers.OfType<WallpaperSwatch>().Single(tile=>tile.Mode==HomeAppearance.Pink).PerformClick();
        _favorites.Checked = false;
        if (Appearance != HomeAppearance.Pink || _tiles[0].Visible) return false;
        _background.Checked = false;
        if (!Dark || !CheckEditorSurface() || (verifySolid is not null && !verifySolid())) return false;
        _background.Checked = true;
        if (Appearance != HomeAppearance.Pink) return false;
        _papers.OfType<WallpaperSwatch>().Single(tile=>tile.Mode==HomeAppearance.Pastel).PerformClick();
        _favorites.Checked = true;
        _edit.PerformClick();
        return !Editing && _tiles[0].Visible && Appearance == HomeAppearance.Pastel;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) {
            ClearSuggestionIcons();
            DisposeEditorMotion();
            _startTexture?.Dispose();
            _wallpaperTooltips.Dispose();
            _heading.Font.Dispose();
        }
        base.Dispose(disposing);
    }
}
