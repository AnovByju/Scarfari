internal sealed partial class Browser
{
    private readonly bool _previewSessionCheck;
    private PreviewSiteSession? _previewSiteSession;
    private bool _sessionCheckStarted;
    private long _sessionCheckDue=Environment.TickCount64+18000;
    private long _sessionCheckSuccessAt;

    private void CheckPreviewSiteSession()
    {
        var mode=Environment.GetEnvironmentVariable("SCARFARI_QA_PROFILE_MODE");
        if (mode is not ("write" or "read" or "private") ||
            !int.TryParse(Environment.GetEnvironmentVariable("SCARFARI_QA_PROFILE_PORT"),out var port) ||
            port is <1024 or >65535) {
            FinishSmoke("FAIL: Invalid profile fixture input.",1);
            return;
        }
        if (!_sessionCheckStarted) {
            _sessionCheckStarted=true;
            if (mode=="read") {
                var alias=PreviewSiteSession.Open(true,true,out var secondWindow);
                using(secondWindow) if(alias!=_store || secondWindow is null) {
                    FinishSmoke("FAIL: a second window could not share the same profile.",1);
                    return;
                }
            }
            AddTab(false,$"http://127.0.0.1:{port}/{mode}",privateTab:mode=="private");
            return;
        }
        var current=_active;
        string title=current?.Page is nint p && p!=0 ? Kit.ConsumeString(Kit.WKPageCopyTitle(p)) : "";
        if (title=="scarfari-profile-pass") {
            if(_sessionCheckSuccessAt==0)_sessionCheckSuccessAt=Environment.TickCount64;
            if (Environment.TickCount64-_sessionCheckSuccessAt>(mode=="write"?1300:100))
                FinishSmoke($"PASS: Loopback browser profile fixture: {mode}.",0);
        } else if (Environment.TickCount64>_sessionCheckDue) {
            FinishSmoke("FAIL: Synthetic website profile state did not match. "+title,1);
        }
    }
}
