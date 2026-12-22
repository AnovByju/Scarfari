# Windows fullscreen embedder

Apply win-fullscreen-embedder.patch to the pinned WebKit Windows tree used for the native-image media build. Keep ENABLE_FULLSCREEN_API enabled; rebuild the WebKit library and ship its paired GPU, network, and content helper executables together. The managed shell only enables and registers the bridge when the custom native entry point exists and SCARFARI_EXPERIMENT_WIN_HTML_FULLSCREEN=1 is set for that preview process.

The Windows embedder reports enter/exit to the owner HWND on its UI thread. WebKit retains its own activation and fullscreen permissions checks. Register only the active browser view and remove the callback when its view is released. Preserve the existing private GStreamer plugin registry across runs of the matched runtime.

Verification covered the real YouTube player button at 1080p, DOM fullscreen and window geometry, Esc, navigation to a different site, and deliberately stopping the isolated renderer while fullscreen.