internal sealed partial class Browser
{
    private void CheckTahoeChrome()
    {
        static string[] Names(ContextMenuStrip? menu) => menu?.Items.OfType<ToolStripMenuItem>().Select(i=>i.Text ?? "").ToArray() ?? [];
        void Fail(string reason) => FinishSmoke("FAIL: "+reason,1);
        if (!AddressField.CheckCaretColorForFixture()) { Fail("native blue address insertion caret color"); return; }
        if (!Sidechick.CheckReducedBlueCastForFixture()) { Fail("sidebar material and hover blue reduction"); return; }
        if (!Program.IsAutomatedFixture || WebsiteFullscreenBridge.CursorHidingEnabled) { Fail("automated fixture must keep cursor visible"); return; }
        if (_active is not {} first || !_home.Visible) { Fail("native Start Page"); return; }
        var favorites=StartPage.Favorites.Select(f=>new StartFavorite(f.Label,f.Url)).ToList();
        var firstFavorite=favorites[0]; var lastFavorite=favorites[^1];
        if(!StartFavorite.Check() || !MoveStartFavorite(favorites,firstFavorite.Url,lastFavorite.Url) ||
            favorites[^1]!=firstFavorite || MoveStartFavorite(favorites,firstFavorite.Url,firstFavorite.Url)) {
            Fail("Safari-style Start Page Favorites actions"); return;
        }
        if(!SavedPages.Check(Path.ChangeExtension(_smoke!,".library.json"))) {Fail("saved pages round trip");return;}
        if(!CheckAddressCapsuleMaterial()) { Fail("continuous address field and end-button background"); return; }
        if(!_home.CheckSafariStartLayout(Path.ChangeExtension(_smoke!,".start.png"))) { Fail("reference Start Page geometry and materials"); return; }
        if(!CheckAuroraToolbarContinuity()) { Fail("gray overlay on the dark Start Page wallpaper"); return; }
        if(!CheckPinkReferenceGlass()) { Fail("pink reference palette and wallpaper continuity"); return; }
        if(!SafariTabStrip.CheckDividersForFixture()) { Fail("symmetric selected and hovered tab dividers"); return; }
        if(!CheckHoverPreviewFixture()) { Fail("tab hover card aspect, title or image"); return; }
        if (!_toolbar.LayoutPasses() || !_toolbar.CheckSidekickTooltip()) { Fail("toolbar geometry, traffic lights or Sidekick tooltip"); return; }
        string savedWindowControls=_preferences.WindowControls;
        bool savedSidebar=_sidebar.Visible,windowLayouts=true;
        try {
            foreach(int mode in Enumerable.Range(0,BrowserPreferences.WindowControlChoices.Length)){
                string choice=BrowserPreferences.WindowControlChoices[mode];
                _preferences.WindowControls=choice;
                var serialized=System.Text.Json.JsonSerializer.Serialize(_preferences);
                if(System.Text.Json.JsonSerializer.Deserialize<BrowserPreferences>(serialized)?.WindowControlIndex!=mode){windowLayouts=false;break;}
                ApplyWindowAppearance();
                SetSidebar(false,animate:false);
                windowLayouts &= _toolbar.CheckWindowControlLayoutForFixture(mode,null);
                SetSidebar(true,animate:false);
                windowLayouts &= _toolbar.CheckWindowControlLayoutForFixture(mode,_sidebar);
            }
        } finally {
            _preferences.WindowControls=savedWindowControls;
            ApplyWindowAppearance();SetSidebar(savedSidebar,animate:false);
        }
        if(!windowLayouts){Fail("three caption layouts, hit targets, sidebar parentage or preference persistence");return;}
        _toolbar.ClickSidebarMenuForFixture();
        if(!_sidebar.CheckToolbarMenuForFixture(close:false) || _sidebar.Visible){ Fail("independent Sidekick chevron opens actions without expanding sidebar"); return; }
        _toolbar.ClickSidebarMenuForFixture();
        if(AnchoredMenuToggle.IsOpen(_toolbar.SidebarMenuButton)){Fail("Sidekick chevron second click did not close");return;}
        _toolbar.ClickSidebarMenuForFixture();
        AnchoredMenuToggle.DismissOutsideForFixture(_toolbar.SidebarMenuButton);
        _toolbar.ClickSidebarMenuForFixture();
        if(!_sidebar.CheckToolbarMenuForFixture()){Fail("Sidekick chevron could not reopen after outside dismissal");return;}
        if(!_tabs.CheckDragThumbnailForFixture()){Fail("visible low-resolution drag thumbnail");return;}
        if(PopupMaterial.ContextMenuAlpha(207)!=221 || PopupMaterial.ContextMenuAlpha(255)!=255 ||
            PopupMaterial.ContextMenuAlpha(135)!=171 || PopupMaterial.ContextMenuAlpha(222)!=232){
            Fail("30 percent lower context-menu transparency");return;
        }
        if(ThemeCrossfade.TabToolbarMs!=180 || ThemeCrossfade.TabToolbarPhase(0)!=0 ||
            ThemeCrossfade.TabToolbarPhase(90)!=.5f || ThemeCrossfade.TabToolbarPhase(180)!=1)
            { Fail("All Tabs toolbar fade timing"); return; }
        if(!ThemeCrossfade.CheckFixture()) { Fail("recorded appearance fade curve and theme colors"); return; }
        using(var fixture=new Panel{Bounds=new Rectangle(0,0,90,50)}){
            Controls.Add(fixture);fixture.BringToFront();
            if(!ThemeCrossfade.CheckTabChromeBlendForFixture(fixture)){Fail("synchronized tab chrome fade and retarget");return;}
        }
        if(!WebsiteTopEdge.CheckFixture() || !WebsiteChromeFrost.CheckHeaderOnly()) { Fail("rendered white, gray or black top-edge sampling"); return; }
        if(!WebsiteChromeFrost.CheckCapsuleForFixture()) { Fail("website glass capsules and exact page edge"); return; }
        if(!GlassBackdrop.CheckPopupBlurScaleForFixture()) { Fail("popup blur coefficient"); return; }
        if(!CheckActualStartFrost()) { Fail("popup did not pick up Favorites pixels"); return; }
        if(CheckCompactWebsiteMenu() is {} menuFailure) { Fail(menuFailure); return; }
        if(!_toolbar.CheckCustomizationForFixture()) { Fail("optional Share visibility and toolbar slots"); return; }


        if(PopupMaterial.SeamlessFrostFailureForFixture() is {} frostFailure) { Fail(frostFailure); return; }
        if (!CheckCaptionSnap()) { Fail("caption snap, corner mask or drag restore"); return; }
        var tab=first.Strip.ContextMenuStrip;
        if (!Names(tab).SequenceEqual(PageMemory.Enabled ? ["New Tab","Duplicate Tab","Add to Reading List","Reload Tab","Copy Link","Reclaim Unused Page Memory","Sleep Background Tabs...","Close Tab"] : ["New Tab","Duplicate Tab","Add to Reading List","Reload Tab","Copy Link","Sleep Background Tabs...","Close Tab"])) { Fail("tab menu actions"); return; }
        var favorite=_home.Favorite(0).ContextMenuStrip;
        if (!Names(favorite).SequenceEqual(["Open Link","Open Link in New Tab","Copy Link","Rename","Delete"])) { Fail("favorite menu actions"); return; }
        if (!PopupShadow.CheckRoundedFalloffForFixture() || tab is not ScarfariContextMenu tabMenu) { Fail("popup shadow strength"); return; }
        tabMenu.Show(first.Strip,new Point(8,8));
        bool menuShadow=tabMenu.Visible && tabMenu.HasShadowForCheck!=SystemInformation.HighContrast;
        tabMenu.Close();
        if(!menuShadow || tabMenu.HasShadowForCheck) { Fail("context menu shadow lifecycle"); return; }
        var newTab=tab!.Items.OfType<ToolStripMenuItem>().First();
        newTab.PerformClick();
        if (_items.Count!=2 || _active==first) { Fail("New Tab did not open a fresh tab"); return; }
        var second=_active!; if(!_tabs.CheckShadowForFixture()){Fail("live tab shadow rendering");return;}
        if (_tabs.Visible && (_tabs.Height != _tabs.LogicalToDeviceUnits(32) || !_tabs.LayoutFits() || _tabs.Top != _toolbar.Bottom || _area.Top != _tabs.Bottom)) { Fail("32 px tab strip and viewport geometry"); return; }
        SetSidebar(true,animate:false);
        if(!_sidebar.CheckSiteIconsForFixture(second)){Fail("shared Sidebar tab favicon");return;}
        nint firstRow=_sidebar.RowHandleForFixture(first), secondRow=_sidebar.RowHandleForFixture(second);
        first.Label.AccessibilityObject.DoDefaultAction();
        if (_active!=first || firstRow==0 || secondRow==0 || _sidebar.RowHandleForFixture(first)!=firstRow ||
            _sidebar.RowHandleForFixture(second)!=secondRow) { Fail("Sidekick rebuilt rows on tab selection"); return; }
        second.Label.AccessibilityObject.DoDefaultAction();
        SetSidebar(false,animate:false);
        var close=_active!.Strip.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Last();
        close.PerformClick();
        if (_items.Count!=1 || _active!=first) { Fail("Close Tab did not restore the first tab"); return; }
        var anchor=RectangleToScreen(new Rectangle(ClientSize.Width-100,8,32,30));
        if (_downloads?.CheckEmptyForFixture(anchor)!=true) { Fail("Downloads empty state or Clear availability"); return; }
        if (_downloads?.CheckShadowForFixture(anchor) is {} shadowFailure) { Fail("Downloads shadow lifecycle: "+shadowFailure); return; }
        if (_downloads?.CheckSpringForFixture(anchor,Path.ChangeExtension(_smoke!,".downloads-motion.png")) is {} motionFailure) { Fail("Downloads spring: "+motionFailure); return; }
        if (!CheckAddressMenu()) { Fail("shared address bar menu, input actions, site context or motion"); return; }
        if (!_home.CheckEditor()) { Fail("Start Page controls or wallpaper actions"); return; }
        if(!WebsiteFullscreenChanged(first,true)) { Fail("website fullscreen did not enter"); return; }
        var monitor=Screen.FromHandle(Handle).Bounds;
        UpdateFullscreenPointer(new Point(monitor.Left+monitor.Width/2,monitor.Top+2));
        bool edgeGone=!_fullscreenEdge.Visible && !_toolbar.Visible && !_tabs.Visible &&
            _area.Top==0 && _area.Width==ClientSize.Width;
        bool restored=WebsiteFullscreenChanged(first,false) && !_fullscreen && _toolbar.Visible;
        if(!edgeGone || !restored){Fail("website fullscreen exposed a gray edge or failed to restore chrome");return;}
        FinishSmoke("PASS: Safari Start Page geometry and materials, compact website menu geometry, hover, actions and Tahoe-style menus, tab actions, empty Downloads, Start Page editor controls, traffic-light geometry, measured appearance fade, rendered top-edge matching, opt-in Share, caption snap, drag restore, stable Sidekick row handles on tab switching, shared address menu, tab-hover card layout, borderless website fullscreen and chrome restore, real Start Page scene and 23 percent lower blur behind pop-ups, and no decorative top line, stronger frost, toolbar-matched shadow opacity and lifecycle for menus and Downloads.",0);
    }
    private bool CheckAddressCapsuleMaterial()
    {
        try { return _toolbar.CheckAddressCapsuleForFixture(); }
        finally { UpdateActiveChrome(); }
    }

