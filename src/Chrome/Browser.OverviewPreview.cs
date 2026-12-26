using System.Runtime.InteropServices;
using System.Diagnostics;

internal sealed partial class Browser
{
    private readonly record struct PreviewIdentity(Tab Tab,nint Page,nint Window,int Generation,string Url);
    private PreviewIdentity? _previewCandidate;
    private long _previewCandidateSince,_nextOverviewPreviewPoll,_lastPreviewAttempt;
    private int _previewAttempts;
    private double _lastPreviewReadbackMs;
    // Only the visible, regular active tab may retain a full-size image.
    // Background tabs and other preview consumers always keep 540px thumbnails.
    private (PreviewIdentity Identity,Bitmap Image)? _sharpOverviewPreview;
    private long _sharpOverviewCapturedAt;

    private void ForgetSharpOverview(Tab? tab=null)
    {
        if(_sharpOverviewPreview is not {} cached || (tab!=null && cached.Identity.Tab!=tab))return;
        cached.Image.Dispose();
        _sharpOverviewPreview=null;
    }

    private bool HasSharpOverview(PreviewIdentity source) =>
        _sharpOverviewPreview is {} cached && cached.Identity==source &&
        (_showOverview || _overviewClosing || cached.Image.Size==source.Tab.Host.ClientSize);

    private Bitmap? CopySharpOverviewWebsite(Tab tab) =>
        tab==_active && GetPreviewIdentity(tab) is {} identity && HasSharpOverview(identity) &&
        _sharpOverviewPreview is {} cached ? (Bitmap)cached.Image.Clone() : null;

