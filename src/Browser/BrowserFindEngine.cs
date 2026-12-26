using System.Runtime.InteropServices;

internal sealed class BrowserFindEngine : IDisposable
{
    private const string Dll = "WebKit2.dll";
    private const uint CaseInsensitive = 1, Backwards = 8, WrapAround = 16, ShowFindIndicator = 64, ShowHighlight = 128;
    private static readonly Dictionary<IntPtr, BrowserFindEngine> s_clients = new();
    private static readonly FoundCallback s_found = (page, text, count, _) => Dispatch(page, text, count);
    private static readonly FailedCallback s_failed = (page, text, _) => Dispatch(page, text, 0);
    private readonly IntPtr _page;
    private readonly Action<string,uint> _result;
    private bool _supported;

    internal BrowserFindEngine(IntPtr page, Action<string,uint> result)
    {
        _page = page;
        _result = result;
        var client = new FindClient { Found = Marshal.GetFunctionPointerForDelegate(s_found), Failed = Marshal.GetFunctionPointerForDelegate(s_failed) };
        try {
            WKPageSetPageFindClient(_page, ref client);
            s_clients[_page] = this;
            _supported = true;
        } catch (EntryPointNotFoundException) { }
    }

    internal bool Find(string text, bool backwards)
    {
        if (!_supported || text.Length is 0 or > 512) return false;
        var query = Kit.WKStringCreateWithUTF8CString(text);
        if (query == IntPtr.Zero) return false;
        try {
            WKPageFindString(_page, query, CaseInsensitive | WrapAround | ShowFindIndicator | ShowHighlight | (backwards ? Backwards : 0), 1000);
            return true;
        } catch (EntryPointNotFoundException) { return false; }
        finally { Kit.Release(query); }
    }

    internal void Hide()
    {
        if (!_supported) return;
        try { WKPageHideFindUI(_page); }
        catch (EntryPointNotFoundException) { }
    }

    private static void Dispatch(IntPtr page, IntPtr text, uint count)
    {
        if (!s_clients.TryGetValue(page, out var controller)) return;
        try { controller._result(Kit.ReadString(text, 4096), count); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Find callback: " + ex.GetType().Name); }
    }

    public void Dispose()
    {
        if (!_supported) return;
        s_clients.Remove(_page);
        Hide();
        WKPageClearFindClient(_page, IntPtr.Zero);
        _supported = false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FindClient
    {
        internal int Version;
        internal IntPtr Info, Found, Failed, Counted;
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void FoundCallback(IntPtr page, IntPtr text, uint count, IntPtr info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void FailedCallback(IntPtr page, IntPtr text, IntPtr info);
    [DllImport(Dll)] private static extern void WKPageSetPageFindClient(IntPtr page, ref FindClient client);
    [DllImport(Dll, EntryPoint = "WKPageSetPageFindClient")] private static extern void WKPageClearFindClient(IntPtr page, IntPtr client);
    [DllImport(Dll)] private static extern void WKPageFindString(IntPtr page, IntPtr text, uint options, uint maxMatchCount);
    [DllImport(Dll)] private static extern void WKPageHideFindUI(IntPtr page);
}
