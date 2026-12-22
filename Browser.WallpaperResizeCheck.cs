internal sealed partial class Browser
{
    private void CheckStartWallpaperResize()
    {
        if (!_home.Visible) { FinishSmoke("FAIL: Windows Start Page never became visible.",1); return; }
        if (SystemInformation.HighContrast) { FinishSmoke("SKIP: wallpaper disabled under system high contrast.",2); return; }
        var original = ClientSize;
        try {
            AddUserTab();
            foreach (bool sidebar in new[] { false, true }) {
                SetSidebar(sidebar,animate:false);
                foreach (var art in new[] { HomeAppearance.Pastel,HomeAppearance.Pink,HomeAppearance.FoldedLight,HomeAppearance.FoldedDark,HomeAppearance.TidalCoast,HomeAppearance.BotanicalSketch,HomeAppearance.MidnightAurora,HomeAppearance.TerrazzoStudio,HomeAppearance.NightGrid,HomeAppearance.Dark }) {
                    _home.SetAppearance(art);
                    WindowChrome.SendTestMessage(Handle,WindowChrome.EnterSizeMoveMessage);
                    try {
                        foreach (var delta in new Size[] { new(-90,-70),new(38,24),new(-27,51),new(84,-31),new(0,0) }) {
                            var next=original + delta;
                            _startResizeFrames=0;
                            ClientSize=next;
                            if (ClientSize!=next || _startResizeFrames!=1 || _resizeFrame.Visible || !StartResizePixels())
                                throw new InvalidOperationException($"Mixed or incomplete wallpaper frame: {art}, sidebar={sidebar}, size={ClientSize}, commits={_startResizeFrames}.");
                        }
                    } finally { WindowChrome.SendTestMessage(Handle,WindowChrome.ExitSizeMoveMessage); }
                    if(!StartResizePixels()) throw new InvalidOperationException("Wallpaper changed at resize release.");
                }
            }
            FinishSmoke("PASS: 100 alternating Windows resize steps including the coastal, botanical, aurora, terrazzo and architectural wallpapers, Sidekick open and closed; one Start Page paint commit per size; sampled toolbar/tab/page/Sidekick borders match through resize and release.",0);
        } catch (Exception ex) { FinishSmoke("FAIL: "+ex.Message,1); }
    }

    private bool StartResizePixels()
    {
        var bounds=ClientRectangle;
        using var expected=new Bitmap(bounds.Width,bounds.Height);
        using (var g=Graphics.FromImage(expected))
            StartWallpaper.PaintStart(g,bounds,bounds,_homeAppearance,_home.PlainLight);
        using var page=new Bitmap(_home.Width,_home.Height);
        using var toolbar=new Bitmap(_toolbar.Width,_toolbar.Height);
        using var tabs=new Bitmap(_tabs.Width,_tabs.Height);
        _home.DrawToBitmap(page,_home.ClientRectangle);
        _toolbar.DrawToBitmap(toolbar,_toolbar.ClientRectangle);
        _tabs.DrawToBitmap(tabs,_tabs.ClientRectangle);
        int x=page.Width-2,y=page.Height-2;
        if (page.GetPixel(x,2)!=expected.GetPixel(_area.Left+x,_area.Top+2) ||
            page.GetPixel(x,y)!=expected.GetPixel(_area.Left+x,_area.Top+y) ||
            page.GetPixel(2,y)!=expected.GetPixel(_area.Left+2,_area.Top+y)) return false;
        x=toolbar.Width-4;
        bool solidChrome=_homeAppearance==HomeAppearance.Dark;
        using var expectedChrome=new Bitmap(bounds.Width,Math.Max(1,_tabs.Bottom));
        using (var g=Graphics.FromImage(expectedChrome))
            if(!solidChrome) StartWallpaper.PaintToolbar(g,bounds,new Rectangle(Point.Empty,expectedChrome.Size),
                _homeAppearance,_toolbar.Palette,safariGlass:_toolbar.SafariStartGlass);
        var plainChrome=_home.PlainLight?StartWallpaper.PlainLight:StartWallpaper.SolidStartChrome;
        var toolbarExpected=solidChrome?plainChrome:expectedChrome.GetPixel(x,_toolbar.Bottom-1);
        var tabExpected=solidChrome?plainChrome:expectedChrome.GetPixel(_tabs.Right-3,_tabs.Bottom-2);
        if (toolbar.GetPixel(x,toolbar.Height-1).ToArgb()!=toolbarExpected.ToArgb() ||
            tabs.GetPixel(tabs.Width-3,tabs.Height-2).ToArgb()!=tabExpected.ToArgb()) return false;
        if (_sidebar.Visible && _homeAppearance!=HomeAppearance.Dark) {
            using var layer=new Bitmap(_sidebar.Width,_sidebar.Height);
            using (var g=Graphics.FromImage(layer)) _sidebar.PaintLayerForCheck(g);
            x=layer.Width-1;
            for (y=_area.Top+8;y<layer.Height-10;y+=53)
                if (layer.GetPixel(x,y)!=expected.GetPixel(_sidebar.Left+x,y)) return false;
        }
        return true;
    }
}