    private bool CheckAuroraToolbarContinuity()
    {
        if(SystemInformation.HighContrast)return true;
        var art=_home.Appearance;
        var look=_previewLook;
        try {
            _previewLook=CurrentLook with {Theme="Dark",StartChrome="Safari"};
            _home.SetAppearance(HomeAppearance.MidnightAurora);
            UpdateActiveChrome();
            using var raw=new Bitmap(ClientSize.Width,ClientSize.Height);
            using (var g=Graphics.FromImage(raw))
                StartWallpaper.PaintWindow(g,ClientRectangle,ClientRectangle,HomeAppearance.MidnightAurora);
            using var bar=new Bitmap(_toolbar.Width,_toolbar.Height);
            _toolbar.DrawToBitmap(bar,_toolbar.ClientRectangle);
            for(int x=2;x<bar.Width-2;x+=37){
                int y=bar.Height-2;
                if(bar.GetPixel(x,y).ToArgb()!=raw.GetPixel(x+_toolbar.Left,y+_toolbar.Top).ToArgb())return false;
            }
            bar.Save(Path.ChangeExtension(_smoke!,".aurora-toolbar.png"));
            return _toolbar.SafariStartGlass && !_toolbar.Palette.Light;
        } finally {
            _previewLook=look;
            _home.SetAppearance(art);
            UpdateActiveChrome();
        }
    }

