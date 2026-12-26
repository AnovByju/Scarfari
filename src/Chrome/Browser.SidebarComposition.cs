using System.Runtime.InteropServices;

internal sealed partial class Browser
{
    private SidebarNoCopy[]? _sidebarPaintGuards;
    private int _sidebarWebsitePhase,_sidebarWebsiteFrames,_sidebarWebsiteFailures;
    private Size _sidebarWebsiteClosedSize;
    private void CheckSidebarWebsiteMotion()
    {
        if(_active is not {} tab) { FinishSmoke("FAIL: no fixture tab",1);return; }
        if(DateTime.UtcNow>_deadline){FinishSmoke($"FAIL: website sidebar timed out in phase {_sidebarWebsitePhase}",1);return;}
        if(_sidebarWebsitePhase==0) {
            tab.BeginVisitFromStart("about:blank");
            tab.LoadHtml(ViewportFixture);
            UpdatePagePresentation();
            _sidebarWebsitePhase=1;
        } else if(_sidebarWebsitePhase==1 && ViewportMatches(tab,out _)) {
            _sidebarWebsiteClosedSize=tab.Host.ClientSize;
            _sidebarWebsitePhase=2;
            SetSidebar(true,animate:true);
        } else if(_sidebarWebsitePhase==2 && !_sidebarMotion.Enabled && ViewportMatches(tab,out _) &&
                  tab.Host.Width<_sidebarWebsiteClosedSize.Width) {
            _sidebarWebsitePhase=3;
            SetSidebar(false,animate:true);
        } else if(_sidebarWebsitePhase==3 && !_sidebarMotion.Enabled && ViewportMatches(tab,out _) &&
                  tab.Host.ClientSize==_sidebarWebsiteClosedSize) {
            bool ok=_sidebarWebsiteFrames>=4 && _sidebarWebsiteFailures==0 && !_sidebar.Visible;
            FinishSmoke($"{(ok?"PASS":"FAIL")}: native viewport stays full width while the moving host clips it; {_sidebarWebsiteFrames} intermediate widths, {_sidebarWebsiteFailures} mismatches, final page size restored.",ok?0:1);
        }
    }
    private string? _sidebarSeamDetail;
    private int _sidebarCleanFrames,_sidebarNoCopyMoves,_sidebarSeamFailures,_sidebarChromeJumps;
    private int _sidebarRailSamples,_sidebarRailFailures,_sidebarFavoriteFrames,_sidebarFavoriteFailures,_sidebarSqueezeOpen,_sidebarSqueezeClose;
    private long _sidebarFirstTick;
    private bool SidebarRailCheck=>_sidebarMotionCheck && Environment.GetEnvironmentVariable("SCARFARI_QA_SIDEBAR_RAIL")=="1";
    private readonly List<long> _sidebarOpenGaps=new(), _sidebarCloseGaps=new();
    private double _sidebarOpenPaintMillis,_sidebarClosePaintMillis;
    private int _sidebarOpenPaintCount,_sidebarClosePaintCount;
    private int _sidebarPaintCount=>_sidebarOpenPaintCount+_sidebarClosePaintCount;
    private int SidebarMeasuredTicks=>_sidebarOpenGaps.Count+_sidebarCloseGaps.Count;
    private bool SidebarTimingOnly => _sidebarMotionCheck && Environment.GetEnvironmentVariable("SCARFARI_QA_SIDEBAR_TIMING")=="1";
    private readonly bool _oldSidebarCloseForTiming=Environment.GetEnvironmentVariable("SCARFARI_QA_SIDEBAR_OLD_CLOSE")=="1";
    private readonly Dictionary<string,(int Count,double Ms)> _sidebarPaintByType=new();
    private string SidebarTimingReport {
        get {
            string top=string.Join(", ",_sidebarPaintByType.OrderByDescending(kv=>kv.Value.Ms).Take(5).Select(kv=>$"{kv.Key}={kv.Value.Count}/{kv.Value.Ms:F1}ms"));
            return $"; dcomp={_dcompSidebar.LastStatus}; OPEN actual WM_PAINT={_sidebarOpenPaintCount} ({_sidebarOpenPaintMillis:F1}ms), tick gaps={string.Join(",",_sidebarOpenGaps)} ms, p95={GapP95(_sidebarOpenGaps)}ms, max={(_sidebarOpenGaps.Count>0?_sidebarOpenGaps.Max():0)}ms; CLOSE actual WM_PAINT={_sidebarClosePaintCount} ({_sidebarClosePaintMillis:F1}ms), tick gaps={string.Join(",",_sidebarCloseGaps)} ms, p95={GapP95(_sidebarCloseGaps)}ms, max={(_sidebarCloseGaps.Count>0?_sidebarCloseGaps.Max():0)}ms; top=[{top}]";
        }
    }
    private static long GapP95(List<long> gaps){
        if(gaps.Count==0)return 0;
        var sorted=gaps.OrderBy(x=>x).ToArray();
        return sorted[(int)Math.Min(sorted.Length-1,Math.Ceiling(sorted.Length*.95)-1)];
    }
    private void ObserveSidebarPaint(string controlName,long start) {
        if (!_sidebarMotion.Enabled) return;
        var elapsed=System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if (_sidebarRequested) { _sidebarOpenPaintCount++; _sidebarOpenPaintMillis+=elapsed; }
        else { _sidebarClosePaintCount++; _sidebarClosePaintMillis+=elapsed; }
        var cur=_sidebarPaintByType.GetValueOrDefault(controlName);
        _sidebarPaintByType[controlName]=(cur.Count+1,cur.Ms+elapsed);
    }

