# Windows WebKit GStreamer MSE experiment

This is an off-tree source-port experiment, not a new Scarfari runtime. Base WebKit revision: 47c7a5771df7f7cb01f3a7b7b618600ae120544e.

01-keep-media-foundation-progressive.patch is a single, reversible prerequisite. It keeps ordinary URL playback on the existing Media Foundation backend while making that backend decline MSE requests. It implements the newly required MSE overload only to fail an accidentally forced load. It does not enable MSE, register the GStreamer player, claim codec support, or touch EME/DRM. The patch applied cleanly to exact-revision upstream source; this is not a compile result.

Port the adaptive player from upstream in an isolated Windows WebKit build. Pin the GStreamer MSVC SDK version and use matched binaries. The pinned Windows config is Source/cmake/OptionsWin.cmake; it does not have a ready-made GStreamer MSE switch that works without source changes. WebCore's current GStreamer wiring links GLib::GioUnix and uses GLib event dispatch. Resolve those boundaries for Windows first. Preserve the standard WebKit per-origin network and process handling; keep DRM, MediaStream and special GPU-output flags out of the first build. Use the existing CPU frame paint path before adding zero-copy D3D11 output.

Verify-GStreamerSplitPlayback.ps1 evaluates the decoder layer only. It uses local synthetic fMP4 video and audio files, one pipeline, and two timed raw-data sinks. The WebKit test gate remains Verify-WebKitVideo.ps1 with the isolated rebuilt bundle, then seek, audio sync and signed-out YouTube 720p/1080p. Do not replace the pinned preview until these gates pass.

## Verified on this Windows PC

The official GStreamer 1.26.10 MSVC x64 runtime passed its published SHA-256 check and was extracted into the ignored test directory, not installed system-wide. A separate-track 1280x720/30 fps H.264 plus 48 kHz AAC fragmented MP4 fixture passed with D3D11 H.264 decoding and GStreamer AAC decoding. It reached raw 720p video and raw audio sinks with 91 video-buffer notifications and 140 audio-buffer notifications, then end of stream. A software-only control reached both sinks too (89 video and 140 audio notifications). These counters measure decoder output, not visual smoothness or audible sync; the test sinks intentionally discard their output.

The pinned upstream patch applies cleanly. This PC was previously checked for the native C++/Windows SDK build prerequisites and did not have them available. The GStreamer runtime test does not resolve the WebCore CMake/GLib port, does not expose MSE inside Scarfari, and does not verify YouTube. The production WebKit bundle and browser window were not changed.

Official runtime archive: https://gstreamer.freedesktop.org/data/pkg/windows/1.26.10/msvc/
Upstream MSE implementation: https://github.com/WebKit/WebKit/tree/47c7a5771df7f7cb01f3a7b7b618600ae120544e/Source/WebCore/platform/graphics/gstreamer/mse

## App-fed fragments and dual-engine routing

02-keep-gstreamer-adaptive-only-on-windows.patch keeps the ordinary GStreamer URL player from registering on Windows when Media Foundation is also built. The GStreamer MSE player still registers when MSE is enabled. This complements patch 01, which stops Media Foundation from claiming MSE requests. Patch 02 applies against the exact pinned MediaPlayer.cpp. Neither patch enables the feature or compiles the adaptive backend.

Run the native transport test with Windows Python and the same isolated runtime and fixtures:

    python engine-experiments/gstreamer-mse/verify_appsrc.py <runtime-bin> <fixture-directory>
    python engine-experiments/gstreamer-mse/verify_appsrc.py <runtime-bin> <fixture-directory> --software

The test feeds the initialization data and fragments into two separate GStreamer appsrc queues in bounded chunks. It withholds the final video fragment until decoded video is available. Both sinks run on the same GStreamer clock. It checks CPU-readable bytes, raw 1280x720 video, raw audio, bounded appsrc input, and end of stream. The D3D11 path requests an explicit download to system memory rather than accepting GPU-only surfaces. The first sample timing is measured locally; it is NOT YouTube startup, visual smoothness, audio sync, or a WebKit test. The input limits cover appsrc only, not total process memory. No network is used at runtime.

The next integration gate is still a native WebKit build: resolve GLib/GIO and Windows dispatch wiring, build with the Windows C++ toolchain and SDK, run Verify-WebKitVideo.ps1 with the candidate DLL bundle, then verify seeking and live YouTube. The CPU-output prototype and patches leave the current browser unchanged.

## Opt-in native build wiring and media-bus delivery

Patch 03 adds an explicit Windows SDK prefix and uses the upstream GStreamer source list. It substitutes portable GLib/GIO for GioUnix in the experiment and imports only GLib utility types into Windows WTF, without switching the platform's event loop. Both ENABLE_MEDIA_SOURCE and ENABLE_SCARFARI_WIN_GSTREAMER_MSE must be set on the candidate. Leave EME, MediaStream and WebCodecs out of the first build. This patch is a build attempt, not a successful full configure or compile.

Patch 04 attaches the GStreamer bus to a private GLib context serviced by Windows WebKit's main run loop. The timer runs only while bus watches are attached, bounds dispatch per tick and leaves other ports unchanged. The test verify_bus_dispatch.py exercises the underlying GStreamer mechanism on Windows: real pipeline completion and failure reached the host thread, and no callback arrived after detaching either watch. WebKit's C++ port of the bridge itself has not been compiled. The assertion that the experimental player's bus watches attach and detach on the main thread still needs verification in the native build.

Both source patches apply to the exact pinned files. In a separate Windows scratch directory, CMake 4.1.2 and Ninja 1.13.0 accepted a synthetic development layout and rejected the real runtime-only package. This tests configuration rules, not SDK headers, binary compatibility or media playback inside WebKit.

Next build steps, after extracting the checksum-verified Windows MSVC GStreamer development SDK into a separate prefix:

1. Apply all four patches to a clean copy of the pinned upstream revision. Keep the active browser untouched.
2. Use the Windows WebKit build prerequisites from https://docs.webkit.org/Ports/WindowsPort.html. Run the small sdk-probe CMake project against that checkout with SCARFARI_WEBKIT_SOURCE and SCARFARI_GSTREAMER_SDK. First check the real directory with SCARFARI_CONFIGURE_ONLY=ON, then compile without that option from a developer environment and run it with the matching runtime and plugin paths.
3. Configure WebKit with ENABLE_MEDIA_SOURCE=ON, ENABLE_SCARFARI_WIN_GSTREAMER_MSE=ON and the same SDK path. Build a separate candidate DLL bundle. Compile and runtime issues must be fixed before considering the patch set ready.
4. Run the loopback split-audio/video gate in Scarfari and then the signed-out YouTube startup and playback tests. None of the probes or patches changes the current preview.

## Real Windows SDK staged

The GStreamer 1.26.10 x64 MSVC development archive was recovered using bounded HTTP ranges after the server interrupted the full download. The complete SHA-256 matched the publisher (8487a115fea3b0b0b4c55a9a413ad1adab0fe78f6681feedc60858a48613a121), then the archive was extracted as a test image without installing it system-wide. CMake configured the sdk-probe with the actual SDK headers and import libraries in SCARFARI_CONFIGURE_ONLY mode. This did not invoke a C++ compiler. The standard native Windows C++ toolchain was not installed on the test PC, which had about 23 GB free before extraction. No WebKit DLL was rebuilt or deployed.
