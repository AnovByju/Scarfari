using System.Net;
using System.Net.Sockets;
using System.Text;

internal sealed partial class Browser
{
    private bool OverviewPreviewFixtureEnabled=>_overviewStyleCheck && Environment.GetEnvironmentVariable("SCARFARI_QA_OVERVIEW_PREVIEW")=="1";
    private TcpListener? _overviewPreviewListener;
    private int _overviewPreviewStage;
    private long _overviewPreviewDeadline,_overviewPrivateSince;
    private Tab? _overviewRedTab,_overviewBlueTab;
    private double _overviewRedMs,_overviewBlueMs;

    private async Task ServePreviewFixture(TcpListener listener)
    {
        try {
            while(true) {
                using var client=await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                using var stream=client.GetStream();
                using var reader=new StreamReader(stream,Encoding.ASCII,false,1024,true);
                var request=(await reader.ReadLineAsync().ConfigureAwait(false))??"";
                while (await reader.ReadLineAsync().ConfigureAwait(false) is { Length:>0 }) { }
                if(request.Contains("/download ",StringComparison.Ordinal)){
                    await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Disposition: attachment; filename=tab-transfer-fixture.txt\r\nContent-Length: 5\r\nConnection: close\r\n\r\nprobe"u8.ToArray()).ConfigureAwait(false);
                    continue;
                }
                string color=request.Contains("/red ",StringComparison.Ordinal)?"red":
                    request.Contains("/blue ",StringComparison.Ordinal)?"blue":"green";
                string shade=color=="red"?"#bd3221":color=="blue"?"#2344bf":"#348227";
                string body=$"<!doctype html><title>Thumbnail {color}</title><style>html,body{{margin:0;height:100%;background:{shade};color:white}} .article{{height:42vh;background:linear-gradient(90deg,#f1bfad 0 48%,#4f79ed 52% 100%)}} </style><div class='article'></div><h1>Thumbnail {color}</h1>";
                if(color=="green")body="<!doctype html><title>Sparse page</title><style>html,body{margin:0;background:#fff;color:#111}</style><div style='width:100%;height:24px;background:#1775dd'>Navigation</div><div style='margin:5px 0 0 10px;font-size:12px'>A minimal page</div>";
                byte[] bytes=Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nContent-Length: {body.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n{body}");
                await stream.WriteAsync(bytes).ConfigureAwait(false);
            }
        } catch(Exception error) when(error is SocketException or IOException or ObjectDisposedException) { }
    }

    private void CheckOverviewPreview()
    {
        string UriFor(string id)=>$"http://127.0.0.1:{((IPEndPoint)_overviewPreviewListener!.LocalEndpoint).Port}/{id}";
        void Done(string text,int result) { _overviewPreviewListener?.Stop(); FinishSmoke(text,result); }
        if(_overviewPreviewStage==0) {
            using(var blank=new Bitmap(600,400)){
                using var g=Graphics.FromImage(blank);
                g.Clear(Color.White);
                if(HasPaintedViewport(blank)){Done("FAIL: blank white preview accepted",1);return;}
                g.Clear(Color.Black);
                if(HasPaintedViewport(blank)){Done("FAIL: blank black preview accepted",1);return;}
                g.Clear(Color.Magenta);
                if(HasPaintedViewport(blank)){Done("FAIL: sentinel preview accepted",1);return;}
                g.Clear(Color.White);g.FillRectangle(Brushes.Blue,0,1,600,14);
                if(!HasPaintedViewport(blank)){Done("FAIL: sparse top-edge content rejected",1);return;}
            }
            _overviewPreviewListener=new TcpListener(IPAddress.Loopback,0);
            LocalOriginPolicy.StartFixture(_overviewPreviewListener);
            _=ServePreviewFixture(_overviewPreviewListener);
            _overviewPreviewDeadline=Environment.TickCount64+18000;
            if(Environment.GetEnvironmentVariable("SCARFARI_QA_LIVE_TAB_TRANSFER")=="2"){
                _overviewPreviewStage=99;
                CheckActualDetachedDownload(UriFor,Done);
                return;
            }
            _overviewRedTab=_active!;
            NavigateTab(_overviewRedTab,UriFor("red"));
            _overviewPreviewStage=1;
            return;
        }
        if(Environment.TickCount64>_overviewPreviewDeadline) {
            var active=DisplayedTab;
            Done($"FAIL: overview previews did not verify at stage {_overviewPreviewStage}; attempt {_previewAttempts}; last capture {_lastPreviewReadbackMs:F1}ms; address={DisplayedAddress(active)}; progress={(active?.Page is { } p && p!=0 ? Kit.WKPageGetEstimatedProgress(p):0):F2}; pending={active?.InitialLoadPending}; candidate={_previewCandidate.HasValue}; hostVisible={active?.Host.Visible}; controlButtons={Control.MouseButtons}.",1);
            return;
        }
        if(_overviewPreviewStage>=2)PollWebsitePreviewAfterIdle(fixture:true);
        switch(_overviewPreviewStage) {
            case 1:
                if(_overviewRedTab is not { Page: not 0 } red || Kit.ReadUrl(red.Page)!=UriFor("red") ||
                   Kit.WKPageGetEstimatedProgress(red.Page)<.98 || GetPreviewIdentity(red) is null ||
                   _chromeAddress!=UriFor("red"))return;
                // Open the strip before waiting for a rendered frame, since
                // adding the second tab changes the native viewport size.
                if(_overviewBlueTab is null) {
                    AddTab(false,UriFor("blue"),deferRestore:true);
                    _overviewBlueTab=_items[^1];
                    if (_overviewBlueTab.Page!=0 || _active!=red || _overviewBlueTab.ShowsSharedStart ||
                        BuildWindowSession()?.Tabs.Last()!=UriFor("blue")) {
                        Done("FAIL: deferred tab started a renderer early or lost its address",1);return;
                    }
                    return;
                }
                if(GetPreviewIdentity(red) is not { } visible || !CanUsePopupViewport(visible))return;
                using(var firstPaint=red.CaptureResizeFrame()){
                    if(firstPaint is null || !HasPaintedViewport(firstPaint))return;
                    var pixel=firstPaint.GetPixel(firstPaint.Width/2,firstPaint.Height/2);
                    if(pixel.R<pixel.G+45)return;
                }
                if(_tabPreviews.ContainsKey(red)){Done("FAIL: fixture captured before tab handoff",1);return;}
                if(Environment.GetEnvironmentVariable("SCARFARI_QA_STALE_HOVER")=="1"){
                    using var stale=new Bitmap(80,60);
                    using(var paint=Graphics.FromImage(stale))paint.Clear(Color.Blue);
                    SaveWebsitePreview(visible,stale);
                }
                SelectTab(_overviewBlueTab);
                using(var captured=CopyCachedOverviewWebsite(red)){
                    var px=captured?.GetPixel(captured.Width/2,captured.Height/2) ?? Color.Empty;
                    if(captured is null || px.R<px.G+45){
                        Done("FAIL: quick switch did not retain the outgoing tab image",1);return;
                    }
                }
                if(Environment.GetEnvironmentVariable("SCARFARI_QA_LIVE_TAB_TRANSFER")=="1"){
                    var page=red.Page;var handle=red.Window;var generation=red.ViewGeneration;
                    bool ordered=_tabs.MoveTab(red.Strip,1) && _items[^1]==red;
                    var windows=ScarfariWindows.Active!;
                    windows.NewTabTransferWindow(new Point(160,160),Size,target=>{
                        MoveLiveTab(red,target);
                        bool routed=target._downloads is {} downloadOwner &&
                            SafariDownloads.CheckDetachedRouteForFixture(_context,page,downloadOwner,false);
                        _downloads?.Dispose(); // emulate original browser releasing its pool client
                        routed&=target._downloads is {} stillOwner &&
                            SafariDownloads.CheckDetachedRouteForFixture(_context,page,stillOwner,true);
                        var settle=new System.Windows.Forms.Timer{Interval=500};settle.Tick+=(_,_)=>{settle.Dispose();
                            using var bitmap=red.CaptureResizeFrame();
                            var color=bitmap?.GetPixel(bitmap.Width/2,bitmap.Height/2)??Color.Empty;
                            bool good=routed && ordered && _items.Count==1 && _active==_overviewBlueTab &&
                                target._items.Count==1 && target._active==red && red.Host.FindForm()==target &&
                                red.Page==page && red.Window==handle && red.ViewGeneration==generation &&
                                Kit.ReadUrl(page)==UriFor("red") && color.R>color.G+45;
                            string detail=$" routed={routed} order={ordered} sourceCount={_items.Count} sourceActive={_active==_overviewBlueTab} destCount={target._items.Count} destActive={target._active==red} parent={red.Host.FindForm()==target} page={red.Page==page} window={red.Window==handle} generation={red.ViewGeneration==generation} url={Kit.ReadUrl(page)==UriFor("red")} bitmap={bitmap is not null} pixel={color}";
                            target.Close();
                            Done(good?"PASS: source reordered; live tab kept identical WebKit page, HWND and generation while rendering in a separate window; its download route survived the source download model closing.":"FAIL: live tab move or source reorder"+detail,good?0:1);
                        };settle.Start();
                    },_smoke+".detach-window");
                    _overviewPreviewStage=99;
                    return;
                }
                _overviewRedMs=_lastPreviewReadbackMs;
                if (_overviewBlueTab.RestoreAddress is not null || _overviewBlueTab.Page==0) {
                    Done("FAIL: deferred tab did not start on selection",1);return;
                }
                _overviewPreviewStage=2;
                break;
            case 2:
                if(!_tabPreviews.ContainsKey(_overviewBlueTab!))return;
                if(GetPreviewIdentity(_overviewBlueTab!) is not {} sharpIdentity || !HasSharpOverview(sharpIdentity))return;
                using(var low=CopyCachedOverviewWebsite(_overviewRedTab!))
                using(var high=CopySharpOverviewWebsite(_overviewBlueTab!)){
                    if(low is null || high is null || Math.Max(low.Width,low.Height)>540 ||
                       high.Size!=_overviewBlueTab!.Host.ClientSize || _sharpOverviewPreview?.Identity.Tab!=_overviewBlueTab){
                        Done("FAIL: preview resolution or active-only high-resolution ownership",1);return;
                    }
                }
                _overviewBlueMs=_lastPreviewReadbackMs;
                SynchronizeWebsiteChromeFrost(website:true);
                if (WebsiteTransparencyAvailable() && !CheckWebsiteFrostRows()) {
                    Done("FAIL: kept snapshot did not visibly spread diffuse webpage color across both browser chrome rows",1);return;
                }
                // Use a real rendered native website with an opaque transition
                // surface: the native HWND and all grid children must be hidden.
                _overview.MotionOverrideForFixture=true;
                SetOverview(true,focusSearch:false,interactivePinchPhase:.45f);
                if(!_overview.MotionSurfaceIsolatedForFixture || _overviewBlueTab!.Host.Visible){
                    Done("FAIL: underlying webpage or tile HWND visible during motion",1);return;
                }
                SetOverview(false,focusSearch:false);
                _overview.MotionOverrideForFixture=null;
                _toolbar.ClickOverviewForSmoke();
                if(!_overview.Visible || !_overview.CheckWebsiteThumbnailColors(_overviewRedTab!,_overviewBlueTab!) ||
                    !_overview.CheckPreviewQualityForFixture(_overviewBlueTab!,_overviewRedTab!)) {
                    Done("FAIL: actual overview cards did not contain two distinct viewport images",1); return;
                }
                _toolbar.ClickOverviewForSmoke();
                SelectTab(_overviewRedTab!);
                if(_sharpOverviewPreview is not null){Done("FAIL: inactive high-resolution preview retained",1);return;}
                _preferences.TintChrome=false; // previews must work with website tint disabled
                NavigateTab(_overviewRedTab!,UriFor("green"));
                if (_websiteChromeFrost is not null || _tabPreviews.ContainsKey(_overviewRedTab!)) {
                    Done("FAIL: prior website texture survived navigation dispatch",1);return;
                }
                _overviewPreviewStage=3;
                break;
            case 3:
                if(_overviewRedTab?.Page==0 || DisplayedAddress(_overviewRedTab!)!=UriFor("green") ||
                    Kit.ReadUrl(_overviewRedTab!.Page)!=UriFor("green") ||
                    Kit.WKPageGetEstimatedProgress(_overviewRedTab.Page)<.98)return;
                // A URL change must not surface an old image, even when the
                // slot has not yet made its scheduled new capture.
                using(var snapshot=CopyCachedOverviewWebsite(_overviewRedTab)) {
                    if(snapshot is null)return; // ensure the sparse new page really gets a preview
                    var px=snapshot.GetPixel(snapshot.Width/2,snapshot.Height/2);
                    if(px.R>px.G+35){Done("FAIL: stale navigation image reused",1);return;}
                    var header=snapshot.GetPixel(snapshot.Width/2,Math.Min(4,snapshot.Height-1));
                    if(header.B<header.R+30){Done("FAIL: sparse page header missing",1);return;}
                }
                AddTab(false,UriFor("green"),privateTab:true);
                _overviewPrivateSince=Environment.TickCount64;
                _overviewPreviewStage=4;
                break;
            case 4:
                if(Environment.TickCount64-_overviewPrivateSince<1500 ||
                    _active is not { Page: not 0 } ||
                    Kit.WKPageGetEstimatedProgress(_active.Page)<.98)return;
                SynchronizeWebsiteChromeFrost(website:true);
                bool safe=!_tabPreviews.ContainsKey(_active) && CopyCachedOverviewWebsite(_active) is null && _websiteChromeFrost is null;
                Done($"{(safe?"PASS":"FAIL")}: quick switch captured the outgoing red tab for hover before idle; All Tabs rendered full-resolution active blue and compact background red previews; outgoing sharp preview released; {(WebsiteTransparencyAvailable()?"both toolbar and tab strip visibly showed one diffuse page texture":"OS transparency disabled, flat chrome kept")}; sparse white page captured with tint disabled; stale URL image not reused; private tab remained uncached and unfrosted: {safe}. Owned Win32 readbacks red={_overviewRedMs:F1}ms, blue={_overviewBlueMs:F1}ms.",safe?0:1);
                break;
        }
    }

    private void CheckActualDetachedDownload(Func<string,string> uri,Action<string,int> done)
    {
        if(ScarfariWindows.Active is not {} windows){done("FAIL: no application window router",1);return;}
        void WaitUntil(Func<bool> ready,Action then,string reason){
            long deadline=Environment.TickCount64+5000;
            var timer=new System.Windows.Forms.Timer{Interval=100};
            timer.Tick+=(_,_)=>{
                if(ready()){timer.Dispose();then();}
                else if(Environment.TickCount64>deadline){timer.Dispose();done("FAIL: "+reason,1);}
            };
            timer.Start();
        }
        windows.NewTabTransferWindow(new Point(160,160),Size,source=>{
            source.AddTab(false,uri("red"));
            var tab=source._active!;
            WaitUntil(()=>tab.Page!=0 && Kit.ReadUrl(tab.Page)==uri("red") && Kit.WKPageGetEstimatedProgress(tab.Page)>.98,()=>{
                var page=tab.Page;var handle=tab.Window;var context=source._context;
                windows.NewTabTransferWindow(new Point(180,180),Size,target=>{
                    source.MoveLiveTab(tab,target);
                    source.Close();
                    if(!source.IsDisposed || target._downloads is not {} model ||
                        !SafariDownloads.CheckDetachedRouteForFixture(context,page,model,true)){
                        target.Close();done("FAIL: source closed without retaining destination download route",1);return;
                    }
                    target.NavigateTab(tab,uri("blue"));
                    WaitUntil(()=>tab.Page==page && tab.Window==handle && Kit.ReadUrl(tab.Page)==uri("blue") &&
                        Kit.WKPageGetEstimatedProgress(tab.Page)>.98,()=>{
                        if(Environment.GetEnvironmentVariable("SCARFARI_QA_SKIP_TAB_DOWNLOAD")=="1"){
                            target.Close();
                            done("PASS: live WebKit page navigated after source closed, with no download attempted.",0);
                            return;
                        }
                        WaitUntil(()=>model.PromptOpenForFixture &&
                            Application.OpenForms.OfType<SaveDownloadSheet>().FirstOrDefault() is { Visible:true },()=>{
                            Application.OpenForms.OfType<SaveDownloadSheet>().First(d=>d.Visible).Close();
                            var cleanup=new System.Windows.Forms.Timer{Interval=850};
                            cleanup.Tick+=(_,_)=>{
                                cleanup.Dispose();
                                target.Close();
                                var settle=new System.Windows.Forms.Timer{Interval=400};
                                settle.Tick+=(_,_)=>{
                                    settle.Dispose();
                                    done("PASS: moved live WebKit page kept the same HWND, navigated after source closed, and opened the destination window's native download prompt; canceled without saving.",0);
                                };settle.Start();
                            };cleanup.Start();
                        },"detached download prompt did not reach the destination window");
                        target.NavigateTab(tab,uri("download"));
                    },"detached page did not complete new navigation after source closed");
                },_smoke+".download-destination");
            },"source fixture page did not load");
        },_smoke+".download-source");
    }

    private bool CheckWebsiteFrostRows()
    {
        if (_websiteChromeFrost is null || !_tabs.Visible) return false;
        using var toolbar=new Bitmap(_toolbar.Width,_toolbar.Height);
        using var tabs=new Bitmap(_tabs.Width,_tabs.Height);
        _toolbar.DrawToBitmap(toolbar,_toolbar.ClientRectangle);
        _tabs.DrawToBitmap(tabs,_tabs.ClientRectangle);
        static bool Diffuse(Bitmap b,int y) {
            var left=b.GetPixel(b.Width/4,y);
            var right=b.GetPixel(b.Width*3/4,y);
            var middle=b.GetPixel(b.Width/2,y);
            return left.R-right.R>=20 && right.B-left.B>=8 && middle.R>right.R+6 && middle.R<left.R-6;
        }
        using var pair=new Bitmap(Math.Max(toolbar.Width,tabs.Width),toolbar.Height+tabs.Height);
        using(var g=Graphics.FromImage(pair)){
            g.DrawImageUnscaled(toolbar,0,0);
            g.DrawImageUnscaled(tabs,_tabs.Left,toolbar.Height);
        }
        pair.Save(_smoke+".website-chrome.png");
        return Diffuse(toolbar,2) && Diffuse(tabs,1);
    }
}

internal sealed partial class SafariTabOverview
{
    internal bool CheckWebsiteThumbnailColors(object first,object second)
    {
        bool Match(object key,bool red) {
            if(_entries.FirstOrDefault(entry=>ReferenceEquals(entry.Key,key))?.Preview is not Bitmap image)return false;
            var sample=image.GetPixel(image.Width/2,image.Height/2);
            return red ? sample.R>sample.G+45 && sample.R>sample.B+45 : sample.B>sample.R+45 && sample.B>sample.G+45;
        }
        return Match(first,true) && Match(second,false);
    }
}
