internal sealed partial class Browser
{
    // Website pixels only come from the owned WebKit client; no screen readback.
    // This short-lived scene is never populated for private tabs or used by other tabs.
    private sealed record WebsitePopupScene(PreviewIdentity Identity,Bitmap Source,Rectangle Frame,string Position,long At);
    private WebsitePopupScene? _websitePopupScene;
    private (PreviewIdentity Identity,string Position,long At)? _popupPosition;
    private bool _popupPositionPending;
    private const int PopupRasterAgeMs=4200;
    private (Tab Tab,long At,Action<GlassBackdrop> Accept,bool Downloads)? _popupDemand;
    private long _lastDemandCapture;
    private bool PopupDemandFor(Tab tab,long now)=>_popupDemand is {} demand && demand.Tab==tab &&
        now-demand.At<3700 && now-_lastDemandCapture>=2200;
    private static bool IsPopupSceneExpired(long at)=>Environment.TickCount64-at>PopupRasterAgeMs;
    internal bool WebsitePopupOverLivePage => !_home.Visible && DisplayedTab is { Host.Visible:true };
    private Rectangle PopupViewport(Tab tab)=>RectangleToClient(tab.Host.RectangleToScreen(tab.Host.ClientRectangle));

    private void ObservePopupViewport(PreviewIdentity identity)
    {
        if(_popupPositionPending)return;
        _popupPositionPending=true;
        PageChrome.ReadPopupViewport(identity.Page,value=>{
            _popupPositionPending=false;
            if(value.Length<=0||!CanUsePopupViewport(identity))return;
            _popupPosition=(identity,value,Environment.TickCount64);
        });
    }

    private void MarkPopupViewportCapture(PreviewIdentity identity,Bitmap source,Rectangle frame)
    {
        var before=_popupPosition;
        _popupPosition=null;
        if(before is not {} start || start.Identity!=identity || Environment.TickCount64-start.At>480 ||
            !CanUsePopupViewport(identity))return;
        long captured=Environment.TickCount64;
        PageChrome.ReadPopupViewport(identity.Page,after=>{
            if(after==start.Position && CanUsePopupViewport(identity) && !IsPopupSceneExpired(captured) &&
                PopupViewport(identity.Tab)==frame && _tabPreviews.TryGetValue(identity.Tab,out var saved) &&
                ReferenceEquals(saved.Image,source)) {
                var scene=_websitePopupScene=new(identity,source,frame,after,captured);
                if(_popupDemand is {} demand && demand.Tab==identity.Tab && Environment.TickCount64-demand.At<3700) {
                    _popupDemand=null;
                    DeliverPopupRaster(scene,demand.Accept,demand.Downloads);
                }
            }
        });
    }

    private bool CanUsePopupViewport(PreviewIdentity identity) =>
        !_closing && !Disposing && !IsDisposed && !HasPrivateTab(identity.Tab) &&
        !_home.Visible && !_showOverview && !_overviewClosing && !_inNativeSizeMove && !_sidebarMotion.Enabled &&
        WindowState!=FormWindowState.Minimized && !ReaderViewIsOpen && ActiveVideo is null &&
        ReferenceEquals(DisplayedTab,identity.Tab) && identity.Tab.Host.IsHandleCreated &&
        identity.Tab.Host.Visible && !identity.Tab.InitialLoadPending && !identity.Tab.RendererStopped &&
        identity.Tab.NavigationFailure is null && identity.Page==identity.Tab.Page &&
        identity.Window==identity.Tab.Window && identity.Generation==identity.Tab.ViewGeneration &&
        _chromePage==identity.Page && _chromeAddress==identity.Url;

    private void ExpireWebsitePopupScene()
    {
        if(_websitePopupScene is {} scene && (IsPopupSceneExpired(scene.At) || !CanUsePopupViewport(scene.Identity)))
            _websitePopupScene=null; // Reference only: overview retains ownership of its own bitmap.
    }

    internal void ForgetWebsitePopupScene(Tab tab)
    {
        if(_websitePopupScene?.Identity.Tab==tab)_websitePopupScene=null;
        if(_popupPosition?.Identity.Tab==tab)_popupPosition=null;
        if(_popupDemand?.Tab==tab)_popupDemand=null;
    }