    private bool CheckPinkReferenceGlass()
    {
        if(SystemInformation.HighContrast || CurrentLook.StartChrome=="Tinted")return true;
        var previous=_home.Appearance;
        var look=_previewLook;
        try {
            _previewLook=CurrentLook with {Theme="Dark"};
            _home.SetAppearance(HomeAppearance.Pink);
            UpdateActiveChrome();
            if(!_toolbar.Palette.Light || !_toolbar.SafariStartGlass)return false;
            using var rendered=new Bitmap(_toolbar.Width,_toolbar.Height);
            _toolbar.DrawToBitmap(rendered,_toolbar.ClientRectangle);
            var sample=rendered.GetPixel(Math.Min(_toolbar.Width-1,_toolbar.Width/3),_toolbar.Height-3);
            if(sample.R<226||sample.G<202||sample.B<202||sample.R-sample.G>34)return false;
            using var expected=new Bitmap(_toolbar.Width,_toolbar.Height);
            using(var g=Graphics.FromImage(expected))
                StartWallpaper.PaintToolbar(g,new Rectangle(Point.Empty,ClientSize),_toolbar.ClientRectangle,
                    HomeAppearance.Pink,_toolbar.Palette,safariGlass:true);
            // V4 adds the approved 3% black penumbra at this address-field sample.
            // Retain exact wallpaper outside any shadow and bound the sample to
            // the maximum per-channel loss caused by that one shadow.
            var background=expected.GetPixel(_toolbar.Width/3,_toolbar.Height-3);
            static bool WithinShadow(byte actual,byte source)=>actual<=source+1 && source-actual<=8;
            return rendered.GetPixel(1,_toolbar.Height-1).ToArgb()==expected.GetPixel(1,_toolbar.Height-1).ToArgb() &&
                WithinShadow(sample.R,background.R) && WithinShadow(sample.G,background.G) && WithinShadow(sample.B,background.B);
        } finally {
            _previewLook=look;
            _home.SetAppearance(previous);
            UpdateActiveChrome();
        }
    }
    private string? CheckCompactWebsiteMenu()
    {
        if(SystemInformation.HighContrast)return null;
        using var menu=new ScarfariContextMenu(()=>ChromePalette.Default,popupScene:()=>null,websiteStyle:true);
        int selected=0;
        var back=new ToolStripMenuItem("Back");
        var reload=new ToolStripMenuItem("Reload Page",null,(_,_)=>selected++);
        menu.Items.AddRange([back,reload,new ToolStripSeparator(),new ToolStripMenuItem("Save Page As..."),new ToolStripMenuItem("Print Page...")]);
        menu.Show(_home,new Point(160,160));
        float dpi=menu.DeviceDpi/96f;
        if(!menu.Visible || !menu.WebsiteStyleForCheck || menu.ShowItemToolTips || !menu.HasGlassShapeForCheck())
            return "compact website menu shape or tooltips";
        if(menu.Width/dpi is <140 or >195 || menu.Height/dpi is <110 or >145)
            return $"compact website menu size, menu={menu.Size}, rows={string.Join(",",menu.Items.Cast<ToolStripItem>().Select(i=>i.Height))}, dpi={menu.DeviceDpi}";
        back.Select();
        using var bitmap=new Bitmap(menu.Width,menu.Height);
        menu.DrawToBitmap(bitmap,menu.ClientRectangle);
        var hit=bitmap.GetPixel(back.Bounds.Right-12,back.Bounds.Top+back.Height/2);
        var face=bitmap.GetPixel(reload.Bounds.Right-12,reload.Bounds.Top+reload.Height/2);
        if(hit.B-hit.R<110 || face.R is <16 or >35 || face.B!=face.R)
            return $"compact website menu palette, highlighted={hit}, body={face}";
        reload.PerformClick();
        menu.Close();
        return selected==1 && !menu.HasShadowForCheck ? null : "compact website menu dispatch or dismissal";
    }
}
