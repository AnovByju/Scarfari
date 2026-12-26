using System.Runtime.CompilerServices;

internal sealed partial class Browser
{
    private sealed class WebsiteRuleState
    {
        internal int ViewGeneration=-1;
        internal string ZoomHost="";
        internal int Zoom=-1;
        internal string ReaderAddress="";
        internal string ReaderAttempt="";
        internal bool LastReaderEnabled;
    }
    private readonly ConditionalWeakTable<Tab,WebsiteRuleState> _websiteRuleState=new();

    private void ApplyActiveWebsiteRules()
    {
        if(_closing || _showOverview || _smoke is not null || _active is not {} tab || !CanZoom(tab))return;
        string value=Kit.ReadUrl(tab.Page);
        if(!TryReaderAddress(value,out var address) || WebsiteSettings.HostKey(value) is not {} host)return;
        var rules=_preferences.WebsiteRules??new();
        bool priv=HasPrivateTab(tab);
        var state=_websiteRuleState.GetValue(tab,static _=>new WebsiteRuleState());
        if(state.ViewGeneration!=tab.ViewGeneration){
            state.ViewGeneration=tab.ViewGeneration;state.Zoom=-1;state.ReaderAddress="";state.ReaderAttempt="";
        }
        int zoom=rules.ZoomFor(host,priv);
        // Apply when a site/default changes, not on every timer tick. Manual zoom
        // stays in effect until switching host, changing its rule, or replacing the native view.
        if(zoom!=state.Zoom || state.ZoomHost!=host){
            state.Zoom=zoom;state.ZoomHost=host;
            if(PagePercent(tab)!=zoom)WKPageSetPageZoomFactor(tab.Page,zoom/100d);
        }

        bool enabled=rules.ReaderFor(host,priv);
        var key=address.GetComponents(UriComponents.HttpRequestUrl,UriFormat.UriEscaped);
        if(key!=state.ReaderAddress || enabled!=state.LastReaderEnabled){
            state.ReaderAddress=key;state.LastReaderEnabled=enabled;state.ReaderAttempt="";
        }
        if(Form.ActiveForm!=this || !enabled || ReaderViewIsOpen || _readerRequest!=0 || key==state.ReaderAttempt ||
            _settingsWindow is {Visible:true,ContainsFocus:true} || _toolbar.IsLoading ||
            Kit.WKPageGetEstimatedProgress(tab.Page)<.995)return;
        state.ReaderAttempt=key;
        int serial=_readerSerial;
        var page=tab.Page;
        try {
            _readerRequest=ReaderExtraction.Start(page,raw=>{
                if(IsDisposed || !IsHandleCreated || _closing)return;
                BeginInvoke((Action)(()=>{
                    if(IsDisposed || _closing || serial!=_readerSerial)return;
                    _readerRequest=0;
                    if(_showOverview || ReaderViewIsOpen || !ReferenceEquals(_active,tab) || tab.Page!=page ||
                        (_preferences.WebsiteRules?.ReaderFor(host,HasPrivateTab(tab))!=true) ||
                        !TryReaderAddress(Kit.ReadUrl(page),out var current) ||
                        current.GetComponents(UriComponents.HttpRequestUrl,UriFormat.UriEscaped)!=key)return;
                    if(ReaderExtraction.Parse(raw,address) is {} article)OpenReaderView(tab,address,article);
                }));
            });
            ExpireReaderRequest(_readerRequest,serial);
        }catch(EntryPointNotFoundException){}
    }
}