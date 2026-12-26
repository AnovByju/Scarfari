using System.Diagnostics;
using System.Runtime.InteropServices;

internal static class PageMemory
{
    private const string Dll="WebKit2.dll";
    internal readonly record struct Sample(int Pid,double PrivateMiB,double ResidentMiB,double CommitMiB);
    [DllImport(Dll)] private static extern int WKPageGetProcessIdentifier(nint page);
    [DllImport(Dll)] private static extern uint WKPageGetMediaState(nint page);
    [DllImport(Dll)] [return:MarshalAs(UnmanagedType.I1)] private static extern bool WKWinScarfariReleasePageMemory(nint page);
    [DllImport("psapi.dll")] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool GetProcessMemoryInfo(nint process,[Out] long[] data,int size);
    [StructLayout(LayoutKind.Sequential)] private struct LastInput {internal uint Size,Time;}
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool GetLastInputInfo(ref LastInput info);
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    internal static bool IsIdle(uint ms)
    {
        var data=new LastInput{Size=8};
        return GetLastInputInfo(ref data) && unchecked((uint)Environment.TickCount-data.Time)>=ms;
    }
    internal static uint Media(nint page)=>page==0?uint.MaxValue:WKPageGetMediaState(page);
    internal static Sample? Read(nint page)
    {
        if(page==0)return null;
        try {
            int pid=WKPageGetProcessIdentifier(page);
            if(pid<=0)return null;
            using var process=Process.GetProcessById(pid);
            if(process.ProcessName!="WebKitWebProcess")return null;
            string? binary=process.MainModule?.FileName;
            if(binary is null || !string.Equals(Path.GetDirectoryName(binary),AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar),StringComparison.OrdinalIgnoreCase))return null;
            var data=new long[12];
            if(!GetProcessMemoryInfo(process.Handle,data,96))return null;
            return new Sample(pid,data[10]/1048576d,data[2]/1048576d,data[9]/1048576d);
        }catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or EntryPointNotFoundException){return null;}
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] private static extern nint GetModuleHandle(string name);
    internal static bool Enabled
    {
        get {
            if (Environment.GetEnvironmentVariable("SCARFARI_PAGE_MEMORY_DISABLE")=="1") return false;
            nint module=GetModuleHandle(Dll);
            return module!=0 && NativeLibrary.TryGetExport(module,"WKWinScarfariReleasePageMemory",out _);
        }
    }
    internal static bool Reclaim(nint page)
    {
        if(page==0)return false;
        try{return WKWinScarfariReleasePageMemory(page);}
        catch(EntryPointNotFoundException){return false;}
    }
}

