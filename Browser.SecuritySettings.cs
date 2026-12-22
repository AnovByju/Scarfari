using System.Runtime.InteropServices;

internal static class HttpSecurityNavigation
{
    internal static bool IsHttp(Uri uri)=>uri.IsAbsoluteUri && uri.Scheme=="http" && uri.Host.Length!=0;
}

internal sealed partial class Browser
{
    private sealed class HttpNoticeState
    {
        internal bool PromptPending;
        internal Uri? ApprovedAction;
    }

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Tab,HttpNoticeState> _httpNoticeState=new();

    private void ApplySecuritySettings()
    {
        foreach(var tab in _items)tab.SetSecuritySettings(_preferences.JavaScriptEnabled);
    }

    private bool QueueHttpWarning(Tab tab,Uri uri,bool afterRequest,Action<bool> finish)
    {
        if(!_preferences.WarnOnHttp || !HttpSecurityNavigation.IsHttp(uri))return false;
        var state=_httpNoticeState.GetOrCreateValue(tab);
        if(afterRequest && state.ApprovedAction==uri) {
            state.ApprovedAction=null;
            return false;
        }
        if(!afterRequest)state.ApprovedAction=null;
        if(!IsHandleCreated || IsDisposed || _closing || state.PromptPending){
            finish(false);
            return true;
        }
        state.PromptPending=true;
        try {
            BeginInvoke((Action)(()=>{
                bool allow=false;
                try{
                    if(_closing || IsDisposed || !_items.Contains(tab))return;
                    allow=!_preferences.WarnOnHttp || ConfirmHttpPage(uri,afterRequest);
                    if(allow && !afterRequest)state.ApprovedAction=uri;
                }finally{
                    state.PromptPending=false;
                    finish(allow && !_closing && _items.Contains(tab));
                }
            }));
        }catch(InvalidOperationException){
            state.PromptPending=false;
            finish(false);
        }
        return true;
    }

    private bool ConfirmHttpPage(Uri uri,bool afterRequest)
    {
        bool high=SystemInformation.HighContrast;
        using var dialog=new Form{
            Text="Not Secure",ClientSize=new Size(450,157),StartPosition=FormStartPosition.CenterParent,
            Font=new Font("Segoe UI",10),BackColor=high?SystemColors.Window:_toolbar.Palette.Frame,
            ForeColor=high?SystemColors.WindowText:_toolbar.Palette.Ink
        };
        string host=uri.IsDefaultPort?uri.IdnHost:$"{uri.IdnHost}:{uri.Port}";
        var headline=new Label{Location=new Point(20,10),Size=new Size(406,24),Text="This website does not use HTTPS.",UseMnemonic=false};
        var detail=new Label{Location=new Point(20,40),Size=new Size(406,63),UseMnemonic=false,
            Text=afterRequest
                ?$"The page redirected to {host} over HTTP. The request was already sent, but the page has not opened."
                :$"Your connection to {host} would not be encrypted. Avoid entering passwords, payment details, or other sensitive information."};
        var more=new GlassSettingsButton{Text="Continue",DialogResult=DialogResult.OK,Location=new Point(222,111),Size=new Size(94,31)};
        var cancel=new GlassSettingsButton{Text="Go Back",Primary=true,DialogResult=DialogResult.Cancel,Location=new Point(324,111),Size=new Size(104,31)};
        dialog.Controls.AddRange([headline,detail,more,cancel]);
        dialog.AcceptButton=cancel;dialog.CancelButton=cancel;
        ScarfariDialog.Attach(dialog);
        return dialog.ShowDialog(this)==DialogResult.OK;
    }
}

internal sealed partial class Tab
{
    private bool _securityJavaScript=true;
    private nint _securityPreferences;
    private Func<Uri,bool,Action<bool>,bool>? _httpWarningReceiver;

    internal void SetSecuritySettings(bool javaScript,Func<Uri,bool,Action<bool>,bool>? receiver=null)
    {
        if(receiver is not null){_httpWarningReceiver=receiver;ConfigureSecurityNavigation();}
        if(_securityJavaScript==javaScript)return;
        _securityJavaScript=javaScript;
        if(_securityPreferences!=0)WKPreferencesSetJavaScriptEnabled(_securityPreferences,javaScript);
    }

    private void ConfigureSecurityPreferences(nint config)
    {
        ReleaseSecurityPreferences();
        var preferences=WKPageConfigurationGetPreferences(config);
        if(preferences==0)return;
        _securityPreferences=WKRetain(preferences);
        WKPreferencesSetJavaScriptEnabled(preferences,_securityJavaScript);
    }

    private void ConfigureSecurityNavigation()
    {
        _searchCompatibility?.SetHttpWarningReceiver(_httpWarningReceiver);
    }

    private void ReleaseSecurityPreferences()
    {
        Kit.Release(_securityPreferences);
        _securityPreferences=0;
    }

    [DllImport("WebKit2.dll")] private static extern nint WKPageConfigurationGetPreferences(nint configuration);
    [DllImport("WebKit2.dll")] private static extern nint WKRetain(nint value);
    [DllImport("WebKit2.dll")] private static extern void WKPreferencesSetJavaScriptEnabled(nint preferences,[MarshalAs(UnmanagedType.I1)] bool value);
}