internal sealed partial class Browser
{
    internal void RefreshSmartSearchBounds(SafariSearchPopup popup)=>popup.Reposition(SearchAnchor,ClientRectangle);
    private int _preloadCheckTicks;
    private bool _preloadChecked;
    private int VerifyPreloadFixture()
    {
        if(_preloadChecked)return 1;
        if(_preloadCheckTicks++==0){
            StartTopHitView("data:text/html,%3Ctitle%3EPreloadFixture%3C/title%3E%3Cscript%3Edocument.title%3D%27ScriptRan%27%3C/script%3E");
            return _topHitView==0?-1:0;
        }
        if(_topHitView==0 || _preloadCheckTicks>60)return -1;
        var page=Kit.WKViewGetPage(_topHitView);
        if(Kit.WKPageGetEstimatedProgress(page)<.99)return 0;
        var title=Kit.ConsumeString(Kit.WKPageCopyTitle(page));
        if(title.Length==0)return 0;
        _preloadChecked=title=="PreloadFixture";
        CloseTopHitView();
        return _preloadChecked && _topHitView==0?1:-1;
    }
    private CancellationTokenSource? _smartWork;
    private nint _topHitView;
    private string? _warmedTopHit;
    private long _lastTopHitWarm;

    private void CancelSmartWork(bool resetWarm=false)
    {
        var old=_smartWork;_smartWork=null;
        old?.Cancel();old?.Dispose();
        if(resetWarm)_warmedTopHit=null;
        CloseTopHitView();
    }

    private void CloseTopHitView()
    {
        var view=_topHitView;_topHitView=0;
        if(view==0)return;
        var page=Kit.WKViewGetPage(view);
        if(page!=0){Kit.WKPageStopLoading(page);Kit.WKPageClose(page);}
        var window=Kit.WKViewGetWindow(view);
        if(Kit.IsWindow(window))Kit.DestroyWindow(window);
        Kit.Release(view);
    }

    private void StartTopHitView(string target)
    {
        if(_context==0 || _store==0 || _closing || _area.IsDisposed)return;
        var config=Kit.WKPageConfigurationCreate();
        if(config==0)return;
        try{
            Kit.WKPageConfigurationSetContext(config,_context);
            Kit.WKPageConfigurationSetWebsiteDataStore(config,_store);
            Kit.ConfigureStableRendering(config);
            Kit.ConfigureSearchPreload(config);
            _topHitView=Kit.WKViewCreate(new Kit.Bounds{Right=12,Bottom=12},config,_area.Handle);
            if(_topHitView==0)return;
            Kit.ShowWindow(Kit.WKViewGetWindow(_topHitView),0);
            Kit.WKViewSetIsInWindow(_topHitView,false);
            var url=Kit.WKURLCreateWithUTF8CString(target);
            try{if(url!=0)Kit.WKPageLoadURL(Kit.WKViewGetPage(_topHitView),url);}
            finally{Kit.Release(url);}
        } catch(EntryPointNotFoundException){CloseTopHitView();}
        finally{Kit.Release(config);}
    }

    private void QueueSmartWork(string input,string engine,SafariSearchPopup.Item[] rows,bool priv,bool siteSearch)
    {
        CancelSmartWork();
        if(priv || siteSearch || _smoke!=null || _active is not {} tab)return;
        var query=input.Trim();
        var endpoint=_preferences.ProviderSearchSuggestions && Browser.ResolveInput(query,engine)==BrowserPreferences.Query(engine,query)
            ? SmartSearchFeatures.SuggestionAddress(engine,query,priv):null;
        var preload=_preferences.PreloadSearchTopHit?SmartSearchFeatures.PreloadTarget(rows,query,priv):null;
        if(preload==_warmedTopHit || Environment.TickCount64-_lastTopHitWarm<12000)preload=null;
        if(endpoint is null && preload is null)return;
        var pending=new CancellationTokenSource();_smartWork=pending;
        var token=pending.Token;
        bool StillCurrent()=>!token.IsCancellationRequested && !_closing && !IsDisposed && _active==tab &&
            !HasPrivateTab(tab) && _address.Focused && !_showOverview && _addressMenu?.Visible!=true && _address.Text.Trim()==query;
        if(endpoint!=null)_=CompleteSuggestions();
        if(preload!=null)_=Warm();
        async Task CompleteSuggestions(){
            try{
                await Task.Delay(275,token);
                if(!StillCurrent())return;
                var texts=await SmartSearchFeatures.SuggestAsync(endpoint!,query,token);
                if(texts.Length==0 || !StillCurrent() ||
                    !_preferences.ProviderSearchSuggestions || _preferences.SearchEngineFor(false)!=engine)return;
                var entries=texts.Select(t=>new SafariSearchPopup.Item(t,"",BrowserPreferences.Query(engine,t),true,engine+" Suggestions"));
                _suggestions.AppendSearchSuggestions(entries);
            }catch(OperationCanceledException){}
        }
        async Task Warm(){
            try{
                await Task.Delay(650,token);
                if(!StillCurrent() || !_preferences.PreloadSearchTopHit || ActiveVideo is not null || _toolbar.IsLoading)return;
                _warmedTopHit=preload;
                _lastTopHitWarm=Environment.TickCount64;
                StartTopHitView(preload!);
                await Task.Delay(3500,token);
                if(!token.IsCancellationRequested)CloseTopHitView();
            }catch(OperationCanceledException){}
        }
    }
}