    private void BeginSidebarPaint()
    {
        if (_sidebarPaintGuards is not null || !IsHandleCreated || _closing) return;
        if (_sidebarMotionCheck && Environment.GetEnvironmentVariable("SCARFARI_QA_SIDEBAR_RIGHT")=="1")
            _toolbar.SetWindowControls("macOS (right)");
        IEnumerable<Control> controls=new Control[] { _sidebar,_sidebar.Header,_tabs,_toolbar };
        controls=controls.Concat(_toolbar.Controls.Cast<Control>()).Concat(_sidebar.Header.Controls.Cast<Control>()).Concat(_toolbar.SidebarTrafficControls);
        if (HasNativeStart)
            controls=controls.Concat(new Control[] { _area,_home }).Concat(_home.Controls.Cast<Control>());
        if (HasNativeStart) {
            _tabs.SetSidekickBacking(true);
            controls=controls.Concat(Descendants(_tabs));
        }
        var guarded=controls.Distinct().ToHashSet();
        if (SidebarTimingOnly) controls=guarded.Concat(guarded.SelectMany(Descendants));
        _sidebarPaintGuards=controls.Distinct().Select(control=> {
            string typeName=control.GetType().Name;
            return new SidebarNoCopy(control,()=> { if(_sidebarMotionCheck) _sidebarNoCopyMoves++; },SidebarTimingOnly ? start=>ObserveSidebarPaint(typeName,start) : null,guarded.Contains(control));
        }).ToArray();
        static IEnumerable<Control> Descendants(Control root) => root.Controls.Cast<Control>().SelectMany(c=>new[]{c}.Concat(Descendants(c)));
    }

    // In a motion tick only the tab rail's wallpaper origin moves. The
    // Start Page palette and full-window sample are invariant; regular layout
    // (including the first and final transition layouts) still updates them.
    private void PositionStartChromeDuringSidebar(int left,int top)
    {
        bool wallpaper=_homeAppearance!=HomeAppearance.Dark && ClientSize.Width-left>1 && ClientSize.Height>1;
        _tabs.SetStartBackdrop(wallpaper ? new Rectangle(-left,-top,ClientSize.Width,ClientSize.Height) : null,
            wallpaper ? _homeAppearance : HomeAppearance.Pastel, safariGlass:wallpaper && CurrentLook.StartChrome!="Tinted");
    }

    private void PresentSidebarPaint()
    {
        if (_sidebarPaintGuards is null || _closing || Disposing || IsDisposed || !IsHandleCreated) return;
        // The Start Page already invalidates its changed wallpaper and
        // layout. Do not walk the whole form and all child HWNDs a second time.
        if (!HasNativeStart || StartWallpaper.FullRasterTimingBaseline)
        foreach (var surface in new Control[] { _toolbar,_tabs,_sidebar })
            if (surface is { IsHandleCreated:true, Visible:true }) WindowChrome.PaintStartFrame(surface.Handle,immediate:false);
        if (HasNativeStart) {
            if (SidebarRailCheck && !_sidebarRequested && _sidebarReveal is >.10 and <.90 && _tabs.Visible) {
                _sidebarRailSamples++;
                if (!_tabs.CheckComposedSidekickRail()) _sidebarRailFailures++;
            }
            if (_sidebarMotionCheck && !SidebarTimingOnly && _sidebarReveal is >.10 and <.90 &&
                _sidebar.Width>2 && _sidebar.Right>8 && _area.Width>10 && _sidebar.Height>80) {
                if (CheckSidebarSlideSeam()) _sidebarCleanFrames++;
                else _sidebarSeamFailures++;
            }
        }
    }