internal sealed partial class Browser
{
    private readonly Dictionary<int,long> _pageMemoryLast=new();
    private long _pageMemoryNext;
    private bool PageMemoryLab=>Environment.GetEnvironmentVariable("SCARFARI_PAGE_MEMORY_TEST")=="1";
    private long _residentDue,_residentDeadline;
    private int _residentStep,_residentPid;
    private string _residentAddress="";
    private long _residentGeneration;
    private readonly List<string> _residentLog=[];
    private void MaybeReclaimPages()
    {
        // No page is unloaded, and media sessions, input,
        // downloads, login windows and private pages are never disturbed.
        if(Program.IsAutomatedFixture || _smoke is not null || _closing || _showOverview || _overviewClosing || _sidebarMotion.Enabled ||
            _inNativeSizeMove || _downloads?.BusyForTabSleep==true)return;
        long now=Environment.TickCount64;
        if(now<_pageMemoryNext)return;
        _pageMemoryNext=now+10000;
        if(!PageMemory.Enabled || Application.OpenForms.OfType<Browser>().Count()!=1)return;
        var groups=_items.Where(t=>t.Page!=0 && !t.RendererStopped && !t.ShowsSharedStart)
            .Select(t=>(Tab:t,Sample:PageMemory.Read(t.Page))).Where(x=>x.Sample.HasValue)
            .GroupBy(x=>x.Sample!.Value.Pid).ToArray();
        var active=groups.SelectMany(g=>g).FirstOrDefault(x=>x.Tab==_active);
        if(PageMemoryLab && active.Sample is {} measured)Text=$"Scarfari | Webpage Memory Test | Active renderer {measured.PrivateMiB:F0} MiB private RAM";
        foreach(var old in _pageMemoryLast.Keys.Where(id=>!groups.Any(g=>g.Key==id)).ToArray())_pageMemoryLast.Remove(old);
        foreach(var group in groups){
            var entry=group.First();
            var sample=entry.Sample!.Value;
            if(sample.PrivateMiB<=100 || _pageMemoryLast.TryGetValue(sample.Pid,out long prior)&&now-prior<60000)continue;
            if(group.Any(x=>HasPrivateTab(x.Tab)||x.Tab.LoginOpener!=null||_items.Any(other=>other.LoginOpener==x.Tab)||x.Tab.InitialLoadPending||_videoViews.ContainsKey(x.Tab)||
                x.Tab==_websiteFullscreen||PageMemory.Media(x.Tab.Page)!=0||Kit.WKPageGetEstimatedProgress(x.Tab.Page)<.999))continue;
            bool foreground=group.Any(x=>x.Tab==_active);
            if(foreground&&PageMemory.GetForegroundWindow()==Handle&&!PageMemory.IsIdle(20000))continue;
            if(!foreground&&group.Any(x=>x.Tab.HiddenSecondsForMemory<20))continue;
            if(PageMemory.Reclaim(entry.Tab.Page))_pageMemoryLast[sample.Pid]=now;
            // At most one renderer per tick: avoid concurrent collections.
            break;
        }
    }
    private bool CanReclaimPageNow(Tab tab)
    {
        if(!PageMemory.Enabled || Program.IsAutomatedFixture || Application.OpenForms.OfType<Browser>().Count()!=1 || _smoke is not null || _closing || _showOverview || _overviewClosing || _sidebarMotion.Enabled || _inNativeSizeMove || !_items.Contains(tab) || tab.Page==0 || tab.RendererStopped || tab.ShowsSharedStart ||
            HasPrivateTab(tab)||tab.LoginOpener!=null||_items.Any(other=>other.LoginOpener==tab)||tab.InitialLoadPending||Kit.WKPageGetEstimatedProgress(tab.Page)<.999||_videoViews.ContainsKey(tab)||tab==_websiteFullscreen||
            _downloads?.BusyForTabSleep==true || PageMemory.Media(tab.Page)!=0)return false;
        if(PageMemory.Read(tab.Page) is not {} sample)return false;
        return !_items.Any(t=>t!=tab && t.Page!=0 && PageMemory.Read(t.Page)?.Pid==sample.Pid &&
            (HasPrivateTab(t)||t.LoginOpener!=null||_items.Any(other=>other.LoginOpener==t)||t.InitialLoadPending||Kit.WKPageGetEstimatedProgress(t.Page)<.999||_videoViews.ContainsKey(t)||t==_websiteFullscreen||PageMemory.Media(t.Page)!=0));
    }
    private void ReclaimPageNow(Tab tab)
    {
        if(!CanReclaimPageNow(tab)||PageMemory.Read(tab.Page) is not {} sample)return;
        if(PageMemory.Reclaim(tab.Page)){
            _pageMemoryLast[sample.Pid]=Environment.TickCount64;
            _pageMemoryNext=Environment.TickCount64+4000;
            if(PageMemoryLab)Text=$"Scarfari | Webpage Memory Test | Reclaiming {sample.PrivateMiB:F0} MiB renderer";
        }
    }
    private void CheckResidentMemory(BlankTabCheck blank,Tab tab)
    {
        long now=Environment.TickCount64;
        bool control=Environment.GetEnvironmentVariable("SCARFARI_QA_RESIDENT_CONTROL")=="1";
        bool publicPage=Environment.GetEnvironmentVariable("SCARFARI_QA_RESIDENT_TARGET")=="youtube";
        void Finish(string message,int code)=>FinishSmoke(string.Join(Environment.NewLine,_residentLog.Append(message)),code);
        void Report(string phase,PageMemory.Sample value)=>_residentLog.Add($"{phase}: pid={value.Pid}, privateResident={value.PrivateMiB:F2} MiB totalResident={value.ResidentMiB:F2} MiB privateCommit={value.CommitMiB:F2} MiB");
        if(_residentDeadline==0)_residentDeadline=now+95000;
        if(now>_residentDeadline){Finish($"FAIL fixture timed out at {_residentStep}",1);return;}
        if(now<_residentDue)return;
        if(_residentStep==0){
            if(publicPage){NavigateTab(tab,"https://www.youtube.com/results?search_query=video+editing");_residentStep=1;return;}
            NavigateTab(tab,blank.Address);
            _residentStep=10;return;
        }
        if(_residentStep==10){
            if(tab.Page==0||Kit.WKPageGetEstimatedProgress(tab.Page)<.95)return;
            {
                // Allocate and touch 128 MiB, remove all references, and retain
                // a visible marker. The control uses identical page code.
                tab.LoadHtml("""
                    <!doctype html><title>Resident allocation test</title>
                    <body style="background:white;color:black;min-height:2600px"><h1>Live memory fixture</h1><input id="draft"><script>
                    (()=>{let a=[];for(let i=0;i<8;i++){let b=new Uint8Array(16*1024*1024);b.fill(17+i);a.push(b)}
                    window.__residentFixture=a;window.__liveState={value:123456};document.querySelector('#draft').value='unsaved draft';scrollTo(0,500);setTimeout(()=>{window.__residentFixture=null;setInterval(()=>{document.title=window.__liveState.value===123456&&document.querySelector('#draft').value==='unsaved draft'&&scrollY===500?'Resident fixture ready':'Resident fixture state changed'},100)},1200)})();
                    </script></body>
                    """);
            }
            _residentStep=1;return;
        }
        if(tab.RendererStopped){Finish("FAIL renderer stopped",1);return;}
        if(tab.Page==0 || PageMemory.Read(tab.Page) is not {} measured)return;
        string title=Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page));
        if(_residentStep==1){
            if(publicPage){
                if(!Kit.ReadUrl(tab.Page).StartsWith("https://www.youtube.com/results",StringComparison.OrdinalIgnoreCase)||title.Length==0||Kit.WKPageGetEstimatedProgress(tab.Page)<.95)return;
            }else if(title!="Resident fixture ready")return;
            _residentDue=now+(publicPage?12000:1500);
            _residentStep=2;return;
        }
        if(_residentStep==2){
            if(!PageMemory.Enabled || tab.Strip.ContextMenuStrip?.Items.OfType<ToolStripMenuItem>().Any(i=>i.Text=="Reclaim Unused Page Memory")!=true ||
                CanReclaimPageNow(tab)){Finish("FAIL reclaim menu or automated fixture guard",1);return;}
            Report("Before",measured);
            _residentPid=measured.Pid;_residentGeneration=tab.ViewGeneration;_residentAddress=Kit.ReadUrl(tab.Page);
            if(!control && !PageMemory.Reclaim(tab.Page)){Finish("FAIL native reclaim unavailable",1);return;}
            _residentStep=3;_residentDue=now+4000;return;
        }
        if(measured.Pid!=_residentPid||tab.ViewGeneration!=_residentGeneration||Kit.ReadUrl(tab.Page)!=_residentAddress){Finish("FAIL page identity changed",1);return;}
        if(_residentStep==3){Report("After 4s",measured);_residentStep=4;_residentDue=now+10000;return;}
        if(!publicPage && title!="Resident fixture ready"){Finish("FAIL form, scroll or JS state changed",1);return;}
        Report("After 14s",measured);
        Finish("PASS original page and renderer preserved; memory sample completed.",0);
    }
}
internal sealed partial class Tab
{
    internal double HiddenSecondsForMemory=>_presented!=false?0:(DateTime.UtcNow-_hiddenAt).TotalSeconds;
}
