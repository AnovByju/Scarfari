internal sealed partial class Browser
{
    private void ApplyPrivacyTracking()=>PrivacySettings.SetTracking(_store,_preferences.PreventCrossSiteTracking);
    private bool PrivacyTrackingApplied()=>PrivacySettings.SetTracking(_store,_preferences.PreventCrossSiteTracking);

    private async Task ClearPrivacyWebsiteDataAsync(PrivacyDataKinds selected)
    {
        if(_closing || IsDisposed || selected==PrivacyDataKinds.None || _store==0)
            throw new InvalidOperationException("The current Scarfari website data store is not available.");
        // This is explicitly scoped to the regular profile (never a private tab).
        // Cached suggestions may hold a hidden WebKit view, so stop it before removal.
        CancelSmartWork(resetWarm:true);
        // Existing pages can write storage again after WebKit clears it.
        // Do not forcibly close the user's tabs or lose their current work.
        _suggestions.Dismiss();
        await PrivacySettings.ClearAsync(_store,selected);
    }
}