    // This only paints underlying DOM background colors, not page text or a
    // picture of the desktop. It also works when pixel readback is unavailable.
    private void RequestPopupPageColors(Action<GlassBackdrop> accept)
    {
        if(DisplayedTab is not {} tab || HasPrivateTab(tab) || _chromeAddress.Length==0)return;
        var identity=new PreviewIdentity(tab,tab.Page,tab.Window,tab.ViewGeneration,_chromeAddress);
        if(identity.Page==0||identity.Window==0||!CanUsePopupViewport(identity))return;
        var frame=PopupViewport(tab);
        if(frame.Width<32||frame.Height<32)return;
        long request=Environment.TickCount64;
        PageChrome.Sample(identity.Page,raw=>{
            if(!PopupMaterial.AllowsTransparency || !CanUsePopupViewport(identity) ||
                Environment.TickCount64-request>850 || PopupViewport(tab)!=frame ||
                PageChrome.ParsePageSwatches(raw,identity.Url) is not { } swatches)return;
            var mesh=GlassBackdrop.FromPageSwatches(swatches,frame);
            if(mesh is null)return;
            mesh.SetPageColorValidity(()=>CanUsePopupViewport(identity)&&PopupViewport(tab)==frame&&
                Environment.TickCount64-request<=PopupRasterAgeMs);
            accept(mesh);
        });
    }

    private void QueuePopupRaster(Action<GlassBackdrop> accept,bool downloadsMotion)
    {
        // A single request qualifies the ordinary idle path; never capture
        // from the click handler, native popup callback, or a renderer callback.
        if(DisplayedTab is {} tab && !HasPrivateTab(tab) && !_toolbar.Palette.Light && ActiveVideo is null)
            _popupDemand=(tab,Environment.TickCount64,accept,downloadsMotion);
    }

    private void DeliverPopupRaster(WebsitePopupScene scene,Action<GlassBackdrop> accept,bool downloadsMotion)
    {
        if(!PopupMaterial.AllowsTransparency || !ReferenceEquals(_websitePopupScene,scene) ||
            !CanUsePopupViewport(scene.Identity)||IsPopupSceneExpired(scene.At)||PopupViewport(scene.Identity.Tab)!=scene.Frame)return;
        var backdrop=GlassBackdrop.FromOwnedWebsite(scene.Source,scene.Frame,
            ()=>ReferenceEquals(_websitePopupScene,scene)&&CanUsePopupViewport(scene.Identity)&&
                PopupViewport(scene.Identity.Tab)==scene.Frame&&!IsPopupSceneExpired(scene.At),downloadsMotion);
        accept(backdrop);
    }

    internal void RequestWebsitePopupScene(Action<GlassBackdrop> accept,Func<bool>? stillOpen=null,bool downloadsMotion=false)
    {
        if(!PopupMaterial.AllowsTransparency || DisplayedTab is not {} tab ||
            GetPreviewIdentity(tab) is not {} identity || !CanUsePopupViewport(identity)) {
            RequestCachedWebsitePopupScene(accept,downloadsMotion);
            return;
        }

        // Run outside the click/native context-menu callback. Read only the
        // current WebKit client, blur it in memory, and discard raw pixels.
        // The idle lane is still the fallback for unprintable content.
        BeginInvoke((Action)(() => {
            if(stillOpen?.Invoke()==false || !PopupMaterial.AllowsTransparency ||
                !CanUsePopupViewport(identity))return;
            var frame=PopupViewport(tab);
            if(frame.Width<32 || frame.Height<32 || (long)frame.Width*frame.Height>4_500_000) {
                RequestCachedWebsitePopupScene(accept,downloadsMotion);
                return;
            }
            using var raw=tab.CaptureResizeFrame();
            if(raw is null || !HasPaintedViewport(raw) || !CanUsePopupViewport(identity) ||
                PopupViewport(tab)!=frame) {
                RequestCachedWebsitePopupScene(accept,downloadsMotion);
                return;
            }
            long captured=Environment.TickCount64;
            accept(GlassBackdrop.FromOwnedWebsite(raw,frame,()=>CanUsePopupViewport(identity)&&
                PopupViewport(tab)==frame&&stillOpen?.Invoke()!=false&&!IsPopupSceneExpired(captured),downloadsMotion));
        }));
    }

    private void RequestCachedWebsitePopupScene(Action<GlassBackdrop> accept,bool downloadsMotion)
    {
        ExpireWebsitePopupScene();
        if(!PopupMaterial.AllowsTransparency)return;
        if(_websitePopupScene is not {} scene || PopupViewport(scene.Identity.Tab)!=scene.Frame) {
            QueuePopupRaster(accept,downloadsMotion);
            RequestPopupPageColors(accept);
            return;
        }
        PageChrome.ReadPopupViewport(scene.Identity.Page,position=>{
            if(position!=scene.Position || !ReferenceEquals(_websitePopupScene,scene) ||
                !CanUsePopupViewport(scene.Identity) || IsPopupSceneExpired(scene.At) ||
                PopupViewport(scene.Identity.Tab)!=scene.Frame ||
                !_tabPreviews.TryGetValue(scene.Identity.Tab,out var saved) || !ReferenceEquals(saved.Image,scene.Source))
            { QueuePopupRaster(accept,downloadsMotion); RequestPopupPageColors(accept); return; }
            DeliverPopupRaster(scene,accept,downloadsMotion);
        });
    }
}
