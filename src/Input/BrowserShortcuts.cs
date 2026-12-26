using System.Text.Json;

internal sealed class ScarfariWindows : ApplicationContext
{
    private readonly List<Browser> _windows=[];
    private Browser? _testWindow;
    internal static ScarfariWindows? Active {get;private set;}
    private static string SessionPath => Path.Combine(Path.GetDirectoryName(BrowserPreferences.DefaultPath)!,"saved-windows.json");
    internal sealed record Session(string[] Tabs,int ActiveIndex);
    internal static void Run(Browser root,bool restore,bool fixture,InstalledBrowserActivation? activation=null)
    {
        using var context=new ScarfariWindows();
        Active=context;
        try{
            if(fixture)context._testWindow=root;
            bool offscreenVideo=fixture && Environment.GetEnvironmentVariable("SCARFARI_QA_OFFSCREEN_VIDEO")=="1";
            if(offscreenVideo) {
                root.StartPosition=FormStartPosition.Manual;
                root.ShowInTaskbar=false;
                var display=SystemInformation.VirtualScreen;
                root.SetBounds(display.Right+4096,display.Top,1120,700);
                root.Shown+=(_,_)=> {
                    // SW_SHOWNOACTIVATE restores the native visibility state without taking focus.
                    Kit.ShowWindow(root.Handle,4);
                };
            }
            var sessions=restore?TakeSession():[];
            root.InitialSavedSession=sessions.FirstOrDefault();
            context.Show(root);
            foreach(var entry in sessions.Skip(1))context.NewWindow(entry);
            var dispatch=SynchronizationContext.Current;
            activation?.Start(address=>{
                try{dispatch?.Post(_=>{
                    var target=context._windows.LastOrDefault(w=>!w.IsDisposed)??context.NewWindow();
                    if(address is null){target.Activate();return;}
                    target.OpenExternalBrowserAddress(address);
                },null);}catch(InvalidOperationException){}
            });
            Application.Run(context);
        } finally { Active=null; }
    }
    private void Show(Browser browser)
    {
        _windows.Add(browser);
        browser.FormClosed+=(_,_)=>{_windows.Remove(browser); if(_windows.Count==0 || browser==_testWindow)ExitThread();};
        browser.Show();
    }
    internal Browser NewWindow(Session? session=null)
    {
        var browser=new Browser(null) { InitialSavedSession=session,SuppressAppearanceReview=true };
        Show(browser);
        return browser;
    }
    internal void NewTabTransferWindow(Point cursor,Size size,Action<Browser> transfer,string? fixtureResult=null)
    {
        var area=Screen.FromPoint(cursor).WorkingArea;
        int width=Math.Min(area.Width,Math.Max(440,size.Width));
        int height=Math.Min(area.Height,Math.Max(320,size.Height));
        var browser=new Browser(fixtureResult) {OpenEmptyForTabTransfer=true,SuppressAppearanceReview=true,
            StartPosition=FormStartPosition.Manual,
            Bounds=new Rectangle(Math.Clamp(cursor.X-85,area.Left,area.Right-width),
                Math.Clamp(cursor.Y-26,area.Top,area.Bottom-height),width,height)};
        browser.Shown+=(_,_)=>transfer(browser);
        Show(browser);
    }
    internal void SaveAndQuit()
    {
        var data=_windows.Select(w=>w.BuildWindowSession()).Where(s=>s is not null).ToArray();
        var path=SessionPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string pending=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        File.WriteAllText(pending,JsonSerializer.Serialize(data));
        File.Move(pending,path,true);
        foreach(var browser in _windows.ToArray())browser.Close();
    }
    private static Session[] TakeSession()
    {
        var path=SessionPath;
        try{
            if(!File.Exists(path) || new FileInfo(path).Length>1_000_000)return [];
            var records=JsonSerializer.Deserialize<Session[]>(File.ReadAllText(path)) ?? [];
            File.Delete(path); // A saved quit is restored once, not after a normal close.
            return records.Where(s=>s is not null && s.Tabs is not null && s.Tabs.Length>0).Take(8).ToArray();
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException){return [];}
    }
}

