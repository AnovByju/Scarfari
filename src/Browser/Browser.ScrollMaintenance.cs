internal sealed partial class Browser
{
    private Tab? _lastScrollTab;
    private long _lastNativeScrollAt;
    private readonly bool _disableScrollQuiet=Environment.GetEnvironmentVariable("SCARFARI_SCROLL_QUIET_DISABLE")=="1";
    internal int ObservedNativeScrollCount {get;private set;}

    internal void ObserveNativePageScroll(Tab tab)
    {
        if (_closing || !ReferenceEquals(DisplayedTab,tab)) return;
        _lastScrollTab=tab;
        _lastNativeScrollAt=Environment.TickCount64;
        if(_smoke is not null && ObservedNativeScrollCount<int.MaxValue)ObservedNativeScrollCount++;
    }

    internal bool NativePageScrollIsHot() =>
        !_disableScrollQuiet && _lastScrollTab is {} tab && ReferenceEquals(DisplayedTab,tab) &&
        Environment.TickCount64-_lastNativeScrollAt<240;

    internal void ScrollFixturePollChrome(Tab tab)
    {
        var title=Kit.ConsumeString(Kit.WKPageCopyTitle(tab.Page));
        if(title.Length>0 && tab.Label.Text!=title)tab.Label.Text=title;
        tab.RefreshDarkAppearance();
        var address=DisplayedAddress(tab);
        RefreshAddress(knownAddress:address);
        UpdateActiveChrome(address);
    }
}
