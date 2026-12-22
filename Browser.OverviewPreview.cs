using System.Runtime.InteropServices;
using System.Diagnostics;

internal sealed partial class Browser
{
    private readonly record struct PreviewIdentity(Tab Tab,nint Page,nint Window,int Generation,string Url);
    private PreviewIdentity? _previewCandidate;
    private long _previewCandidateSince,_nextOverviewPreviewPoll,_lastPreviewAttempt;
    private int _previewAttempts;
    private double _lastPreviewReadbackMs;

    private PreviewIdentity? GetPreviewIdentity(Tab tab)
    {
        if (tab.ShowsSharedStart || tab.InitialLoadPending || tab.RendererStopped || tab.NavigationFailure is not null ||
            tab.Page==0 || tab.Window==0 || HasPrivateTab(tab) || _videoViews.ContainsKey(tab)) return null;
        string url=DisplayedAddress(tab);
        return Uri.TryCreate(url,UriKind.Absolute,out var final) && final.Scheme is "http" or "https"
            ? new PreviewIdentity(tab,tab.Page,tab.Window,tab.ViewGeneration,url) : null;
    }

    private bool HasCurrentPreview(PreviewIdentity source) =>
        _tabPreviews.TryGetValue(source.Tab,out var saved) &&
        saved.Url==source.Url && saved.Generation==source.Generation && saved.Window==source.Window;

    private Bitmap? CopyCachedOverviewWebsite(Tab tab)
    {
        if (GetPreviewIdentity(tab) is not { } identity || !HasCurrentPreview(identity)) return null;
        return (Bitmap)_tabPreviews[tab].Image.Clone();
    }

    private void SaveWebsitePreview(PreviewIdentity source,Bitmap frame)
    {
        var image=Thumbnail(frame);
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
            !CanUsePopupViewport(identity) || !IsWindowVisible(identity.Window) ||
            !IsChild(tab.Host.Handle,identity.Window) || Kit.ReadUrl(identity.Page)!=identity.Url)
            return;
        var size=tab.Host.ClientSize;
        if(size.Width<32 || size.Height<32 || (long)size.Width*size.Height>4_500_000)return;
        long began=Stopwatch.GetTimestamp();
        using var frame=tab.CaptureResizeFrame();
        _lastPreviewReadbackMs=Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        if(frame is null || GetPreviewIdentity(tab)!=identity || !CanUsePopupViewport(identity) ||
           Kit.ReadUrl(identity.Page)!=identity.Url || !HasPaintedViewport(frame))return;
        SaveWebsitePreview(identity,frame);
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
        if (HasCurrentPreview(identity) && !popupIdle) return;
        if (_previewCandidate!=identity) {
            _previewCandidate=identity; _previewCandidateSince=now;
            _previewAttempts=0; _lastPreviewAttempt=0;
            return;
        }
        if (now-_previewCandidateSince<420 || (!popupIdle && _previewAttempts>=2) || now-_lastPreviewAttempt<1150 ||
            (!fixture && !PreviewInputQuiet(popupIdle?285:850)) || Control.MouseButtons!=MouseButtons.None ||
            !tab.Host.Visible || !tab.Host.IsHandleCreated || !IsWindowVisible(identity.Window) ||
            !IsChild(tab.Host.Handle,identity.Window) || Kit.ReadUrl(identity.Page)!=identity.Url ||
            Kit.WKPageGetEstimatedProgress(identity.Page)<.98) return;
        Size size=tab.Host.ClientSize;
        if (size.Width<32 || size.Height<32 || (long)size.Width*size.Height>4_500_000) return;
        if(!fixture && (_popupPosition is not {} position || position.Identity!=identity ||
            Environment.TickCount64-position.At>480)) {
            ObservePopupViewport(identity);
            if(popupIdle || now-_previewCandidateSince<1120)return;
        }
        _previewAttempts++; _lastPreviewAttempt=now;
        if(popupIdle)_lastDemandCapture=now;
        long began=Stopwatch.GetTimestamp();
        // WM_PRINTCLIENT targets only the app-owned WebKit child into memory.
        // It is never sent while opening All Tabs or changing the selected tab.
        using var frame=tab.CaptureResizeFrame();
        _lastPreviewReadbackMs=Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        if (frame is null || !ReferenceEquals(DisplayedTab,tab) || GetPreviewIdentity(tab)!=identity ||
            !tab.Host.Visible || Kit.ReadUrl(identity.Page)!=identity.Url ||
            !HasPaintedViewport(frame)) return;
        SaveWebsitePreview(identity,frame);
        if(!fixture)MarkPopupViewportCapture(identity,_tabPreviews[tab].Image,PopupViewport(tab));
    }

    private static bool HasPaintedViewport(Bitmap bitmap)
    {
        // Reject uniformly empty or unrendered native backing pixels.
        int min=765,max=0;
        for (int y=1;y<=6;y++) for(int x=1;x<=6;x++) {
            var value=bitmap.GetPixel(x*(bitmap.Width-1)/7,y*(bitmap.Height-1)/7);
            if (value.ToArgb()==Color.Magenta.ToArgb()) return false;
            int light=value.R+value.G+value.B;
            min=Math.Min(min,light);max=Math.Max(max,light);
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