internal sealed partial class Browser
{
    internal ScarfariWindows.Session? InitialSavedSession {get;set;}
    internal bool SuppressAppearanceReview {get;set;}
    internal void OpenExternalBrowserAddress(string address){if(IsDisposed)return;if(_items.Count>=20){ScarfariWindows.Active?.NewWindow()?.OpenExternalBrowserAddress(address);return;}AddTab(false,address);if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;Activate();}
    private readonly Dictionary<Tab,(nint Context,nint Store)> _privateTabs=[];
    private readonly List<string> _recentlyClosed=[];
    private readonly List<(string Title,string Address)> _shortcutHistory=[];
    private ContextMenuStrip? _shortcutHistoryMenu;
    private bool HasPrivateTab(Tab? tab)=>tab is not null && _privateTabs.ContainsKey(tab);
    private static string? SessionAddress(string value) => BrowserPreferences.ValidateHomepage(value);
    internal ScarfariWindows.Session? BuildWindowSession()
    {
        var tabs=_items.Where(t=>!HasPrivateTab(t) && t.LoginOpener is null).ToArray();
        if(tabs.Length==0)return null;
        int selected=Math.Max(0,Array.IndexOf(tabs,_active));
        return new(tabs.Select(t=>RestorableWebAddress.Filter(DisplayedAddress(t))??"").ToArray(),selected);
    }
    private bool RestoreSavedWindow()
    {
        if(InitialSavedSession is not {Tabs.Length:>0} saved)return false;
        InitialSavedSession=null;
        // A saved session holds URLs only. Restore the strip before starting
        // the selected page so background sites don't compete for startup.
        foreach(var address in saved.Tabs.Take(20))AddTab(false,RestorableWebAddress.Filter(address),deferRestore:true);
        if(_items.Count>0)SelectTab(_items[Math.Clamp(saved.ActiveIndex,0,_items.Count-1)]);
        return _items.Count>0;
    }
    private void RememberClosedTab(Tab tab)
    {
        if(HasPrivateTab(tab) || tab.LoginOpener is not null)return;
        var address=RestorableWebAddress.Filter(DisplayedAddress(tab));
        if(address is null && !tab.ShowsSharedStart)return;
        _recentlyClosed.Add(address??"");
        if(_recentlyClosed.Count>32)_recentlyClosed.RemoveAt(0);
        RefreshStartPageRecent();
    }
    private void RefreshStartPageRecent()
    {
        RefreshStartPageSections();
        _home.SetRecentPages(HasPrivateTab(_active)?[]:
            _recentlyClosed.AsEnumerable().Reverse().Take(3).Select(address=>
                Uri.TryCreate(address,UriKind.Absolute,out var uri)?uri.Host:"Start Page").ToArray());
    }
    private void ReopenClosedTab(int recentIndex=0)
    {
        if(recentIndex<0 || recentIndex>=_recentlyClosed.Count || _items.Count>=20)return;
        int index=_recentlyClosed.Count-1-recentIndex;
        var address=_recentlyClosed[index];
        _recentlyClosed.RemoveAt(index);
        RefreshStartPageRecent();
        if(_fullscreen)SetFullscreen(false);
        AddTab(false,SessionAddress(address));
    }
    private void CycleShortcutTab(int delta)
    {
        if(_items.Count<2)return;
        int index=Math.Max(0,_active is null?0:_items.IndexOf(_active));
        SelectTab(_items[(index+_items.Count+delta)%_items.Count]);
        FocusPage();
    }
    private void RememberShortcutHistory(Tab tab,string knownAddress)
    {
        var retained=RestorableWebAddress.Filter(knownAddress);
        RecordRecentSite(tab,retained??"");
        if(HasPrivateTab(tab) || tab.LoginOpener is not null || retained is not {} address)return;
        string title=tab.Label.Text;
        if(_shortcutHistory.Count>0 && _shortcutHistory[^1].Address==address){
            if (_shortcutHistory[^1].Title != title) _shortcutHistory[^1]=(title,address);
            return;
        }
        _shortcutHistory.Add((title,address));
        if(_shortcutHistory.Count>60)_shortcutHistory.RemoveAt(0);
    }
    private void ShowShortcutHistory()
    {
        if(_fullscreen)RevealFromFullscreenEdge();
        if(_shortcutHistoryMenu is {Visible:true}){_shortcutHistoryMenu.Close();return;}
        _suggestions.Dismiss();
        var menu=new ScarfariContextMenu(()=>_toolbar.Palette) { ShowImageMargin=false, AccessibleName="Browsing history" };
        _shortcutHistoryMenu=menu;
        foreach(var entry in _shortcutHistory.AsEnumerable().Reverse().DistinctBy(i=>i.Address).Take(15)){
            var label=string.IsNullOrWhiteSpace(entry.Title)?entry.Address:entry.Title;
            var item=new ToolStripMenuItem(label.Length>62?label[..59]+"…":label) { ToolTipText=entry.Address };
            item.Click+=(_,_)=>{if(!HasPrivateTab(_active) && _active is {} current)NavigateTab(current,entry.Address);};
            menu.Items.Add(item);
        }
        if(HasPrivateTab(_active) || menu.Items.Count==0){
            menu.Items.Clear();
            menu.Items.Add(new ToolStripMenuItem(HasPrivateTab(_active)?"History is hidden in private tabs":"No pages visited in this session"){Enabled=false});
        }
        menu.Closed+=(_,_)=>{if(_shortcutHistoryMenu==menu)_shortcutHistoryMenu=null;DisposeMenuAfterClose(menu);};
        menu.Show(_toolbar,new Point(_toolbar.Back.Left,_toolbar.Height));
    }
    private void AddShortcutBookmark()
    {
        if(_active is not {} tab || HasPrivateTab(tab) || SessionAddress(DisplayedAddress(tab)) is not {} address)return;
        _sidebar.AddBookmarkFromShortcut(new Sidechick.Entry(tab,tab.Label.Text,address,true));
        if(!_fullscreen && !_sidebarRequested)SetSidebar(true,animate:false);
    }
    private (nint Context,nint Store) CreatePrivateTabSession()
    {
        nint configuration=Kit.WKContextConfigurationCreate(),privateContext=0,privateStore=0;
        try{
            bool block=_adGuardConfigured && AdGuardBundle.Configure(configuration);
            privateContext=Kit.WKContextCreateWithConfiguration(configuration);
            if(block)AdGuardBundle.Attach(privateContext);
            privateStore=Kit.WKWebsiteDataStoreCreateNonPersistentDataStore();
            if(privateContext==0 || privateStore==0)throw new InvalidOperationException("Couldn't open a private tab.");
            PrivacySettings.SetTracking(privateStore,true);
            return (privateContext,privateStore);
        }catch{
            AdGuardBundle.Detach(privateContext);Kit.Release(privateStore);Kit.Release(privateContext);throw;
        }finally{ Kit.Release(configuration); }
    }
    private void ReleasePrivateTabSession(Tab tab)
    {
        if(_privateTabs.Remove(tab,out var session)){
            if(!_privateTabs.Values.Any(s=>s.Context==session.Context))AdGuardBundle.Detach(session.Context);
            Kit.Release(session.Store);Kit.Release(session.Context);
        }
    }
    private string StartTitle(Tab tab)=>HasPrivateTab(tab)?"Private Start Page":"Start Page";
    private void OpenPrivateFromShortcut()
    {
        if(_fullscreen)SetFullscreen(false);
        try{AddTab(true,privateTab:true);}
        catch(InvalidOperationException){ScarfariDialog.Notice(this,"Scarfari couldn't start a separate private browsing session.","Private tab");}
    }
    private bool QueueVideoShortcut(Keys key)
    {
        if(!IsHandleCreated || IsDisposed || !IsActiveVideoShortcut(key))return false;
        // WebView2 holds the renderer during KeyDown. Dispatch after it returns.
        BeginInvoke(()=>{if(!IsDisposed && ActiveVideo is not null)HandleBrowserKey(key);});
        return true;
    }
    private bool IsActiveVideoShortcut(Keys key)
    {
        int code=(int)(key&Keys.KeyCode),first=(int)Keys.D1;
        if(_preferences.NumberShortcuts && (key&Keys.Modifiers)==Keys.Control &&
            code>=first && code<first+9 && code-first<_items.Count)return true;
        return key is (Keys.Control|Keys.N) or (Keys.Control|Keys.Shift|Keys.N) or
            (Keys.Control|Keys.Shift|Keys.Q) or (Keys.Control|Keys.Shift|Keys.T) or
            (Keys.Control|Keys.Tab) or (Keys.Control|Keys.Shift|Keys.Tab) or
            (Keys.Control|Keys.Shift|Keys.OemPipe) or (Keys.Control|Keys.Shift|Keys.O) or
            (Keys.Control|Keys.Shift|Keys.B) or (Keys.Control|Keys.H) or (Keys.Control|Keys.D) or
            (Keys.Control|Keys.F) or (Keys.Alt|Keys.R) or (Keys.Alt|Keys.Shift|Keys.T) or
            (Keys.Control|Keys.T) or (Keys.Control|Keys.W) or (Keys.Control|Keys.L) or (Keys.Control|Keys.R) or
            (Keys.Alt|Keys.Left) or (Keys.Alt|Keys.Right) or (Keys.Control|Keys.Oemcomma) or
            (Keys.Control|Keys.Shift|Keys.Oemcomma) or Keys.F11 ||
            (key==Keys.Escape && (_fullscreen || _showOverview || PageFindOpen));
    }

