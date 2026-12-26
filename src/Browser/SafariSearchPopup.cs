using System.Drawing.Drawing2D;

internal sealed class SafariSearchPopup : Control
{
    internal sealed record Item(string Title,string Hint,string Target,bool IsSearch,string Section="",Tab? OpenTab=null);
    // Row bounds are shared by painting, clipping, keyboard navigation and hit testing.
    private readonly List<(Rectangle Rect,string Header)> _layout=new(10);
    private Font? _caption, _heading, _symbol;
    private Item[] _items=[];
    private readonly AnimationPulse _motion=new();
    private readonly PopupShadow _shadow=new();
    private long _start;
    private double _fromHeight,_targetHeight,_velocity,_duration;
    internal bool Closing=>_motion.Enabled && _targetHeight==0;
    private int _selected,_hover=-1,_shown;
    private HomeAppearance? _art;
    private ChromePalette _palette=ChromePalette.Default;
    private Size _frame;
    private GlassBackdrop? _glass;
    private int _sceneEpoch,_clipWidth;
    internal void RequestWebsiteBackdrop(Browser browser)
    {
        int epoch=++_sceneEpoch;
        browser.RequestWebsitePopupScene(image=> {
            if(!Visible || IsDisposed || epoch!=_sceneEpoch){image.Dispose();return;}
            if(_glass?.IsWebsiteRaster==true && !image.IsWebsiteRaster){image.Dispose();return;}
            _glass?.Dispose(); _glass=image; Invalidate();
        },()=>Visible && !IsDisposed && epoch==_sceneEpoch);
    }
    internal bool HasWebsiteRasterForFixture => _glass is { IsWebsiteRaster:true, IsFreshWebsite:true };
    internal void SetBackdrop(GlassBackdrop? backdrop) { _sceneEpoch++; _glass?.Dispose(); _glass=backdrop; Invalidate(); }
    private int Px(int value)=>LogicalToDeviceUnits(value);
    private int RowHeight=>Px(25);
    private int HeaderHeight=>Px(24);
    internal event Action<Item>? Picked;
    internal Item? Selection => _selected>=0 && _selected<_items.Length ? _items[_selected] : null;
    internal int Count => _items.Length;
    internal SafariSearchPopup()
    {
        Font=ChromeText.Default;
        Visible=false; TabStop=false;
        AccessibleName="Address suggestions";
        AccessibleRole=AccessibleRole.List;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Opaque,true);
        _motion.Tick+=(_,_)=>Animate();
        MouseLeave+=(_,_)=>{_hover=-1;Invalidate();};
    }
    internal static Item[] Match(string query,string engine,IEnumerable<(string Title,string Address)> sources,
        IEnumerable<(Tab Tab,string Title,string Address)>? open=null,
        IEnumerable<(string Title,string Address)>? saved=null,
        IEnumerable<(string Title,string Address)>? reading=null,bool suggestedWebsites=true)
    {
        query=query.Trim();
        if(query.Length==0) return [];
        var items=new List<Item>();
        var target=Browser.ResolveInput(query,engine);
        if (!Uri.TryCreate(target,UriKind.Absolute,out var resolved) || resolved.Scheme is not ("http" or "https") || resolved.UserInfo.Length!=0) return [];
        bool isSearch=target==BrowserPreferences.Query(engine,query);
        var seen=new HashSet<string>(StringComparer.Ordinal);
        bool Matches(string title,string address,out Uri? uri) =>
            Uri.TryCreate(address,UriKind.Absolute,out uri) && uri.Scheme is "http" or "https" && uri.UserInfo.Length==0 &&
            (title.Contains(query,StringComparison.OrdinalIgnoreCase) || uri.Host.Contains(query,StringComparison.OrdinalIgnoreCase)
            || uri.AbsoluteUri.Equals(query,StringComparison.OrdinalIgnoreCase));
        if(open!=null)foreach(var row in open) {
            if(items.Count>=3)break;
            if(Matches(row.Title,row.Address,out var site)&&seen.Add(site!.AbsoluteUri))
                items.Add(new(row.Title,site.Host,site.AbsoluteUri,false,"Switch to Tab",row.Tab));
        }
        void AddSites(IEnumerable<(string Title,string Address)>? sites,string section) {
            if(sites is null)return;
            foreach(var row in sites) {
                if(items.Count>=8)break;
                if(!Matches(row.Title,row.Address,out var site)||!seen.Add(site!.AbsoluteUri))continue;
                var host=site.Host.StartsWith("www.",StringComparison.OrdinalIgnoreCase)?site.Host[4..]:site.Host;
                items.Add(new(string.IsNullOrWhiteSpace(row.Title)?host:row.Title,host,site.AbsoluteUri,false,section));
            }
        }
        AddSites(sources,"Favorites");
        // The Tahoe Start Page grid does not include YouTube. Keep its address shortcut local.
        if(suggestedWebsites)
            AddSites([("YouTube","https://www.youtube.com/"),("GitHub","https://github.com/"),
                ("Internet Archive","https://archive.org/"),("Project Gutenberg","https://www.gutenberg.org/"),
                ("Wiktionary","https://www.wiktionary.org/"),("Mozilla Developer Network","https://developer.mozilla.org/")],"Suggested Websites");
        AddSites(saved,"Bookmarks and History");
        AddSites(reading,"Reading List");
        int best=items.FindIndex(i=>i.Target==target);
        if(best<0 && isSearch)best=items.FindIndex(i=>(i.Section is "Favorites" or "Suggested Websites") && i.Hint.StartsWith(query,StringComparison.OrdinalIgnoreCase));
        if(best>=0) {
            var hit=items[best];items.RemoveAt(best);
            items.Insert(0,hit with {Section=hit.OpenTab==null?"Top Hit":"Switch to Tab"});
        }
        if(isSearch || !seen.Contains(target))
            items.Insert(best>=0?1:0,new(query,isSearch?"":resolved.Host,target,isSearch,isSearch?engine+" Suggestions":"Top Hit"));
        return items.ToArray();
    }
    internal static Item[] QuickAccess(IEnumerable<(string Title,string Address)> saved,IEnumerable<(string Label,string Url)>? favorites=null)
    {
        var rows=new List<Item>(8);
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var entry in saved) {
            if(rows.Count>=4)break;
            if(BrowserPreferences.ValidateHomepage(entry.Address) is not {} url || !seen.Add(url))continue;
            rows.Add(new(entry.Title,new Uri(url).Host,url,false,"Bookmarks and History"));
        }
        foreach(var entry in favorites??StartPage.Favorites.Select(f=>(f.Label,f.Url))) {
            if(rows.Count>=8)break;
            if(seen.Add(entry.Url))rows.Add(new(entry.Label,new Uri(entry.Url).Host,entry.Url,false,"Favorites"));
        }
        return rows.ToArray();
    }
    internal void ShowItems(Item[] items,Rectangle anchor,Rectangle client,HomeAppearance? art,ChromePalette palette,bool animate,bool preview=false)
    {
        if(items.Length==0 || client.Width<Px(200)) { Dismiss(animate && items.Length==0);return; }
        bool first=!Visible;
        _items=items;_art=art;_palette=PopupMaterial.GlassPalette(palette);_frame=client.Size;
        _selected=preview?-1:0;_hover=-1;
        Place(anchor,client,animate && GlassMotion.Enabled,first);
        if(_layout.Count==0) { Dismiss();return; }
        Visible=true;
        PopupMaterial.SetNativeOpacity(Handle,PopupMaterial.WebsiteOpacity(art is null,_palette.Light));
        BringToFront();UpdateShadow();Invalidate();
    }
    internal void AppendSearchSuggestions(IEnumerable<Item> suggestions)
    {
        if(!Visible || Closing)return;
        var selected=Selection;
        var baseline=_items.Length;
        var additions=suggestions.Where(s=>!_items.Any(x=>x.Target==s.Target)).Take(3).ToArray();
        if(additions.Length==0)return;
        int i=Array.FindIndex(_items,x=>x.IsSearch);
        i=i<0?baseline:i+1;
        _items=[.._items.Take(i),..additions,.._items.Skip(i)];
        _selected=selected is null?-1:Array.IndexOf(_items,selected);
        _hover=-1;
        if(FindForm() is Browser browser)
            browser.RefreshSmartSearchBounds(this);
        else Invalidate();
    }
    internal void Reposition(Rectangle anchor,Rectangle client)
    {
        if(!Visible) return;
        if(Closing){Dismiss();return;}
        _frame=client.Size;Place(anchor,client,_motion.Enabled,false);
        if(_layout.Count==0){Dismiss();return;}
        _selected=Math.Min(_selected,_layout.Count-1);
        Invalidate();
    }
    private void Place(Rectangle anchor,Rectangle client,bool animate,bool first)
    {
        _layout.Clear();
        int margin=Px(8), gap=Px(8);
        int width=Math.Min(client.Width-2*margin,Math.Max(anchor.Width,Px(720)));
        if(width<Px(160))return;
        int x=Math.Clamp(anchor.Left+(anchor.Width-width)/2,client.Left+margin,client.Right-width-margin);
        int y=anchor.Bottom+gap;
        int available=Math.Max(0,client.Bottom-y-margin);
        int top=Px(8);
        string last="";
        foreach(var item in _items) {
            var header=item.Section==last || item.Section=="Top Hit" ? "" : item.Section;
            int h=item.Section=="Top Hit"?Px(45):item.OpenTab!=null?Px(34):RowHeight;
            if(header.Length>0)top+=HeaderHeight;
            if(top+h+Px(8)>available)break;
            _layout.Add((new Rectangle(Px(8),top,width-Px(16),h),header));
            last=item.Section;top+=h;
        }
        if(_layout.Count==0)return;
        int target=_layout[^1].Rect.Bottom+Px(8);
        int from=first?Px(8):Math.Min(_shown,available);
        SetBounds(x,y,width,animate?Math.Max(from,target):target);
        if(!animate || from==target){
            _motion.Stop();
            _targetHeight=target;
            SetClip(target);
        }else if(!first && _motion.Enabled && _targetHeight==target && _shown==from){
            SetClip(from);
        }else{
            Slide(from,target,first?GlassMotion.OpenMs:GlassMotion.HoverMs);
        }
    }
    private void Slide(int from,int to,int ms)
    {
        if(_motion.Enabled && _duration>0){
            var (_,vel)=GlassMotion.DampedSpring(_fromHeight,_targetHeight,_velocity,GlassMotion.Elapsed(_start),_duration);
            _fromHeight=from;
            _velocity=vel;
        } else {
            _fromHeight=from;
            _velocity=0;
        }
        _targetHeight=to;
        _duration=ms;
        _start=GlassMotion.Now;
        SetClip(from);
        _motion.Start();
    }
    private void Animate()=>ApplyProgress(GlassMotion.Progress(_start,_duration));
    private void ApplyProgress(float progress){
        if (!Visible || IsDisposed) { _motion.Stop();return; }
        double elapsed=Math.Clamp(progress,0f,1f)*_duration;
        var (pos,_)=GlassMotion.DampedSpring(_fromHeight,_targetHeight,_velocity,elapsed,_duration);
        int height=(int)Math.Round(pos);
        if(Closing && height<Px(5)){_velocity=0;Dismiss();return;}
        if(height!=_shown){SetClip(height);Invalidate();}
        if(progress>=1){
            _velocity=0;
            _motion.Stop();
            if(Height!=(int)_targetHeight)Height=(int)_targetHeight;
        }
    }
    internal bool CheckTransition(Rectangle anchor,Rectangle client)
    {
        if(!GlassMotion.Enabled)return true;
        Item[] rows=QuickAccess([]);
        ShowItems(rows,anchor,client,null,_palette,true);
        if(PopupMaterial.WebsiteOpacity(true,_palette.Light)<255 &&
            !PopupMaterial.HasNativeOpacity(Handle,PopupMaterial.WebsiteAlpha))return false;
        int initial=_shown;
        ApplyProgress(.5f);
        int middle=_shown;
        if(initial>=middle || middle>=Height)return false;
        Dismiss(true);
        if(!Closing || Selection!=null || Hit(new Point(40,40))!=-1)return false;
        ApplyProgress(.4f);
        int reversing=_shown;
        ShowItems(rows,anchor,client,null,_palette,true);
        if(PopupMaterial.WebsiteOpacity(true,_palette.Light)<255 &&
            !PopupMaterial.HasNativeOpacity(Handle,PopupMaterial.WebsiteAlpha))return false;
        if(Closing || _shown!=reversing || reversing>=middle)return false;
        ApplyProgress(1);
        int tall=Height;
        ShowItems(rows[..1],anchor,client,null,_palette,true);
        if(_shown!=tall)return false;
        ApplyProgress(1);
        if(Height>=tall || _shown!=Height || _motion.Enabled)return false;
        Dismiss(true);
        ApplyProgress(1);
        return !Visible && !_motion.Enabled && !_shadow.IsShowingForCheck;
    }
    private void SetClip(int h)
    {
        if(h<1 || Width<1) return;
        if(_shown==h && _clipWidth==Width)return;
        _clipWidth=Width;
        _shown=h;
        using var shape=Round(new Rectangle(0,0,Width,h),Px(20));
        var old=Region; Region=new Region(shape); old?.Dispose();UpdateShadow();
    }
    private void UpdateShadow()
    {
        if(!Visible || !IsHandleCreated || _shown<6 || Width<6){_shadow.Dispose();return;}
        var shown=new Rectangle(0,0,Width,Math.Min(Height,_shown));
        using var shape=Round(shown,Px(20));
        _shadow.Show(this,shape,Px(20),visibleBounds:shown);
    }
    protected override void OnLocationChanged(EventArgs e){base.OnLocationChanged(e);if(_shadow is not null)UpdateShadow();}
    protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(_shadow is not null)UpdateShadow();}
    private Control? _shadowParent;
    protected override void OnParentChanged(EventArgs e)
    {
        if(_shadowParent is not null)_shadowParent.Move-=ParentMoved;
        base.OnParentChanged(e);
        _shadowParent=Parent;
        if(_shadowParent is not null)_shadowParent.Move+=ParentMoved;
        if(_shadow is not null)UpdateShadow();
    }
    private void ParentMoved(object? sender,EventArgs e)=>UpdateShadow();
    internal void Dismiss(bool animate=false)
    {
        _selected=_hover=-1;
        if(animate && Visible && _shown>Px(8) && GlassMotion.Enabled){
            if(!Closing)Slide(_shown,0,GlassMotion.CloseMs);
            return;
        }
        _motion.Stop(); Visible=false; _items=[]; _layout.Clear(); SetBackdrop(null);
        if(IsHandleCreated)PopupMaterial.SetNativeOpacity(Handle,255);
    }
    internal void MoveSelection(int direction)
    {
        int displayed=_layout.Count;
        if(displayed==0 || Closing)return;
        _hover=-1;_selected=_selected<0?(direction>0?0:displayed-1):(_selected+direction+displayed)%displayed;
        Invalidate();
    }
    protected override void WndProc(ref Message m)
    {
        if(m.Msg==0x21){ m.Result=new IntPtr(3);return; } // MA_NOACTIVATE: keep typing focus.
        base.WndProc(ref m);
    }
    private int Hit(Point p) {
        if(!Closing && p.Y<_shown)for(int i=0;i<_layout.Count;i++)if(_layout[i].Rect.Contains(p))return i;
        return -1;
    }
    protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);int hit=Hit(e.Location);if(hit!=_hover){_hover=hit;Invalidate();}}
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e); int row=Hit(e.Location);
        if(e.Button==MouseButtons.Left && row>=0 && row<_items.Length) Picked?.Invoke(_items[row]);
    }
    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        var area=new Rectangle(0,0,Width,Math.Min(Height,_shown));
        if(area.Width<4 || area.Height<4)return;
        var bounds=area;
        using var shape=Round(bounds,Px(20));
        bool contrast=SystemInformation.HighContrast;
        bool scene=_glass?.HasOwnedPixels==true;
        bool wallpaper=_art is { } artValue && artValue!=HomeAppearance.Dark;
        PopupMaterial.PaintWebMenuFrost(g,shape,bounds,_palette,drawUnderlay: scene || wallpaper ? canvas=>{
            if (scene && _glass is { } backdrop) backdrop.Paint(canvas,Location);
            else if (_art is { } art && art!=HomeAppearance.Dark)
                StartWallpaper.PaintSoftWindow(canvas,new Rectangle(-Left,-Top,_frame.Width,_frame.Height),area,art,forPopup:true);
        } : null,startScene:scene,websiteFrost:_glass?.IsFreshWebsite==true);
        Color ink=contrast?SystemColors.WindowText:_palette.Ink;
        Color muted=contrast?SystemColors.GrayText:_palette.Muted;
        const TextFormatFlags flags=TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis;
        var header=_heading??=new Font("Segoe UI Semibold",9.25f);
        var caption=_caption??=new Font("Segoe UI Semibold",8.5f);
        var iconFont=_symbol??=new Font("Segoe MDL2 Assets",10);
        for(int i=0;i<_layout.Count;i++) {
            var (row,section)=_layout[i];
            if(row.Top-HeaderHeight>_shown)break;
            if(section.Length>0)TextRenderer.DrawText(g,section,header,new Rectangle(Px(15),row.Top-HeaderHeight,Width-Px(30),HeaderHeight),muted,flags);
            var item=_items[i];
            bool selected=i==_selected;
            bool hovered=i==_hover;
            bool highlighted=selected||hovered;
            if(highlighted) {
                using var band=Round(row,Px(item.Section=="Top Hit"?12:7));
                using var fill=new SolidBrush(selected?LiquidMaterial.SelectionSolid(_palette.Light):LiquidMaterial.Hover(_palette.Light));
                g.FillPath(fill,band);
            }
            Color rowInk=highlighted && contrast ? SystemColors.HighlightText : selected ? Color.White : ink;
            Color rowMuted=highlighted && contrast ? SystemColors.HighlightText : selected ? Color.White : muted;
            string glyph=item.IsSearch?"\uE721":item.OpenTab!=null?"\uE8C8":item.Section=="Reading List"?"\uE736":"\uE774";
            TextRenderer.DrawText(g,glyph,iconFont,new Rectangle(row.Left+Px(8),row.Top,Px(26),row.Height),rowInk,flags);
            if(item.Section=="Top Hit") {
                TextRenderer.DrawText(g,item.Title,header,new Rectangle(Px(40),row.Top+Px(5),Width-Px(60),Px(19)),rowInk,flags);
                TextRenderer.DrawText(g,item.Hint,caption,new Rectangle(Px(40),row.Top+Px(22),Width-Px(60),Px(17)),rowMuted,flags);
                continue;
            }
            int hintWidth=Math.Min(Width/3,TextRenderer.MeasureText(item.Hint,Font).Width+Px(6));
            int x=row.Left+Px(35), avail=Math.Max(2,row.Right-Px(8)-x);
            TextRenderer.DrawText(g,item.Title,Font,new Rectangle(x,row.Top,Math.Max(2,avail-hintWidth-Px(5)),row.Height),rowInk,flags);
            TextRenderer.DrawText(g,item.Hint,Font,new Rectangle(row.Right-hintWidth-Px(8),row.Top,hintWidth,row.Height),rowMuted,flags|TextFormatFlags.Right);
        }
    }
    internal static GraphicsPath Round(Rectangle rect,int radius)
    {
        var result=new GraphicsPath();
        int d=Math.Max(1,Math.Min(radius*2,Math.Min(rect.Width,rect.Height)));
        result.AddArc(rect.Left,rect.Top,d,d,180,90);result.AddArc(rect.Right-d,rect.Top,d,d,270,90);
        result.AddArc(rect.Right-d,rect.Bottom-d,d,d,0,90);result.AddArc(rect.Left,rect.Bottom-d,d,d,90,90);result.CloseFigure();
        return result;
    }
    protected override void Dispose(bool disposing){if(disposing){if(_shadowParent is not null)_shadowParent.Move-=ParentMoved;_shadow.Dispose();_motion.Dispose();_glass?.Dispose();_symbol?.Dispose();_caption?.Dispose();_heading?.Dispose();}base.Dispose(disposing);}
}