    private void SaveSharpOverview(PreviewIdentity source,Bitmap frame)
    {
        if(source.Tab!=_active || frame.Size!=source.Tab.Host.ClientSize ||
            (long)frame.Width*frame.Height>4_500_000)return;
        var sharp=new Bitmap(frame.Width,frame.Height,System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        try{
            using var g=Graphics.FromImage(sharp);
            g.DrawImageUnscaled(frame,0,0);
        }catch{sharp.Dispose();throw;}
        ForgetSharpOverview();
        _sharpOverviewPreview=(source,sharp);
        _sharpOverviewCapturedAt=Environment.TickCount64;
        RememberHistoryImage(source,frame);
    }

    private PreviewIdentity? GetPreviewIdentity(Tab tab)
    {
        if (tab.ShowsSharedStart || tab.InitialLoadPending || tab.RendererStopped || tab.NavigationFailure is not null ||
            tab.Page==0 || tab.Window==0 || HasPrivateTab(tab) || _videoViews.ContainsKey(tab)) return null;
        string url=DisplayedAddress(tab);
        return Uri.TryCreate(url,UriKind.Absolute,out var final) && final.Scheme is "http" or "https"
            ? new PreviewIdentity(tab,tab.Page,tab.Window,tab.ViewGeneration,url) : null;
    }

    // Preview eligibility must not depend on website tint or the transient
    // popup scene identity. Never read hidden, private or unrelated HWNDs.
    private bool CanCaptureTabPreview(PreviewIdentity identity)=>
        !_closing && !Disposing && !IsDisposed && !_fullscreen &&
        !_home.Visible && !_showOverview && !_overviewClosing &&
        !_inNativeSizeMove && !_sidebarMotion.Enabled &&
        WindowState!=FormWindowState.Minimized && !ReaderViewIsOpen && ActiveVideo is null &&
        ReferenceEquals(DisplayedTab,identity.Tab) && identity.Tab.Host.IsHandleCreated &&
        identity.Tab.Host.Visible && GetPreviewIdentity(identity.Tab)==identity &&
        IsWindowVisible(identity.Window) && IsChild(identity.Tab.Host.Handle,identity.Window) &&
        Kit.ReadUrl(identity.Page)==identity.Url;

    private bool HasCurrentPreview(PreviewIdentity source) =>
        _tabPreviews.TryGetValue(source.Tab,out var saved) &&
        saved.Url==source.Url && saved.Generation==source.Generation && saved.Window==source.Window;

    private Bitmap? CopyCachedOverviewWebsite(Tab tab)
    {
        if (GetPreviewIdentity(tab) is not { } identity || !HasCurrentPreview(identity)) return null;
        return (Bitmap)_tabPreviews[tab].Image.Clone();
    }

    private void SaveWebsitePreview(PreviewIdentity source,Bitmap frame,bool keepSharp=true)
    {
        var image=Thumbnail(frame);
        if(keepSharp)SaveSharpOverview(source,frame);
        if (_tabPreviews.Remove(source.Tab,out var stale)) stale.Image.Dispose();
        _tabPreviews[source.Tab]=(source.Url,source.Generation,source.Window,image,WebsiteTopEdge.Sample(frame));
        if(_hoverPreviewTab==source.Tab && _tabHoverCard is { } card)
            card.SetImage((Bitmap)image.Clone());
    }

    private void KeepOutgoingHoverPreview(Tab next)
    {
        // Same-URL content can change after the idle capture. Do one
        // readback of the visible owned client, never the incoming/hidden tab.
        if ((_smoke is not null && !OverviewPreviewFixtureEnabled) || _fullscreen ||
            DisplayedTab is not { } tab || tab==next ||
            GetPreviewIdentity(tab) is not { } identity ||
            !CanCaptureTabPreview(identity))
            return;
        var size=tab.Host.ClientSize;
        if(size.Width<32 || size.Height<32 || (long)size.Width*size.Height>4_500_000)return;
        long began=Stopwatch.GetTimestamp();
        using var frame=tab.CaptureResizeFrame();
        _lastPreviewReadbackMs=Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        if(frame is null || !CanCaptureTabPreview(identity) || !HasPaintedViewport(frame))return;
        SaveWebsitePreview(identity,frame,keepSharp:false);
    }

    private void PollWebsitePreviewAfterIdle(bool fixture=false)
    {
        // Never capture a hidden, moving, private, or alternate rendering
        // surface. This path is entered only by the regular idle poll.
        long now=Environment.TickCount64;
        if(now<_nextOverviewPreviewPoll)return;
        if(!fixture)ExpireWebsitePopupScene();
        _nextOverviewPreviewPoll=now+330;
        bool popupIdle=!fixture && DisplayedTab is {} target && PopupDemandFor(target,now);
        if ((!fixture && Form.ActiveForm!=this && !(popupIdle && Form.ActiveForm?.Owner==this)) || _fullscreen || _showOverview || _overviewClosing ||
            _inNativeSizeMove || _sidebarMotion.Enabled || (_suggestions.Visible && !popupIdle) || _closing ||
            WindowState==FormWindowState.Minimized || ReaderViewIsOpen || ActiveVideo is not null ||
            DisplayedTab is not { } tab || GetPreviewIdentity(tab) is not { } identity) {
            _previewCandidate=null; return;
        }
        if (_sharpOverviewPreview is {} stale && stale.Identity!=identity) ForgetSharpOverview();
        bool scrolledSinceCapture=ReferenceEquals(_lastScrollTab,tab) && _lastNativeScrollAt>_sharpOverviewCapturedAt;
        if (HasCurrentPreview(identity) && HasSharpOverview(identity) && !popupIdle && !scrolledSinceCapture) return;
        if (_previewCandidate!=identity) {
            _previewCandidate=identity; _previewCandidateSince=now;
            _previewAttempts=0; _lastPreviewAttempt=0;
            return;
        }
        // Failed captures can occur before the first composited frame or
        // while a site is filling in its shell. Retry with a bounded backoff
        // instead of permanently giving up after two attempts.
        int retryMs=popupIdle?1150:_previewAttempts<2?900:_previewAttempts<4?2500:12000;
        if (now-_previewCandidateSince<420 || now-_lastPreviewAttempt<retryMs ||
            (!fixture && !PreviewInputQuiet(popupIdle?285:650)) || Control.MouseButtons!=MouseButtons.None ||
            !CanCaptureTabPreview(identity) || Kit.WKPageGetEstimatedProgress(identity.Page)<.95) return;
        Size size=tab.Host.ClientSize;
        if (size.Width<32 || size.Height<32 || (long)size.Width*size.Height>4_500_000) return;
        // Position verification is only necessary for live popup frosting;
        // hover snapshots do not depend on a JavaScript position response.
        if(!fixture && CanUsePopupViewport(identity) &&
            (_popupPosition is not {} position || position.Identity!=identity ||
             Environment.TickCount64-position.At>480)) {
            ObservePopupViewport(identity);
            if(popupIdle)return;
        }
        _previewAttempts++; _lastPreviewAttempt=now;
        if(popupIdle)_lastDemandCapture=now;
        long began=Stopwatch.GetTimestamp();
        // WM_PRINTCLIENT targets only the app-owned WebKit child into memory.
        // It is never sent while opening All Tabs or changing the selected tab.
        using var frame=tab.CaptureResizeFrame();
        _lastPreviewReadbackMs=Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        if (frame is null || !CanCaptureTabPreview(identity) || !HasPaintedViewport(frame)) return;
        SaveWebsitePreview(identity,frame);
        if(!fixture)MarkPopupViewportCapture(identity,_tabPreviews[tab].Image,PopupViewport(tab));
    }

    private static bool HasPaintedViewport(Bitmap bitmap)
    {
        // The original 6x6 interior grid missed minimal white pages (e.g.
        // YouTube's signed-out home) and dark sites with text only at the top.
        // Sample a denser grid including the edges, while continuing to reject
        // empty white/black captures and unpainted sentinel pixels.
        int min=765,max=0;
        int nx=Math.Min(96,bitmap.Width),ny=Math.Min(64,bitmap.Height);
        for(int y=0;y<ny;y++)for(int x=0;x<nx;x++){
            int px=(int)((long)x*(bitmap.Width-1)/Math.Max(1,nx-1));
            int py=(int)((long)y*(bitmap.Height-1)/Math.Max(1,ny-1));
            var value=bitmap.GetPixel(px,py);
            if(value.ToArgb()==Color.Magenta.ToArgb())return false;
            int light=value.R+value.G+value.B;
            min=Math.Min(min,light); max=Math.Max(max,light);
        }
        return min<742 && max>42 || max-min>30;
    }

    private static bool PreviewInputQuiet(int milliseconds)
    {
        var value=new LastInput { Size=(uint)Marshal.SizeOf<LastInput>() };
        return GetLastInputInfo(ref value) && unchecked((uint)Environment.TickCount-value.When)>(uint)milliseconds;
    }
    [StructLayout(LayoutKind.Sequential)] private struct LastInput { internal uint Size,When; }
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool GetLastInputInfo(ref LastInput value);
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindowVisible(nint window);
}
