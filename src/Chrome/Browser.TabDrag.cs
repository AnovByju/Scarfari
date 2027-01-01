internal sealed partial class Browser
{
    [System.ComponentModel.DesignerSerializationVisibilityAttribute(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool OpenEmptyForTabTransfer {get;set;}

    private Tab? FindStripTab(SafariTabStrip.TabItem strip)=>_items.FirstOrDefault(t=>t.Strip==strip);

    private bool CanDetachTab(SafariTabStrip.TabItem strip)=>
        !_closing && !IsDisposed && _smoke is null && !_fullscreen && !_showOverview && !_overviewClosing &&
        !_inNativeSizeMove && !_sidebarMotion.Enabled && ScarfariWindows.Active is not null &&
        FindStripTab(strip) is {} tab && !HasPrivateTab(tab) && tab.LoginOpener is null &&
        !_items.Any(t=>t.LoginOpener==tab);

    private Bitmap? TabDragPreview(SafariTabStrip.TabItem strip)
    {
        if(FindStripTab(strip) is not {} tab || HasPrivateTab(tab))return null;
        if(tab.ShowsSharedStart){
            if(_overviewHomePreview is {} home)return SafariTabStrip.CreateTinyDragPreview(home);
            if(_home.Visible && _home.Width>30 && _home.Height>30 && (long)_home.Width*_home.Height<=4_500_000){
                using var image=new Bitmap(_home.Width,_home.Height);
                _home.DrawToBitmap(image,_home.ClientRectangle);
                return SafariTabStrip.CreateTinyDragPreview(image);
            }
        }else if(GetPreviewIdentity(tab) is {} identity){
            if(HasCurrentPreview(identity))return SafariTabStrip.CreateTinyDragPreview(_tabPreviews[tab].Image);
            // A just-visited visible page may not have completed its idle capture.
            // Capture its owned HWND only once; never wake a background renderer.
            if(CanCaptureTabPreview(identity) && (long)tab.Host.Width*tab.Host.Height<=4_500_000){
                using var frame=tab.CaptureResizeFrame();
                if(frame!=null && CanCaptureTabPreview(identity) && HasPaintedViewport(frame))
                    return SafariTabStrip.CreateTinyDragPreview(frame);
            }
        }
        return null;
    }

    private void DetachTabAt(SafariTabStrip.TabItem strip,Point cursor)
    {
        if(!CanDetachTab(strip) || FindStripTab(strip) is not {} tab || ScarfariWindows.Active is not {} windows)return;
        windows.NewTabTransferWindow(cursor,Size,destination=>{
            if(!CanDetachTab(strip) || !_items.Contains(tab) || destination._context==0 || destination._store==0){
                destination.Close();return;
            }
            MoveLiveTab(tab,destination);
        });
    }

    private void MoveLiveTab(Tab tab,Browser destination)
    {
        int original=_items.IndexOf(tab);
        bool wasActive=_active==tab;
        bool video=tab.Strip.Video, youtube=tab.Strip.ShowsYouTubeMark;
        var priorStrip=tab.Strip;
        var title=tab.Label.Text;
        var favicon=priorStrip.CopyFavicon();
        var replacement=destination._tabs.CreateTab(title,()=>destination.SelectTab(tab),()=>destination.CloseTab(tab));
        replacement.Video=video;replacement.SetYouTubeMark(youtube);replacement.SetFavicon(favicon);
        DismissTabHoverPreview(reset:true);
        if(wasActive){CloseReaderView();ClosePageFind();ClearResizeFrame();_suggestions.Dismiss();}
        ClearWebsiteChromeFrost();
        ForgetWebsitePopupScene(tab);
        bool committed=false;
        SuspendLayout();destination.SuspendLayout();
        try{
            tab.SetPresented(false);
            tab.PrepareLiveTransfer();
            destination._area.Controls.Add(tab.Host);
            tab.FinishLiveTransfer(destination._context,destination._store,
                ()=>destination._batchingViewport || destination.WindowState==FormWindowState.Minimized ||
                    (destination._sidebarMotion.Enabled && ReferenceEquals(tab,destination._sidebarViewportTab)));
            tab.RouteTransferredDownloads(destination._downloads);
            tab.SetSecuritySettings(destination._preferences.JavaScriptEnabled,
                (uri,afterRequest,finish)=>destination.QueueHttpWarning(tab,uri,afterRequest,finish));
            tab.SetWebsiteFullscreenReceiver(enabled=>destination.WebsiteFullscreenChanged(tab,enabled));

            tab.Strip=replacement;tab.Label=replacement.Label;
            destination.AssignTabContextMenu(tab);
            destination._items.Add(tab);
            destination._tabs.Controls.Add(replacement);
            _items.RemoveAt(original);
            if(_tabPreviews.Remove(tab,out var preview))destination._tabPreviews.Add(tab,preview);
            ForgetSharpOverview(tab);
            if(_previewCandidate?.Tab==tab)_previewCandidate=null;
            committed=true;
            priorStrip.ContextMenuStrip?.Dispose();
            priorStrip.Dispose();
        }finally{
            if(!committed){
                destination._items.Remove(tab);
                replacement.ContextMenuStrip?.Dispose();
                replacement.Dispose();
                tab.Strip=priorStrip;tab.Label=priorStrip.Label;
                tab.PrepareLiveTransfer();
                _area.Controls.Add(tab.Host);
                tab.FinishLiveTransfer(_context,_store,()=>_batchingViewport || WindowState==FormWindowState.Minimized ||
                    (_sidebarMotion.Enabled && ReferenceEquals(tab,_sidebarViewportTab)));
                tab.RouteTransferredDownloads(_downloads);
                tab.SetSecuritySettings(_preferences.JavaScriptEnabled,
                    (uri,afterRequest,finish)=>QueueHttpWarning(tab,uri,afterRequest,finish));
                tab.SetWebsiteFullscreenReceiver(enabled=>WebsiteFullscreenChanged(tab,enabled));
                if(wasActive)UpdatePagePresentation();
            }
            destination.ResumeLayout(true);ResumeLayout(true);
        }
        if(wasActive){
            _active=null;
            if(_items.Count==0)AddTab(false);
            else SelectTab(_items[Math.Min(original,_items.Count-1)]);
        }else{
            _tabs.Visible=ShowTabStrip;
            _tabs.EnsureSelectionVisible();
            if(_sidebar.Visible)RefreshSidebar();
        }
        destination.SelectTab(tab);
        destination.FocusPage();
    }
}

internal sealed partial class Tab
{
    internal void PrepareLiveTransfer()
    {
        DetachWebContextMenu();
        DetachLoginWindows();
        // WebKit's current page keeps its original process pool and data store.
        // Hold references until this view is released, even if its old window closes.
        if(View!=0 && _retainedTransferContext==0){
            _retainedTransferContext=LoginWindowClient.Retain(_context);
            _retainedTransferStore=LoginWindowClient.Retain(_store);
        }
    }
    internal void FinishLiveTransfer(nint context,nint store,Func<bool> deferResize)
    {
        _context=context;_store=store;_deferResize=deferResize;
        AttachWebContextMenu();
        AttachLoginWindows();
    }
    internal void RouteTransferredDownloads(SafariDownloads? owner)=>
        SafariDownloads.RouteDetachedPage(_retainedTransferContext,Page,owner);
    private void ReleaseTransferReferences(){
        Kit.Release(_retainedTransferStore);Kit.Release(_retainedTransferContext);
        _retainedTransferContext=_retainedTransferStore=0;
    }
}
