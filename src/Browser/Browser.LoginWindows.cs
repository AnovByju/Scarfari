using System.Runtime.InteropServices;

internal sealed partial class Browser
{
    internal nint CreateLoginTab(Tab opener,nint configuration,bool background=false)
    {
        if (_closing || IsDisposed || Disposing || _active!=opener || DisplayedTab!=opener ||
            opener.RendererStopped || opener.Host.IsDisposed || !opener.Host.Visible || _items.Count>=20)
            return 0;

        bool isPrivate=_privateTabs.TryGetValue(opener,out var session);
        if(!isPrivate)session=(_context,_store);
        if(!LoginWindowClient.UsesSession(configuration,session.Context,session.Store))
            return 0;

        // Use the exact configuration WebKit prepared. The controller, session, opener,
        // sandbox flags and referrer policy must not be replaced with shell defaults.
        var content=new Panel {Dock=DockStyle.Fill,BackColor=PageMatte,Visible=false};
        Tab? tab=null;
        SafariTabStrip.TabItem? strip=null;
        try {
            _area.Controls.Add(content);
            tab=new Tab(content,session.Context,session.Store,
                ()=>_batchingViewport || WindowState==FormWindowState.Minimized,
                nativeSearchAgent:true,preferredDark:!ThemeCrossfade.SettingsLight(CurrentLook.Theme),
                popupConfiguration:configuration);
            var child=tab;
            if(tab.Page==0)throw new InvalidOperationException("WebKit did not create an auxiliary page.");
            tab.LoginOpener=background ? null : opener;
            tab.SetSecuritySettings(_preferences.JavaScriptEnabled,
                (uri,afterRequest,finish)=>QueueHttpWarning(child,uri,afterRequest,finish));
            tab.SetWebsiteFullscreenReceiver(enabled=>WebsiteFullscreenChanged(child,enabled));
            if(isPrivate) {
                // The opener may close first. Hold independent refs so the child remains
                // private for its whole lifetime, without widening its storage scope.
                LoginWindowClient.Retain(session.Context);
                LoginWindowClient.Retain(session.Store);
                try { _privateTabs.Add(tab,session); }
                catch { Kit.Release(session.Context);Kit.Release(session.Store);throw; }
            }
            _items.Add(tab);
            strip=_tabs.CreateTab(isPrivate?"Private New Tab":"New Tab",()=>SelectTab(child),()=>CloseTab(child));
            tab.Label=strip.Label;
            tab.Strip=strip;
            AssignTabContextMenu(tab);
            _tabs.Controls.Add(strip);
            _tabs.Visible=(!_fullscreen || _fullscreenChromeVisible) && !_showOverview && ShowTabStrip;
            if(background) {
                if(_sidebar.Visible)RefreshSidebar();
                _tabs.EnsureSelectionVisible();
            } else BeginInvoke((Action)(()=>{
                if(!_closing && !IsDisposed && _active==opener && _items.Contains(child) && !child.RendererStopped) {
                    SelectTab(child);
                    if(_smoke is null)FocusPage();
                }
            }));
            // The C API adopts one reference returned by the callback. The view keeps
            // its own reference; the JS caller handles the original request or blank page.
            return LoginWindowClient.Retain(tab.Page);
        } catch(Exception) {
            if(tab is not null) {
                _items.Remove(tab);
                tab.Dispose();
                ReleasePrivateTabSession(tab);
            } else content.Dispose();
            strip?.Dispose();
            return 0;
        }
    }

    internal void CloseLoginTab(Tab tab,nint page)
    {
        if(_closing || IsDisposed || !IsHandleCreated || tab.LoginOpener is not { } opener)return;
        // WebKit is still dispatching the callback on this page.
        BeginInvoke((Action)(()=>{
            if(_closing || IsDisposed || tab.Page!=page || !_items.Contains(tab))return;
            bool current=tab==_active;
            CloseTab(tab);
            if(current && _items.Contains(opener)) {
                SelectTab(opener);
                if(_smoke is null)FocusPage();
            }
        }));
    }
}

internal sealed partial class Tab
{
    private LoginWindowClient? _loginWindowClient;
    internal Tab? LoginOpener { get; set; }
    private void AttachLoginWindows()
    {
        if(Page!=0 && Host.FindForm() is Browser browser)
            _loginWindowClient=LoginWindowClient.Attach(Page,this,browser);
    }
    private void DetachLoginWindows()
    {
        _loginWindowClient?.Dispose();
        _loginWindowClient=null;
    }

    // The opener supplies current preferences; track them for future settings edits
    // without resetting any inherited setting during initial view creation.
    private void TrackLoginSecurityPreferences(nint configuration)
    {
        _securityPreferences=LoginWindowClient.RetainPreferences(configuration,out _securityJavaScript);
    }
}

