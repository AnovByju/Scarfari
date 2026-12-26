internal sealed partial class Browser
{
    private readonly bool _rendererRecoveryCheck;
    private TableLayoutPanel? _rendererRecoveryPanel;
    private Button? _rendererReloadButton;
    private int _rendererFixturePhase, _rendererFixtureRequests;
    private Tab? _rendererFixtureTab, _rendererFixtureOther;
    private int _rendererFixtureOldGeneration;
    private readonly long _rendererFixtureUntil = Environment.TickCount64 + 30000;

    private bool ShouldShowRendererRecovery(Tab? tab) =>
        !_showOverview && !_overviewClosing && !ReaderViewIsOpen && tab is { RendererStopped: true };

    private void SynchronizeRendererRecovery(Tab? tab)
    {
        if (!ShouldShowRendererRecovery(tab)) {
            if (_rendererRecoveryPanel is not null) _rendererRecoveryPanel.Visible=false;
            return;
        }
        if (_rendererRecoveryPanel is null) {
            var grid=new TableLayoutPanel { Dock=DockStyle.Fill, ColumnCount=3, RowCount=4,
                AccessibleName="Web page process stopped", GrowStyle=TableLayoutPanelGrowStyle.FixedSize };
            grid.ColumnStyles.Add(new(SizeType.Percent,50));
            grid.ColumnStyles.Add(new(SizeType.Absolute,340));
            grid.ColumnStyles.Add(new(SizeType.Percent,50));
            grid.RowStyles.Add(new(SizeType.Percent,50));
            grid.RowStyles.Add(new(SizeType.Absolute,70));
            grid.RowStyles.Add(new(SizeType.Absolute,40));
            grid.RowStyles.Add(new(SizeType.Percent,50));
            var label=new Label { Dock=DockStyle.Fill, TextAlign=ContentAlignment.MiddleCenter, ForeColor=SystemColors.WindowText,
                Text="This page stopped responding.\nReload it, or enter a different address." };
            var button=new Button { AutoSize=true, Anchor=AnchorStyles.Top, Text="Reload Page", AccessibleName="Reload Page" };
            button.Click+=(_,_)=>{ if (_active is { } current) RetryStoppedTab(current); };
            button.FlatStyle=FlatStyle.Flat;
            button.Padding=new Padding(12,2,12,2);
            label.Name="RecoveryDescription";
            grid.Controls.Add(label,1,1);
            grid.Controls.Add(button,1,2);
            _rendererReloadButton=button;
            _rendererRecoveryPanel=grid;
            _area.Controls.Add(grid);
        }
        ApplyRendererRecoveryAppearance();
        var recoveryAddress = DisplayedAddress(tab!);
        string site = Uri.TryCreate(recoveryAddress, UriKind.Absolute, out var url) ? url.Host : "";
        _rendererRecoveryPanel.Controls["RecoveryDescription"]!.Text =
            (site.Length > 0 ? $"The page at {site} stopped responding." : "This page stopped responding.")
            + "\nReload it, or enter a different address.";
        _rendererRecoveryPanel.Visible=true;
        _rendererRecoveryPanel.BringToFront();
    }

    private void ApplyRendererRecoveryAppearance()
    {
        if (_rendererRecoveryPanel is not {} panel || _rendererReloadButton is not {} button) return;
        bool dark = (_previewLook?.Theme ?? _preferences?.WindowAppearance) != "Light";
        bool hc = SystemInformation.HighContrast;
        panel.BackColor = hc ? SystemColors.Window : dark ? Color.FromArgb(30,32,36) : Color.FromArgb(248,249,251);
        Color ink = hc ? SystemColors.WindowText : dark ? Color.FromArgb(244,245,247) : Color.FromArgb(25,30,38);
        panel.Controls["RecoveryDescription"]!.ForeColor = ink;
        button.UseVisualStyleBackColor = false;
        button.ForeColor = hc ? SystemColors.HighlightText : Color.White;
        button.BackColor = hc ? SystemColors.Highlight : Color.FromArgb(0,89,189);
        button.FlatAppearance.BorderSize = hc ? 1 : 0;
        button.FlatAppearance.BorderColor = ink;
        button.FlatAppearance.MouseOverBackColor = hc ? SystemColors.Highlight : Color.FromArgb(0,103,211);
        button.FlatAppearance.MouseDownBackColor = hc ? SystemColors.Highlight : Color.FromArgb(0,72,153);
    }

    private bool TryRecoverTabNavigation(Tab tab)
    {
        if (tab.RendererStopped) { RetryStoppedTab(tab); return true; }
        if (!tab.TryRetryStalledNavigation()) return false;
        if(tab==_active) {
            UpdatePagePresentation();
            QueueViewportRepaint();
            RefreshAddress();
        }
        return true;
    }

    private void RetryStoppedTab(Tab tab)
    {
        if (!tab.RetryStoppedRenderer()) return;
        if (tab == _active) {
            UpdatePagePresentation();
            QueueViewportRepaint();
            RefreshAddress();
        }
    }

    private void CheckRendererRecovery()
    {
        if (Environment.TickCount64 > _rendererFixtureUntil) {
            FinishSmoke($"FAIL: renderer recovery phase {_rendererFixturePhase}; callback={_rendererFixtureTab?.RendererStopped}; overlay={_rendererRecoveryPanel?.Visible}",1);
            return;
        }
        if(_active is not {} tab || _blankCheck is not {} server)return;
        string title=tab.Page==0 ? "" : Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page));
        switch(_rendererFixturePhase) {
        case 0:
            _rendererFixtureTab=tab;
            NavigateTab(tab,server.Address);
            _rendererFixturePhase++;
            break;
        case 1:
            if(title!="Favorite fixture" || DisplayedAddress(tab)!=server.Address) break;
            NavigateTab(tab,server.Address+"?tab=visited");
            _rendererFixturePhase=6;
            break;
        case 6:
            if(title!="Favorite fixture" || DisplayedAddress(tab)!=server.Address+"?tab=visited" || !Kit.WKPageCanGoBack(tab.Page)) break;
            AddTab(false,server.Address+"?tab=second");
            _rendererFixtureOther=_active;
            _rendererFixturePhase=5;
            break;
        case 5:
            if(title!="Favorite fixture" || DisplayedAddress(tab)!=server.Address+"?tab=second") break;
            SelectTab(_rendererFixtureTab!);
            _rendererFixtureOldGeneration=_rendererFixtureTab!.ViewGeneration;
            _rendererFixtureOther!.ExpectFixtureTermination();
            _rendererFixtureRequests=server.Requests;
            _rendererFixtureTab.TerminateForRecoveryFixture();
            _rendererFixturePhase=2;
            break;
        case 2:
            if(!tab.RendererStopped || _rendererRecoveryPanel?.Visible!=true || _rendererReloadButton is null) break;
            if(DisplayedAddress(tab)!=server.Address+"?tab=visited"){FinishSmoke("FAIL: original URL lost on process exit",1);return;}
            CheckStoppedWindowChrome();
            _rendererFixtureOther!.Label.AccessibilityObject.DoDefaultAction();
            if (_active != _rendererFixtureOther || DisplayedAddress(_active!)!=server.Address+"?tab=second")
                throw new InvalidOperationException("Switching after renderer termination did not show the selected tab's address.");
            CheckRecoveryTabSwitch(tab);
            _rendererFixturePhase++;
            break;
        case 3:
            if(_rendererRecoveryPanel?.Visible!=true)break;
            _rendererReloadButton!.PerformClick();
            _rendererFixturePhase++;
            break;
        case 4:
            if(tab.RendererStopped || tab.ViewGeneration==_rendererFixtureOldGeneration || _rendererRecoveryPanel?.Visible==true || title!="Favorite fixture" || DisplayedAddress(tab)!=server.Address+"?tab=visited" ||
                !Kit.WKPageCanGoBack(tab.Page) || Kit.WKPageGetEstimatedProgress(tab.Page)<.98 || server.Requests<=_rendererFixtureRequests)break;
            using(var frame=tab.CaptureResizeFrame()){
                if(frame is null)break;
                var sample=frame.GetPixel(frame.Width/2,frame.Height/2);
                if(sample.ToArgb()==PageMatte.ToArgb() || sample.ToArgb()==Color.Black.ToArgb() || sample.ToArgb()==Color.Magenta.ToArgb())break;
            }
            FinishSmoke("PASS: Real renderer termination; immersive viewport and recovery controls remained usable through toolbar reveal, cancel, drag-out, and resnap; existing tabs and Start Page stayed usable; Reload repainted the original page and kept Back history.",0);
            break;
        }
    }

    private void CheckRecoveryTabSwitch(Tab tab)
    {
        AddTab(false);
        if(_rendererRecoveryPanel?.Visible==true || !_home.Visible)
            throw new InvalidOperationException("Recovery panel leaked into another tab.");
        SelectTab(tab);
        if(_rendererRecoveryPanel?.Visible!=true)
            throw new InvalidOperationException("Crashed tab did not recover its Reload control on selection.");
    }
}

