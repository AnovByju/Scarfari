internal sealed partial class Browser
{
    private bool _livePopupOpacityCheckStarted;
    private async void BeginLivePopupOpacityCheck()
    {
        _livePopupOpacityCheckStarted=true;
        try {
            if(!PopupMaterial.AllowsTransparency) {
                FinishSmoke("SKIP: Windows transparency is disabled.",0);
                return;
            }
            if(!WebsitePopupOverLivePage || DisplayedTab is not {} tab || _toolbar.Palette.Light)
                throw new InvalidOperationException("live dark website is not visible");
            _suggestions.ShowItems(SafariSearchPopup.QuickAccess([]),SearchAnchor,ClientRectangle,null,_toolbar.Palette,false);
            _suggestions.RequestWebsiteBackdrop(this);
            await Task.Delay(GlassMotion.HoverMs+180);
            bool search=_suggestions.HasWebsiteRasterForFixture &&_suggestions.Visible && PopupMaterial.HasNativeOpacity(_suggestions.Handle,PopupMaterial.WebsiteAlpha);
            _suggestions.Dismiss();
            using var menu=new ScarfariContextMenu(()=>_toolbar.Palette,websiteStyle:true);
            menu.Items.Add("Reload Page");
            menu.Show(tab.Host,new Point(75,75));
            await Task.Delay(GlassMotion.HoverMs+180);
            bool context=menu.HasWebsiteRasterForFixture && menu.Visible && PopupMaterial.HasNativeOpacity(menu.Handle,PopupMaterial.WebsiteAlpha);
            menu.Close();
            var anchor=RectangleToScreen(new Rectangle(ClientSize.Width-95,9,25,23));
            _downloads?.Toggle(anchor);
            await Task.Delay(GlassMotion.HoverMs+180);
            bool downloads=_downloads is { HasNativeWebsiteOpacityForFixture:true, HasWebsiteRasterForFixture:true };
            if(downloads)_downloads?.Toggle(anchor);
            if(!search || !context || !downloads)
                throw new InvalidOperationException($"search={search}, right-click={context}, downloads={downloads}");
            FinishSmoke("PASS: The address dropdown, right-click menu and Downloads all retain native Windows compositing alpha and an actual blurred WebKit backdrop after animation.",0);
        } catch(Exception ex) { FinishSmoke("FAIL: live popup opacity: "+ex.Message,1); }
    }
}