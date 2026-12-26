internal sealed partial class Browser
{
    private ScarfariContextMenu NewBrowserMenu()=>new(()=>_toolbar.Palette,PaintContextBackdrop,popupScene:CaptureStartPopupScene);
    internal (GlassBackdrop Image,Point Origin)? CaptureStartPopupScene()
    {
        // Only built-in Start Page pixels; never read a website, desktop or other window.
        if(!_home.Visible || !_home.IsHandleCreated || !PopupMaterial.AllowsTransparency) return null;
        return CreateGlassBackdrop() is {} scene ? (scene,PointToScreen(Point.Empty)) : null;
    }
    internal void PaintContextBackdrop(Graphics canvas,Point menuScreen)
    {
        // Fallback only for app-owned wallpaper; website pixels use an authorized lease.
        if (!IsHandleCreated || !PopupMaterial.AllowsTransparency) return;
        Point origin=PointToScreen(Point.Empty);
        if(!_home.Visible)return;
        if(_homeAppearance==HomeAppearance.Dark)return;
        var frame=new Rectangle(origin.X-menuScreen.X,origin.Y-menuScreen.Y,ClientSize.Width,ClientSize.Height);
        StartWallpaper.PaintSoftWindow(canvas,frame,Rectangle.Ceiling(canvas.VisibleClipBounds),_homeAppearance,forPopup:true);
    }
    private bool CheckActualStartFrost()
    {
        if(!PopupMaterial.AllowsTransparency) return true;
        var area=_home.Favorite(6);
        var sample=PointToClient(area.PointToScreen(new Point(area.Width/2,area.Height/2)));
        if(CaptureStartPopupScene() is not {} capture)return false;
        using var actual=capture.Image;
        int seen=_home.SceneCapturesForCheck;
        using var again=CreateGlassBackdrop();
        if(again is null || seen!=_home.SceneCapturesForCheck || !again.IsStartScene)return false;
        if(!actual.IsStartScene)return false;
        using var fixture=new Bitmap(32,32);
        using var wallpaper=new Bitmap(32,32);
        var pos=new Point(sample.X-16,sample.Y-16);
        using(var g=Graphics.FromImage(fixture))actual.Paint(g,pos);
        var screen=PointToScreen(pos);
        using(var g=Graphics.FromImage(wallpaper))PaintContextBackdrop(g,screen);
        var one=fixture.GetPixel(16,16);
        var two=wallpaper.GetPixel(16,16);
        if(Math.Abs(one.R-two.R)+Math.Abs(one.G-two.G)+Math.Abs(one.B-two.B)<20)return false;
        if(_home.ContextMenuStrip is not ScarfariContextMenu menu)return false;
        menu.Show(_home,_home.PointToClient(area.PointToScreen(Point.Empty)));
        bool ok=menu.Visible && menu.HasStartSceneForFixture;
        menu.Close();
        return ok && !menu.HasStartSceneForFixture;
    }

    private void DisposeMenuAfterClose(ContextMenuStrip menu)
    {
        // ToolStrip raises Closed inside SetVisibleCore, before it finishes with its HWND.
        // Never destroy that HWND from the Closed callback.
        EventHandler? onBrowserDisposed=null;
        void DisposeOnNextTurn() {
            Disposed-=onBrowserDisposed;
            if(!menu.IsDisposed)menu.Dispose();
        }
        onBrowserDisposed=(_,_)=>DisposeOnNextTurn();
        Disposed+=onBrowserDisposed;
        try {
            if(IsHandleCreated && !IsDisposed && !Disposing) {
                BeginInvoke((Action)DisposeOnNextTurn);
                return;
            }
        } catch(InvalidOperationException) { /* Owner is closing; use UI dispatcher if available. */ }
        if(SynchronizationContext.Current is WindowsFormsSynchronizationContext dispatcher)
            dispatcher.Post(_=>DisposeOnNextTurn(),null);
    }

    private void AssignAppContextMenus()
    {
        var home=NewBrowserMenu();
        home.AccessibleName="Start Page actions";
        home.Items.Add("New Tab",null,(_,_)=>AddUserTab());
        home.Items.Add("Customize Start Page...",null,(_,_)=>{if(!_home.Editing)_home.Edit.PerformClick();});

        _home.ContextMenuStrip=home;
        _home.Disposed+=(_,_)=>home.Dispose();
        AssignFavoriteContextMenus();
    }
    private void AssignFavoriteContextMenus()
    {
        for(int i=0;i<_home.ProfileFavoriteItems.Count;i++){
            var favorite=_home.ProfileFavoriteItems[i];
            var tile=_home.Favorite(i);
            if(tile.ContextMenuStrip is not null)continue;
            var menu=NewBrowserMenu();
            menu.AccessibleName=favorite.Label+" link actions";
            menu.Items.Add("Open Link",null,(_,_)=>{if(_active is { } current)NavigateTab(current,favorite.Url);});
            menu.Items.Add("Open Link in New Tab",null,(_,_)=>AddTab(true,favorite.Url,privateTab:HasPrivateTab(_active)));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Copy Link",null,(_,_)=>CopyContextLink(favorite.Url));
            var split=new ToolStripSeparator();
            menu.Items.Add(split);
            var rename=menu.Items.Add("Rename",null,(_,_)=>BeginInvoke((Action)(()=>{if(!HasPrivateTab(_active))_home.BeginFavoriteRename(tile,favorite.Url);})));
            var delete=menu.Items.Add("Delete",null,(_,_)=>BeginInvoke((Action)(()=>DeleteStartFavorite(favorite.Url))));
            menu.Opening+=(_,_)=>split.Available=rename.Available=delete.Available=!HasPrivateTab(_active);
            tile.ContextMenuStrip=menu;
            tile.Disposed+=(_,_)=>menu.Dispose();
        }
    }
    private static void CopyContextLink(string address)
    {
        try { Clipboard.SetText(address); } catch(System.Runtime.InteropServices.ExternalException) { }
    }
    private void AssignTabContextMenu(Tab tab)
    {
        var strip=tab.Strip;
        WireTabHoverPreview(tab);
        var menu=NewBrowserMenu();
        menu.AccessibleName="Tab actions";
        menu.Items.Add("New Tab",null,(_,_)=>AddUserTab());
        var duplicate=menu.Items.Add("Duplicate Tab",null,(_,_)=>{
            if(_items.Contains(tab) && SessionAddress(DisplayedAddress(tab)) is {} address)
                AddTab(false,address,privateTab:HasPrivateTab(tab));
        });
        var reading=menu.Items.Add("Add to Reading List",null,(_,_)=>SaveReadingTab(tab));
        menu.Items.Add(new ToolStripSeparator());
        var reload=menu.Items.Add("Reload Tab",null,(_,_)=>{
            if(!_items.Contains(tab))return;
            if(_videoViews.TryGetValue(tab,out var video)){video.Navigate(video.Address);return;}
            if(!tab.ShowsSharedStart && tab.Page!=IntPtr.Zero && !TryRecoverTabNavigation(tab))Kit.WKPageReload(tab.Page);
        });
        var copy=menu.Items.Add("Copy Link",null,(_,_)=>{
            if(_items.Contains(tab) && SessionAddress(DisplayedAddress(tab)) is { } address)CopyContextLink(address);
        });
        menu.Items.Add(new ToolStripSeparator());
        ToolStripItem? reclaim=PageMemory.Enabled ? menu.Items.Add("Reclaim Unused Page Memory",null,(_,_)=>ReclaimPageNow(tab)) : null;
        var sleep=menu.Items.Add("Sleep Background Tabs...",null,(_,_)=>RequestTabSleep(tab));
        menu.Items.Add("Close Tab",null,(_,_)=>CloseTab(tab));
        menu.Opening+=(_,e)=>{
            e.Cancel=!_items.Contains(tab);
            reload.Enabled=!e.Cancel && (_videoViews.ContainsKey(tab) || !tab.ShowsSharedStart && tab.Page!=IntPtr.Zero);
            duplicate.Enabled=copy.Enabled=!e.Cancel && SessionAddress(DisplayedAddress(tab)) is not null;
            if(reclaim is not null)reclaim.Enabled=!e.Cancel && CanReclaimPageNow(tab);
            sleep.Text=tab==_active ? "Sleep Background Tabs..." : "Sleep This Tab...";
            sleep.Enabled=!e.Cancel && (tab==_active ? _items.Any(t=>SleepAddress(t)!=null) : SleepAddress(tab)!=null);
            reading.Enabled=copy.Enabled && !HasPrivateTab(tab);
        };
        strip.ContextMenuStrip=menu;
        strip.Label.ContextMenuStrip=menu;
        strip.Disposed+=(_,_)=>menu.Dispose();
    }
}