    private bool CheckShortcutRouting()
    {
        if(!RestorableWebAddress.Check() || _items.Count!=1 || _active is not {} first)return false;
        if(!HandleBrowserKey(Keys.Control|Keys.T) || _items.Count!=2 || _active==first)return false;
        var second=_active;
        if(!HandleBrowserKey(Keys.Control|Keys.Tab) || _active!=first)return false;
        if(!HandleBrowserKey(Keys.Control|Keys.Shift|Keys.Tab) || _active!=second)return false;
        if(HandleBrowserKey(Keys.Control|Keys.D9) || !HandleBrowserKey(Keys.Control|Keys.D1) || _active!=first)return false;
        if(!HandleBrowserKey(Keys.Control|Keys.Shift|Keys.N) || _active is not {} secret ||
            !_privateTabs.TryGetValue(secret,out var memory) || memory.Context==_context || memory.Store==_store ||
            BuildWindowSession()?.Tabs.Length!=2)return false;
        var before=_recentlyClosed.Count;
        CloseTab(secret);
        if(_privateTabs.Count!=0 || _recentlyClosed.Count!=before || _items.Count!=2 || _active is null)return false;
        var former=_active;
        // A fixture using WebKit's own about-page label is still a normal tab.
        RememberClosedTabForFixture();
        if(!HandleBrowserKey(Keys.Control|Keys.Shift|Keys.T) || _items.Count!=3 || _active==former)return false;
        foreach(var extra in _items.Where(t=>t!=first).ToArray())CloseTab(extra);
        SelectTab(first);
        return _items.Count==1;
    }
    private void RememberClosedTabForFixture()=>_recentlyClosed.Add("");

