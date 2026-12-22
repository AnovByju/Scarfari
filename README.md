# Scarfari

Scarfari is an experimental native Windows browser inspired by Safari's interface. Its C#/.NET 8 Windows Forms shell uses the Windows WebKit port for normal web pages, including native YouTube playback in the optimized experimental engine.

## Features

- Adaptive Glass Look V4 across the toolbar, tab bar, traffic lights, Sidekick, All Tabs overview, and Settings.
- A native Start Page with customizable Favorites, Suggestions, Recently Closed Tabs, Reading List, wallpaper choices, and optional Privacy Report.
- Tab previews, navigation gestures and shortcuts, persistent regular profiles and separate private browsing.
- Smart Search, website settings, Reader View, per-site zoom, downloads, and experimental AdGuard content blocking.
- Spring-motion and Settings pane transition fixes from the verified animation merge.

This is a development preview, not a security-reviewed daily-use browser. Some Safari features (including iCloud sync and extensions) are not implemented. Third-party website behavior and video support depend on the native engine, codecs, and hardware.

## Build (Windows x64)

Prerequisites: .NET 8 SDK, Visual C++ x64 runtime, matching WebKit Windows runtime and dependencies.

    dotnet build Scarfari.csproj -c Release

The source builds without redistributing proprietary runtimes. See [ENGINE.md](ENGINE.md) for the pinned upstream WebKit provenance and the runtime staging procedure. With the compatible runtime in runtime/engine, run:

    pwsh -File ./Run.ps1

The optimized native MSE/video build uses an experimental WebKit patch series and the matching GStreamer MSVC x64 SDK/runtime; see [engine-experiments/gstreamer-mse](engine-experiments/gstreamer-mse/README.md). The source includes the patches and verification scripts, not the locally compiled WebKit/GStreamer binaries or an installer. Building with the unmodified upstream runtime is not equivalent to the verified optimized media build. See [BUILDING.md](BUILDING.md) for additional details.

## Verification

The combined build passed the Chrome, dark glass, All Tabs overview, sidebar motion, Search popup and Settings regression checks on Windows. Runtime dependencies and physical-device playback need independent verification on other PCs.

## Third-party material

Scarfari is independent of Apple and is not affiliated with or endorsed by Apple, WebKit, or the other brands displayed in Favorites. WebKit, GStreamer, WebView2, AdGuard filters and third-party artwork remain subject to their respective licenses and terms. The bundled filter license and source information are in Filters/. No project-wide open-source license is assigned by this initial private source snapshot.