internal sealed partial class Tab
{
    internal int ViewGeneration { get; private set; }
    private bool _fixtureTermination;
    private string? _lastExplicitAddress;
    private long _explicitCrossSiteStarted;
    private bool _hasRetriedStalledRequest;
    private string? _lastAddressShownByWebKit;
    internal string ReadAddressForShell()
    {
        var current = Kit.ReadAddressBarUrl(Page);
        if (Uri.TryCreate(current,UriKind.Absolute,out var parsed) && parsed.Scheme is "https" or "http")
            _lastAddressShownByWebKit=current;
        // A terminated page may have no native URL until its next load.
        // Use the previous confirmed address only while the recovery notice is visible.
        return current.Length==0 && RendererStopped ? _lastAddressShownByWebKit ?? _lastExplicitAddress ?? "" : current;
    }
    internal bool RendererStopped => _searchCompatibility?.TerminationReason is { } reason && (reason != 2 || _fixtureTermination);
    private void TrackExplicitNavigation(string address)
    {
        var before=Page == IntPtr.Zero ? "" : Kit.ReadAddressBarUrl(Page);
        _explicitCrossSiteStarted =
            Uri.TryCreate(before,UriKind.Absolute,out var old) && Uri.TryCreate(address,UriKind.Absolute,out var url) &&
            old.Scheme is "http" or "https" && url.Scheme is "http" or "https" &&
            !string.Equals(old.IdnHost,url.IdnHost,StringComparison.OrdinalIgnoreCase) ? Environment.TickCount64 : 0;
        _hasRetriedStalledRequest=false;
    }