    private bool HandleMeridianShortcut(Keys key)
    {
        switch(key){
            case Keys.Control|Keys.N:
                if(_smoke is null)ScarfariWindows.Active?.NewWindow();
                return true;
            case Keys.Control|Keys.Shift|Keys.N: OpenPrivateFromShortcut(); return true;
            case Keys.Control|Keys.Shift|Keys.Q:
                if(_smoke is null)try{ScarfariWindows.Active?.SaveAndQuit();}
                catch(Exception e) when(e is IOException or UnauthorizedAccessException){
                    ScarfariDialog.Notice(this,"Scarfari couldn't save this session. Your windows are still open.","Save session");
                }
                return true;
            case Keys.Control|Keys.Shift|Keys.T: ReopenClosedTab(); return true;
            case Keys.Control|Keys.Tab: CycleShortcutTab(1); return true;
            case Keys.Control|Keys.Shift|Keys.Tab: CycleShortcutTab(-1); return true;
            case Keys.Control|Keys.Shift|Keys.OemPipe: ToggleOverview(); return true;
            case Keys.Control|Keys.H: ShowShortcutHistory(); return true;
            case Keys.Control|Keys.D: AddShortcutBookmark(); return true;
            case Keys.Alt|Keys.R: if(PageFindOpen)ClosePageFind();ToggleReaderView();return true;
            case Keys.Alt|Keys.Shift|Keys.T: OpenToolbarCustomization(); return true;
            default:return false;
        }
    }
}
