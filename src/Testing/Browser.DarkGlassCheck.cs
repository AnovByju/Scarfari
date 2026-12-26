internal sealed partial class Browser
{
    private void CheckDarkGlass()
    {
        if (!_home.Visible) { FinishSmoke("FAIL: Start Page missing.",1); return; }
        if (SystemInformation.HighContrast) { FinishSmoke("SKIP: high contrast overrides glass.",2); return; }
        var sample=Path.GetFullPath(_smoke!)+".source.png";
        var copy=Path.GetFullPath(_smoke!)+".copy.png";
        try {
            using(var bitmap=new Bitmap(700,460)){
                using(var g=Graphics.FromImage(bitmap)){
                    using var shade=new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0,0,700,460),
                        Color.FromArgb(16,24,42),Color.FromArgb(57,73,108),85);
                    g.FillRectangle(shade,0,0,700,460);
                }
                bitmap.Save(sample,System.Drawing.Imaging.ImageFormat.Png);
            }
            if(!StartWallpaper.ImportCustom(sample,copy))throw new InvalidOperationException("Custom wallpaper import.");
            var explicitDark=CurrentLook with { Theme="Dark",StartChrome="Safari" };
            _previewLook=explicitDark;
            _home.SetAppearance(HomeAppearance.Custom);
            AddUserTab();
            UpdateActiveChrome();
            if (_toolbar.Palette.Light || !_toolbar.SafariStartGlass || !_tabs.Visible)
                throw new InvalidOperationException("Dark wallpaper palette was not selected with Dark application theme.");
            _toolbar.RefreshRefraction(0,_home,false,true);
            using var toolbar=new Bitmap(_toolbar.Width,_toolbar.Height);
            using var tabs=new Bitmap(_tabs.Width,_tabs.Height);
            using var edit=new Bitmap(_home.Edit.Width,_home.Edit.Height);
            _toolbar.DrawToBitmap(toolbar,_toolbar.ClientRectangle);
            _tabs.DrawToBitmap(tabs,_tabs.ClientRectangle);
            _home.Edit.DrawToBitmap(edit,_home.Edit.ClientRectangle);
            using var art=new Bitmap(Width,Height);
            var area=ClientRectangle;
            using(var g=Graphics.FromImage(art)) StartWallpaper.PaintWindow(g,area,area,HomeAppearance.Custom);
            var caps=_toolbar.DarkGlassSamplePoints();
            static int Chroma(Color c)=>Math.Max(c.R,Math.Max(c.G,c.B))-Math.Min(c.R,Math.Min(c.G,c.B));
            int y=toolbar.Height-1;
            var header=toolbar.GetPixel(1,y);
            var source=art.GetPixel(_toolbar.Left+1,_toolbar.Top+y);
            if(header.ToArgb()!=source.ToArgb())
                throw new InvalidOperationException($"Wallpaper did not continue behind the dark toolbar: {header}, source={source}.");
            var tabHeader=tabs.GetPixel(tabs.Width-3,tabs.Height-2);
            if(tabHeader.ToArgb()!=art.GetPixel(_tabs.Right-3,_tabs.Bottom-2).ToArgb())
                throw new InvalidOperationException("Wallpaper did not continue behind the dark tab strip.");
            foreach(var point in caps) {
                var basePixel=art.GetPixel(_toolbar.Left+point.X,_toolbar.Top+point.Y);
                var fill=toolbar.GetPixel(point.X,point.Y);
                if(Chroma(fill)>Math.Max(2,Chroma(basePixel)/2) || fill.B==fill.R ||
                    !LiquidMaterial.CheckDarkGlassPixel(fill,basePixel,_toolbar.Palette.Ink))
                    throw new InvalidOperationException($"Toolbar glass contrast at {point}: {fill} vs {basePixel}.");
            }
            var selected=_tabs.DarkGlassSamplePoint();
            var tabBase=art.GetPixel(_tabs.Left+selected.X,_tabs.Top+selected.Y);
            var tabFill=tabs.GetPixel(selected.X,selected.Y);
            if(Chroma(tabFill)>Math.Max(2,Chroma(tabBase)/2))
                throw new InvalidOperationException("Selected tab amplified the wallpaper tint.");
            if(!LiquidMaterial.CheckDarkGlassPixel(tabFill,tabBase,_toolbar.Palette.Ink))
                throw new InvalidOperationException($"Selected tab glass contrast: {tabFill} vs {tabBase}.");
            var ep=new Point(edit.Width-LogicalToDeviceUnits(23),edit.Height/2-LogicalToDeviceUnits(6));
            var editBase=art.GetPixel(_area.Left+_home.Edit.Left+ep.X,_area.Top+_home.Edit.Top+ep.Y);
            var editFill=edit.GetPixel(ep.X,ep.Y);
            if(!LiquidMaterial.CheckDarkGlassPixel(editFill,editBase,Color.FromArgb(18,18,19)))
                throw new InvalidOperationException($"Edit glass contrast: {editFill} vs {editBase}.");
            _home.SetAppearance(HomeAppearance.Pastel);
            UpdateActiveChrome();
            if(!_toolbar.Palette.Light || !_toolbar.SafariStartGlass)
                throw new InvalidOperationException("Pastel did not return to the light glass palette.");
            if(CurrentLook.Theme!="Dark" || _tabs.WebsitePalette?.Light!=true)
                throw new InvalidOperationException("The application Dark setting changed or the tab row stayed dark.");
            using var light=new Bitmap(_toolbar.Width,_toolbar.Height);
            _toolbar.DrawToBitmap(light,_toolbar.ClientRectangle);
            if(light.GetPixel(caps[0].X,caps[0].Y).GetBrightness()<.70f)
                throw new InvalidOperationException("The existing light glass fill was lost.");
            using var lightTabs=new Bitmap(_tabs.Width,_tabs.Height);
            _tabs.DrawToBitmap(lightTabs,_tabs.ClientRectangle);
            using var pastel=new Bitmap(Width,Height);
            using(var g=Graphics.FromImage(pastel)) StartWallpaper.PaintWindow(g,ClientRectangle,ClientRectangle,HomeAppearance.Pastel);
            var toolbarPoint=new Point(2,_toolbar.Height-2);
            var tabPoint=new Point(2,_tabs.Height-2);
            if(light.GetPixel(toolbarPoint.X,toolbarPoint.Y).ToArgb()!=pastel.GetPixel(_toolbar.Left+toolbarPoint.X,_toolbar.Top+toolbarPoint.Y).ToArgb() ||
               lightTabs.GetPixel(tabPoint.X,tabPoint.Y).ToArgb()!=pastel.GetPixel(_tabs.Left+tabPoint.X,_tabs.Top+tabPoint.Y).ToArgb())
                throw new InvalidOperationException("Pastel wallpaper did not continue under both rows at native size.");
            _previewLook=explicitDark with { StartChrome="Tinted" };
            UpdateActiveChrome();
            if(_toolbar.Palette.Light || _toolbar.SafariStartGlass || _tabs.WebsitePalette?.Light!=false)
                throw new InvalidOperationException("Explicit Tinted chrome should continue to honor Dark.");
            FinishSmoke("PASS: Under explicit Dark app theme, Pastel remains pale Safari glass across both rows with pixel-exact wallpaper continuity; dark custom art continues pixel-exactly across both rows with readable neutral glass capsules, and Previous look (Tinted) still honors Dark.",0);
        } catch(Exception ex) { FinishSmoke("FAIL: "+ex.Message,1); }
        finally { File.Delete(sample);File.Delete(copy); }
    }
}