    private bool CheckSidebarSlideSeam()
    {
        if (_homeAppearance==HomeAppearance.Dark || SystemInformation.HighContrast) return true;
        if (_sidebar.Right!=_area.Left) return false;
        using var edge=new Bitmap(2,_sidebar.Height);
        using (var g=Graphics.FromImage(edge)) {
            // Sample the gutter beside the sidebar, where there is no glass tint.
            g.TranslateTransform(-(_sidebar.Width-2),0);
            _sidebar.PaintLayerForCheck(g);
        }
        using var page=new Bitmap(2,_home.Height);
        using (var g=Graphics.FromImage(page)) _home.PaintBackdrop(g,new Rectangle(0,0,2,_home.Height));
        using var expected=new Bitmap(3,_sidebar.Height);
        using (var g=Graphics.FromImage(expected))
            StartWallpaper.PaintWindow(g,new Rectangle(2-_area.Left,0,ClientSize.Width,ClientSize.Height),
                new Rectangle(Point.Empty,expected.Size),_homeAppearance);
        for (int y=_area.Top+16;y<edge.Height-14;y+=69) {
            if (edge.GetPixel(1,y)!=expected.GetPixel(1,y) ||
                page.GetPixel(0,y-_area.Top)!=expected.GetPixel(2,y)) {
                _sidebarSeamDetail ??= $"left={_area.Left} top={_area.Top} y={y} edge={edge.GetPixel(1,y)} expected={expected.GetPixel(1,y)} page={page.GetPixel(0,y-_area.Top)} expected={expected.GetPixel(2,y)}";
                return false;
            }
        }
        return true;
    }

    private void EndSidebarPaint()
    {
        var guards=_sidebarPaintGuards;
        _sidebarPaintGuards=null;
        _tabs.SetSidekickBacking(false);
        if (guards is not null) foreach (var guard in guards) guard.Dispose();
    }

    // Win32 otherwise copies the old child-window pixels to the new location.
    // That is wrong for these window-anchored glass and wallpaper surfaces.
    private sealed class SidebarNoCopy : NativeWindow,IDisposable
    {
        private readonly Control _surface;
        private readonly Action _onMove;
        private readonly Action<long>? _onPaint;
        private readonly bool _noCopy;
        internal SidebarNoCopy(Control surface,Action onMove,Action<long>? onPaint,bool noCopy)
        {
            _surface=surface;
            _onMove=onMove;
            _onPaint=onPaint;
            _noCopy=noCopy;
            _surface.HandleCreated+=Attach;
            if (surface.IsHandleCreated) Attach(surface,EventArgs.Empty);
        }
        private void Attach(object? sender,EventArgs e)
        {
            if (Handle==0 && !_surface.IsDisposed && _surface.IsHandleCreated) AssignHandle(_surface.Handle);
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct WindowPosition { internal nint Window,After; internal int X,Y,Width,Height; internal uint Flags; }
        protected override void WndProc(ref Message message)
        {
            if(_noCopy && message.Msg==0x0046 && message.LParam!=0) { // WM_WINDOWPOSCHANGING
                var position=Marshal.PtrToStructure<WindowPosition>(message.LParam);
                if((position.Flags & 0x0003)!=0x0003) {
                    position.Flags|=0x0100; // SWP_NOCOPYBITS
                    Marshal.StructureToPtr(position,message.LParam,false);
                    _onMove();
                }
            }
            if (message.Msg==0x000F && _onPaint is { } onPaint) {
                long start=System.Diagnostics.Stopwatch.GetTimestamp();
                base.WndProc(ref message);
                onPaint(start);
            } else base.WndProc(ref message);
        }
        public void Dispose()
        {
            _surface.HandleCreated-=Attach;
            if(Handle!=0) ReleaseHandle();
        }
    }
}