    internal bool TryRetryStalledNavigation()
    {
        if (Page==IntPtr.Zero || _hasRetriedStalledRequest || _explicitCrossSiteStarted==0 ||
            Environment.TickCount64-_explicitCrossSiteStarted<6000 ||
            Kit.WKPageGetEstimatedProgress(Page)>0 || _lastExplicitAddress is not {} address ||
            !Uri.TryCreate(address,UriKind.Absolute,out var target) || target.UserInfo.Length!=0 ||
            !string.Equals(Kit.ReadAddressBarUrl(Page),address,StringComparison.Ordinal)) return false;
        ReplaceRendererView();
        Load(address);
        _hasRetriedStalledRequest=true;
        return true;
    }

    private void ResetRendererWatch(string address)
    {
        _searchCompatibility?.ResetFailure();
        _fixtureTermination=false;
        if (Uri.TryCreate(address,UriKind.Absolute,out var parsed) && parsed.Scheme is "https" or "http")
            _lastExplicitAddress=address;
        else _lastExplicitAddress=null;
    }
    internal void ExpectFixtureTermination()=>_fixtureTermination=true;
    internal void TerminateForRecoveryFixture()
    {
        _fixtureTermination=true;
        Kit.WKPageTerminate(Page);
    }
    internal bool RetryStoppedRenderer()
    {
        if (!RendererStopped || Page == IntPtr.Zero) return false;
        var address=ReadAddressForShell();
        if (!Uri.TryCreate(address, UriKind.Absolute, out var target) ||
            target.Scheme is not ("http" or "https") || target.UserInfo.Length != 0) return false;
        Load(address);
        return true;
    }

    internal void TryFreshCrossSiteView(string address)
    {
        if (Page == IntPtr.Zero || RendererStopped ||
            !Uri.TryCreate(ReadAddressForShell(), UriKind.Absolute, out var old) ||
            !Uri.TryCreate(address, UriKind.Absolute, out var target) ||
            old.Scheme is not ("http" or "https") || target.Scheme is not ("http" or "https") ||
            old.IdnHost == target.IdnHost) return;
        ReplaceRendererView();
    }

    private void ReplaceRendererView()
    {
        // A shell-side reload on the old page is not sufficient if its native
        // surface and other pages in the same process were lost. Replace only
        // this tab's view. Keep its existing ephemeral data store and history.
        var session=Kit.WKPageCopySessionState(Page,IntPtr.Zero,IntPtr.Zero);
        try {
            ReleaseView();
            _presented=null;
            _appearanceUrl="";
            CreateView();
            if(session != IntPtr.Zero) Kit.WKPageRestoreFromSessionStateWithoutNavigation(Page,session);
        } finally { Kit.Release(session); }
    }
}
