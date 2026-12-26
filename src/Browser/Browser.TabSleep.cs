internal sealed partial class Browser
{
    private string? SleepAddress(Tab tab)
    {
        if(_closing || _showOverview || _overviewClosing || tab==_active || !_items.Contains(tab) ||
           MediaOpen(tab) || tab.Page==0 || tab.RendererStopped || tab.ShowsSharedStart || tab.Host.Visible ||
           HasPrivateTab(tab) || _videoViews.ContainsKey(tab) || tab==_websiteFullscreen ||
           tab.LoginOpener!=null || _items.Any(other=>other.LoginOpener==tab) ||
           _downloads?.BusyForTabSleep==true || tab.InitialLoadPending ||
           Kit.WKPageGetEstimatedProgress(tab.Page)<.999) return null;
        var url=Kit.ReadUrl(tab.Page);
        return SessionAddress(url) is not null && url==DisplayedAddress(tab) ? url : null;
    }

    private void RequestTabSleep(Tab clicked)
    {
        if(!_items.Contains(clicked))return;
        var targets=_items.Where(t=>clicked==_active || clicked==t)
            .Select(t=>(Tab:t,Url:SleepAddress(t),Generation:t.ViewGeneration))
            .Where(item=>item.Url!=null).ToArray();
        if(targets.Length==0)return;
        string subject=targets.Length==1 ? "this background tab" : $"these {targets.Length} background tabs";
        if(MessageBox.Show(this,$"Put {subject} to sleep?\n\nPages reload when selected. Unsaved input, page history and scroll position will be lost. Audio and video will stop.",
            "Free tab memory",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        // A modal dialog pumps messages. Never unload a replacement page.
        foreach(var item in targets)
            if(item.Tab.ViewGeneration==item.Generation)SleepBackgroundTab(item.Tab,item.Url!);
    }

    private bool SleepBackgroundTab(Tab tab,string url)
    {
        if(SleepAddress(tab)!=url)return false;
        if(_tabPreviews.Remove(tab,out var preview))preview.Image.Dispose();
        ForgetSharpOverview(tab);
        tab.SleepAt(url);
        tab.Label.Text="Sleeping · "+AddressDisplay(url,false);
        if(_sidebar.Visible)RefreshSidebar();
        return true;
    }
}

internal sealed partial class Tab
{
    internal void SleepAt(string url)
    {
        // Reuse the deferred session restore path. Keep the strip, host and URL.
        ReleaseView();
        _startPageHtml=null;
        _hasStartHistory=_showStartHistory=false;
        _presented=false;
        IsFreshStart=true;
        RestoreAddress=url;
    }
}

internal sealed partial class SafariDownloads
{
    internal bool BusyForTabSleep=>_promptOpen || _active.Count!=0;
}