internal sealed class LoginWindowClient : IDisposable
{
    private const string Dll="WebKit2.dll";
    private readonly nint _page;
    private readonly Tab _tab;
    private readonly Browser _browser;
    private GCHandle _self;

    private LoginWindowClient(nint page,Tab tab,Browser browser)
    {
        _page=page;_tab=tab;_browser=browser;
    }

    // WebKit 330941@main WKPageUIClientV6. The nullable native callback fields
    // between the base callbacks and V6 createNewPage are left zero.
    [StructLayout(LayoutKind.Sequential)]
    private struct Client
    {
        internal int Version;
        internal nint Context,LegacyCreate,Show,Close;
        [MarshalAs(UnmanagedType.ByValArray,SizeConst=54)] internal nint[] Unused;
        internal nint Create,Alert,Confirm,Prompt,UnusedV6;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nint CreateCallback(nint page,nint configuration,nint action,nint features,nint context);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void CloseCallback(nint page,nint context);

    private static LoginWindowClient ClientFrom(nint context)=>(LoginWindowClient)GCHandle.FromIntPtr(context).Target!;
    private static readonly CreateCallback Create=(page,configuration,action,_,context)=>{
        try {
            var state=ClientFrom(context);
            if(state._page!=page || state._tab.Page!=page || configuration==0 ||
                action==0 || !WKNavigationActionHasUnconsumedUserGesture(action) ||
                !CanOpenRequest(action))return 0;
            bool middle=state._tab.ClaimMiddleWebLink(RequestAddress(action),out bool duplicate);
            if(middle && duplicate)return 0;
            return state._browser.CreateLoginTab(state._tab,configuration,background:middle);
        } catch(Exception) { return 0; }
    };

    private static readonly CloseCallback Close=(page,context)=>{
        try {
            var state=ClientFrom(context);
            if(state._page==page)state._browser.CloseLoginTab(state._tab,page);
        } catch(Exception) { }
    };

    internal static LoginWindowClient Attach(nint page,Tab tab,Browser browser)
    {
        var state=new LoginWindowClient(page,tab,browser);
        state._self=GCHandle.Alloc(state);
        var client=new Client {
            Version=6,Context=GCHandle.ToIntPtr(state._self),Unused=new nint[54],
            Create=Marshal.GetFunctionPointerForDelegate(Create),
            Close=Marshal.GetFunctionPointerForDelegate(Close)
        };
        try { WKPageSetPageUIClient(page,ref client); }
        catch { state._self.Free();throw; }
        return state;
    }

    internal static bool UsesSession(nint config,nint context,nint store)=>
        config!=0 && context!=0 && store!=0 && WKPageConfigurationGetContext(config)==context &&
        WKPageConfigurationGetWebsiteDataStore(config)==store;

    internal static nint Retain(nint value)=>value==0?0:WKRetain(value);
    internal static nint RetainPreferences(nint configuration,out bool javaScript)
    {
        var preferences=WKPageConfigurationGetPreferences(configuration);
        javaScript=preferences!=0 && WKPreferencesGetJavaScriptEnabled(preferences);
        return Retain(preferences);
    }

    private static bool CanOpenRequest(nint action)
    {
        var address=RequestAddress(action);
        // Empty auxiliary destinations are required for user-triggered sign-ins.
        return address is "" or "about:blank" || WebLinkHit.SafeAddress(address,out _);
    }

    private static string RequestAddress(nint action)
    {
        nint request=0,url=0;
        try {
            request=WKNavigationActionCopyRequest(action);
            if(request==0)return "invalid";
            url=WKURLRequestCopyURL(request);
            return url==0?"":Kit.ConsumeString(Kit.WKURLCopyString(url));
        } finally {Kit.Release(url);Kit.Release(request);}
    }

    public void Dispose()
    {
        if(!_self.IsAllocated)return;
        Clear(_page,0);
        _self.Free();
    }

    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]
    private static extern void WKPageSetPageUIClient(nint page,ref Client client);
    [DllImport(Dll,EntryPoint="WKPageSetPageUIClient",CallingConvention=CallingConvention.Cdecl)]
    private static extern void Clear(nint page,nint client);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]
    [return:MarshalAs(UnmanagedType.I1)]
    private static extern bool WKNavigationActionHasUnconsumedUserGesture(nint action);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]
    private static extern nint WKNavigationActionCopyRequest(nint action);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]
    private static extern nint WKURLRequestCopyURL(nint request);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]
    private static extern nint WKPageConfigurationGetContext(nint configuration);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]
    private static extern nint WKPageConfigurationGetWebsiteDataStore(nint configuration);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]
    private static extern nint WKPageConfigurationGetPreferences(nint configuration);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]
    [return:MarshalAs(UnmanagedType.I1)]
    private static extern bool WKPreferencesGetJavaScriptEnabled(nint preferences);
    [DllImport(Dll,CallingConvention=CallingConvention.Cdecl)]
    private static extern nint WKRetain(nint value);
}
