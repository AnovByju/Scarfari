internal sealed partial class Browser
{
    private const int IdleSleepSeconds=15*60;
    private const string ReadIdlePosition="""
        if (document.readyState!=='complete' || document.designMode==='on' ||
            document.querySelector('iframe,frame,object,embed,canvas,[contenteditable]:not([contenteditable=false]),input[type=file],input[type=password]') ||
            Array.from(document.querySelectorAll('video,audio')).some(m=>!m.paused && !m.ended) ||
            Array.from(document.querySelectorAll('input,textarea,option')).some(e=>
              e instanceof HTMLOptionElement ? e.selected!==e.defaultSelected :
              e.value!==e.defaultValue || e.checked!==e.defaultChecked)) return '';
        return Math.round(scrollX)+','+Math.round(scrollY);
        """;

    private void TrySleepIdlePage(long now)
    {
        if(!_preferences.JavaScriptEnabled)return;
        foreach(var tab in _items){
            if(tab.HiddenSecondsForMemory<IdleSleepSeconds || tab.NextSleepProbe>now || SleepAddress(tab) is not {} url)continue;
            tab.NextSleepProbe=now+60000;
            CaptureAndSleep(tab,url,true);
            break;
        }
    }

    private void CaptureAndSleep(Tab tab,string url,bool automatic)
    {
        long started=Environment.TickCount64;
        var page=tab.Page;
        int generation=tab.ViewGeneration;
        PageMediaPresentation.Cancel(tab.SleepProbe);
        tab.SleepProbe=PageMediaPresentation.Run(page,ReadIdlePosition,raw=>{
            tab.SleepProbe=0;
            if(Environment.TickCount64-started>4000 || tab.Page!=page || tab.ViewGeneration!=generation ||
               automatic && tab.HiddenSecondsForMemory<IdleSleepSeconds || SleepAddress(tab)!=url)return;
            var parts=raw.Split(',');
            if(parts.Length!=2 || !int.TryParse(parts[0],out int x) || !int.TryParse(parts[1],out int y) ||
                x is < -50000000 or > 50000000 || y is < 0 or > 50000000)return;
            if(SleepBackgroundTab(tab,url))tab.SleepPosition=(url,x,y);
        },128);
    }

    private string? SleepAddress(Tab tab)
    {
        if(_closing || _showOverview || _overviewClosing || tab==_active || !_items.Contains(tab) ||
           MediaOpen(tab) || tab.Page==0 || tab.RendererStopped || tab.ShowsSharedStart || tab.Host.Visible ||
           HasPrivateTab(tab) || tab==_websiteFullscreen ||
           tab.LoginOpener!=null || _items.Any(other=>other.LoginOpener==tab) ||
           _downloads?.BusyForTabSleep==true || tab.InitialLoadPending ||
           PageMemory.Media(tab.Page)!=0 || Kit.WKPageGetEstimatedProgress(tab.Page)<.999) return null;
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
        if(MessageBox.Show(this,$"Put {subject} to sleep?\n\nPages reload when selected. Scarfari will try to restore the scroll position. Page history and unsaved site state may be lost. Pages with active media or edited forms are skipped.",
            "Free tab memory",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        // A modal dialog pumps messages. Never unload a replacement page.
        foreach(var item in targets)
            if(item.Tab.ViewGeneration==item.Generation && SleepAddress(item.Tab)==item.Url)CaptureAndSleep(item.Tab,item.Url!,false);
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
    internal long NextSleepProbe;
    internal nint SleepProbe;
    internal (string Url,int X,int Y)? SleepPosition;
    private int _wakeGeneration;
    private long _wakeDeadline;

    internal void ResumeDeferredPage(string url)
    {
        var saved=SleepPosition;
        BeginVisitFromStart(url);
        if(saved is not {} position || position.Url!=url || (position.X==0 && position.Y==0))return;
        SleepPosition=saved;
        _wakeGeneration=ViewGeneration;
        _wakeDeadline=Environment.TickCount64+30000;
    }

    internal void RestoreSleepPosition()
    {
        if(SleepPosition is not {} pos || Page==0)return;
        if(_wakeGeneration!=ViewGeneration || Environment.TickCount64>_wakeDeadline){SleepPosition=null;return;}
        if(InitialLoadPending || Kit.WKPageGetEstimatedProgress(Page)<.999 || Kit.ReadUrl(Page)!=pos.Url)return;
        SleepPosition=null;
        var address=System.Text.Json.JsonSerializer.Serialize(pos.Url);
        PageMediaPresentation.RunDetached(Page,FormattableString.Invariant($$"""
            if (location.href!=={{address}} || scrollX || scrollY) return;
            const x={{pos.X}}, y={{pos.Y}}, stop=performance.now()+3000;
            let previous=0;
            const cancel=()=>{previous=NaN;};
            const inputs=['wheel','pointerdown','keydown','touchstart'];
            for(const e of inputs)addEventListener(e,cancel,{once:true,capture:true,passive:true});
            setTimeout(()=>{for(const e of inputs)removeEventListener(e,cancel,true);},3100);
            function restore() {
                if (location.href!=={{address}} || scrollY!==previous || performance.now()>stop) return;
                scrollTo({left:x,top:y,behavior:'instant'});
                previous=scrollY;
                if (Math.abs(scrollY-y)>1) setTimeout(restore,120);
            }
            restore();
            """));
    }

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
