using System.Runtime.InteropServices;
using System.Text;

internal static class Kit
{
    private const string Dll = "WebKit2.dll";
    [StructLayout(LayoutKind.Sequential)]
    internal struct Bounds { public int Left, Top, Right, Bottom; }

    internal static void Initialize()
    {
        // WinCairo's default 17 sockets are shared by all tabs and origins.
        // Give modern resource-heavy pages a bounded pool before WebKit starts
        // its network process; keep explicit host overrides and a rollback switch.
        if(Environment.GetEnvironmentVariable("SCARFARI_NETWORK_LIMITS_DISABLE")!="1") {
            SetDefault("WEBKIT_CURL_MAX_TOTAL_CONNECTIONS","48");
            SetDefault("WEBKIT_CURL_MAX_HOST_CONNECTIONS","12");
            SetDefault("WEBKIT_CURL_MAXCONNECTS","48");
        }
        static void SetDefault(string key,string value) {
            if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
                Environment.SetEnvironmentVariable(key,value);
        }
        NativeLibrary.SetDllImportResolver(typeof(Kit).Assembly, (name, _, _) =>
        {
            if (name != Dll) return IntPtr.Zero;
            string path = Path.Combine(AppContext.BaseDirectory, Dll);
            if (!File.Exists(path)) throw new FileNotFoundException("The WinCairo runtime is missing. Launch with Run.ps1.", path);
            var module = LoadLibraryExW(path, IntPtr.Zero, 0x0100 | 0x1000);
            if (module == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "WinCairo or one of its dependencies could not load.");
            return module;
        });
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern IntPtr LoadLibraryExW(string path, IntPtr file, uint flags);
    [DllImport(Dll)] internal static extern IntPtr WKContextConfigurationCreate();
    [DllImport(Dll)] internal static extern IntPtr WKContextCreateWithConfiguration(IntPtr config);
    [DllImport(Dll)] private static extern void WKContextSetCacheModel(nint context, uint model);

    // This is a process-wide setting. DocumentBrowser retains both history
    // slots on Windows while trimming the budget for unused decoded resources.
    internal static void ConfigureCache(nint context)
    {
        const uint documentBrowser = 1;
        if (context != 0) WKContextSetCacheModel(context, documentBrowser);
    }
    [DllImport(Dll)] internal static extern void WKPageClose(IntPtr page);
    [DllImport(Dll)] internal static extern IntPtr WKWebsiteDataStoreCreateNonPersistentDataStore();
    [DllImport(Dll)] internal static extern IntPtr WKPageConfigurationCreate();
    [DllImport(Dll)] internal static extern void WKPageConfigurationSetContext(IntPtr config, IntPtr context);
    [DllImport(Dll)] internal static extern void WKPageConfigurationSetWebsiteDataStore(IntPtr config, IntPtr store);
    [DllImport(Dll)] private static extern IntPtr WKPageConfigurationGetPreferences(IntPtr config);
    [DllImport(Dll)] private static extern void WKPreferencesSetAcceleratedCompositingEnabled(IntPtr preferences, [MarshalAs(UnmanagedType.I1)] bool enabled);
    [DllImport(Dll)] private static extern void WKPreferencesSetPageVisibilityBasedProcessSuppressionEnabled(IntPtr preferences, [MarshalAs(UnmanagedType.I1)] bool enabled);
    [DllImport(Dll)] private static extern void WKPreferencesSetAcceleratedDrawingEnabled(IntPtr preferences, [MarshalAs(UnmanagedType.I1)] bool enabled);
    [DllImport(Dll)] private static extern void WKPreferencesSetMediaCapabilitiesEnabled(IntPtr preferences, [MarshalAs(UnmanagedType.I1)] bool enabled);
    [DllImport(Dll)] private static extern void WKPreferencesSetExperimentalFeatureForKey(nint preferences, [MarshalAs(UnmanagedType.I1)] bool enabled,nint key);
    [DllImport(Dll)] private static extern void WKPreferencesSetJavaScriptEnabled(IntPtr preferences,[MarshalAs(UnmanagedType.I1)] bool enabled);
    internal static void ConfigureSearchPreload(IntPtr config)
    {
        var prefs=WKPageConfigurationGetPreferences(config);
        if(prefs!=0)WKPreferencesSetJavaScriptEnabled(prefs,false);
    }
    internal static void ConfigureStableRendering(IntPtr config, bool acceleratedForCheck = false, bool miniBrowserMediaForCheck = false)
    {
        var preferences = WKPageConfigurationGetPreferences(config);
        if (preferences == IntPtr.Zero) return;
        // On the Windows Skia/GStreamer build the remote DOM painter copies
        // every video frame into a new shared bitmap. Paint in the web process
        // while leaving hardware decode, WebGL and canvas settings intact.
        if (!acceleratedForCheck && Environment.GetEnvironmentVariable("SCARFARI_WIN_LOCAL_PAINT") == "1") {
            var key = WKStringCreateWithUTF8CString("UseGPUProcessForDOMRenderingEnabled");
            try { if (key != 0) WKPreferencesSetExperimentalFeatureForKey(preferences, false, key); }
            finally { Release(key); }
        }
        if (miniBrowserMediaForCheck)
            WKPreferencesSetMediaCapabilitiesEnabled(preferences, false);
        WKPreferencesSetAcceleratedCompositingEnabled(preferences, acceleratedForCheck);
        WKPreferencesSetAcceleratedDrawingEnabled(preferences, acceleratedForCheck);
        WKPreferencesSetPageVisibilityBasedProcessSuppressionEnabled(preferences, true);
    }
    [DllImport(Dll)] internal static extern IntPtr WKViewCreate(Bounds rect, IntPtr pageConfig, IntPtr parent);
    [DllImport(Dll)] internal static extern void WKViewSetIsInWindow(IntPtr view, [MarshalAs(UnmanagedType.I1)] bool visible);
    [DllImport(Dll)] internal static extern IntPtr WKViewGetWindow(IntPtr view);
    [DllImport(Dll)] internal static extern void WKViewWindowAncestryDidChange(IntPtr view);
    [DllImport(Dll)] internal static extern void WKPageSetUseDarkAppearanceForTesting(IntPtr page, [MarshalAs(UnmanagedType.I1)] bool enabled);
    [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr window, int mode);
    [DllImport("user32.dll")] internal static extern bool RedrawWindow(IntPtr window, IntPtr rect, IntPtr region, uint flags);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] internal static extern bool GetClientRect(IntPtr window, out Bounds rect);
    [DllImport(Dll)] internal static extern IntPtr WKViewGetPage(IntPtr view);
    [DllImport(Dll)] internal static extern IntPtr WKPageCopyTitle(IntPtr page);
    [DllImport(Dll)] internal static extern IntPtr WKPageCopyUserAgent(IntPtr page);
    [DllImport(Dll)] internal static extern IntPtr WKPageCopyActiveURL(IntPtr page);
    [DllImport(Dll)] private static extern IntPtr WKPageCopyCommittedURL(IntPtr page);
    [DllImport(Dll)] internal static extern IntPtr WKURLCopyString(IntPtr url);
    [DllImport(Dll)] internal static extern IntPtr WKURLCreateWithUTF8CString([MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DllImport(Dll)] internal static extern IntPtr WKStringCreateWithUTF8CString([MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DllImport(Dll)] private static extern nuint WKStringGetMaximumUTF8CStringSize(IntPtr text);
    [DllImport(Dll)] private static extern nuint WKStringGetUTF8CString(IntPtr text, [Out] byte[] bytes, nuint capacity);
    [DllImport(Dll)] internal static extern void WKPageLoadURL(IntPtr page, IntPtr url);
    [DllImport(Dll)] internal static extern void WKPageLoadHTMLString(IntPtr page, IntPtr html, IntPtr baseUrl);
    [DllImport(Dll)] internal static extern void WKPageGoBack(IntPtr page);
    [DllImport(Dll)] internal static extern void WKPageGoForward(IntPtr page);
    [DllImport(Dll)] internal static extern void WKPageReload(IntPtr page);
    [DllImport(Dll)] internal static extern void WKPageStopLoading(IntPtr page);
    [DllImport(Dll)] internal static extern void WKPageTerminate(IntPtr page);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void ScriptResult(nint result, nint error, nint info);
    [DllImport(Dll)] private static extern nint WKMutableDictionaryCreate();
    [DllImport(Dll)] private static extern void WKPageCallAsyncJavaScriptWithoutUserGesture(
        nint page, nint script, nint arguments, nint frame, nint info, ScriptResult? callback);
    internal static void CallScriptWithoutUserGesture(nint page,nint script,nint info,ScriptResult? callback)
    {
        if(page==0 || script==0) { callback?.Invoke(0,0,info); return; }
        // The async native entry point expects a present argument map even
        // for a script with no parameters. All callers use the same wrapper.
        var arguments=WKMutableDictionaryCreate();
        if(arguments==0) { callback?.Invoke(0,0,info); return; }
        try { WKPageCallAsyncJavaScriptWithoutUserGesture(page,script,arguments,0,info,callback); }
        finally { Release(arguments); }
    }
    [DllImport(Dll)] internal static extern IntPtr WKPageCopySessionState(IntPtr page, IntPtr context, IntPtr filter);
    [DllImport(Dll)] internal static extern void WKPageRestoreFromSessionStateWithoutNavigation(IntPtr page, IntPtr state);
    [DllImport(Dll)] internal static extern double WKPageGetEstimatedProgress(IntPtr page);
    [DllImport("user32.dll")] internal static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr hwnd);
    [DllImport(Dll)] [return: MarshalAs(UnmanagedType.I1)] internal static extern bool WKPageCanGoBack(IntPtr page);
    [DllImport(Dll)] [return: MarshalAs(UnmanagedType.I1)] internal static extern bool WKPageCanGoForward(IntPtr page);
    [DllImport(Dll)] internal static extern void WKRelease(IntPtr owned);
    [DllImport("user32.dll")] internal static extern bool MoveWindow(IntPtr hwnd,int x,int y,int width,int height,bool repaint);
    [DllImport("user32.dll")] internal static extern IntPtr SetFocus(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern IntPtr GetFocus();

    internal static void Release(IntPtr value) { if (value != IntPtr.Zero) WKRelease(value); }
    internal static string ConsumeString(IntPtr value)
    {
        if (value == IntPtr.Zero) return "";
        try {
            return ReadString(value,1048576);
        } finally { Release(value); }
    }
    internal static string ReadString(IntPtr value, int maximum)
    {
        if (value == IntPtr.Zero) return "";
        var capacity = WKStringGetMaximumUTF8CStringSize(value);
        if (capacity == 0 || capacity > (nuint)maximum) return "";
        var pool = System.Buffers.ArrayPool<byte>.Shared;
        var bytes = pool.Rent((int)capacity);
        try {
            int length = (int)WKStringGetUTF8CString(value, bytes, capacity);
            return length > 0 ? Encoding.UTF8.GetString(bytes, 0, length - 1) : "";
        } finally {
            pool.Return(bytes, clearArray:true);
        }
    }
    internal static string ReadAddressBarUrl(IntPtr page)
    {
        // Only use addresses owned by WebKit, never stale strings cached by the shell.
        var active = ReadUrl(page);
        if (active.Length != 0) return active;
        var committed = WKPageCopyCommittedURL(page);
        try { return committed == IntPtr.Zero ? "" : ConsumeString(WKURLCopyString(committed)); }
        finally { Release(committed); }
    }

    internal static string ReadUrl(IntPtr page)
    {
        var url = WKPageCopyActiveURL(page);
        if (url == IntPtr.Zero) return "";
        try { return ConsumeString(WKURLCopyString(url)); }
        finally { Release(url); }
    }
}
