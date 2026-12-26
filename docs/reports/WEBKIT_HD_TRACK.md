# Native Windows WebKit HD playback track

YouTube still uses the engine's limited playback path in this preview. The bundled build exposes no Media Source Extensions. A browser identification change, installing a codec, or mounting YouTube in an iframe cannot create a missing SourceBuffer implementation. The current Windows Media Foundation player implements ordinary URL playback, not WebKit's MediaSourcePrivate load interface. Enabling the build option alone is not a working backend.

The strongest same-engine candidate is to port upstream WebKit's existing GStreamer MSE backend to the Windows port while retaining the Scarfari shell, WebKit navigation and origin handling. Reuse the upstream parser/SourceBuffer logic and start with ordinary unencrypted H.264/AAC fragmented MP4 and VP9/Opus rather than changing YouTube-specific behavior. Windows GStreamer ships D3D11-mode decoders; verify actual hardware use instead of assuming it. Integrate decoder and compositor resource ownership with WebKit's process boundaries, preserve TLS and sandbox defaults, and keep the change disabled until release gates pass.

Release gates: official append/play fixture, separate video/audio tracks and synchronization, seek and eviction under a capped buffer, hardware decode or honest measured fallback, tab-close resource release, then actual signed-out YouTube 720p/1080p and dropped-frame checks. No videos were rerouted, proxied, or promoted to another browser. No native media backend was built or validated in this pass.

- WebKit MSE architecture: https://docs.webkit.org/Deep%20Dive/Modules/MediaSourceExtensions.html
- Upstream GStreamer MSE: https://github.com/WebKit/WebKit/tree/main/Source/WebCore/platform/graphics/gstreamer/mse
- Windows hardware decoders: https://gstreamer.freedesktop.org/documentation/d3d11/index.html
- Web Platform Tests playback fixture: https://github.com/web-platform-tests/wpt/blob/master/media-source/mediasource-play.html

## Reproducible playback gate

Run .\Verify-WebKitVideo.ps1 -Ffmpeg <trusted-full-path> to generate synthetic clips and exercise the real browser without signing into YouTube. Pass -EnginePath <complete-candidate-bundle> to test a rebuilt engine in a separate copy without overwriting the current engine or preview. A passing gate must append separate H.264 and AAC buffers through the real WebKit MediaSource API and advance playback at 720p. The loopback-only fixture supports byte-range requests and does not fetch YouTube content. Exit 2 indicates a media capability or playback failure, not a build success.

The stock engine advanced a known 1280x720 H.264/AAC progressive MP4 to 1.23 seconds, but does not expose MediaSource, VideoDecoder, or AudioDecoder; adaptive playback did not run. Frame counters returned zero on this port and cannot establish visual smoothness. The C++/Windows SDK and GStreamer build prerequisites were not available in the Windows environment checked. No prototype media backend was installed and no YouTube behavior changed.

## Follow-up research and Windows results

- Signed-out Scarfari live check: Blender's public 4K Big Buck Bunny watch page mounted a player but it never loaded a stream in the isolated helper. Normal Play and Settings activation did not produce quality entries. The main video stayed at readyState 0, networkState 0 and the player reported unstarted (-1). The test is inconclusive about the live maximum resolution; no account was used and no site prompt was bypassed. Re-run with --youtube-check and an absolute output filename.
- Official alternative runtime: Playwright 1.66.1's native Windows WebKit 27.2 build v2413 was downloaded into an isolated test folder, launched, and evaluated. MediaSource and VideoDecoder were undefined. Adaptive H.264, VP9 and AV1 probes were false, despite nonempty progressive capability advertisements. Newer upstream Windows defaults also still set ENABLE_MEDIA_SOURCE off. This is not a working replacement or proof about the separate Linux/WSL port.
- Native Windows: Test-WindowsNativeMse.ps1 initialized the documented COM Media Foundation media-source extension on this PC. It advertised H.264/AAC, VP9/Opus, and the tested AV1 MIME type, and rejected bogus MIME/codec controls. This is a type-capability probe, not playback. The MSE object did not expose IMFMediaSource or IMFMediaEngineExtension directly. It exposed IMFGetService, but the documented media-source service request returned 0xC00D36BA. A native Windows path therefore still needs a verified adapter/handoff before it can be reused by WebKit.
- Decision: no replacement for the running build. Prototype a separate WebKit native backend with a real split audio/video append, seek, and playback test first. The existing GStreamer backend is complete in its supported ports but has Unix GIO and event-loop dependencies in this pinned source; a Windows port must resolve those or prove an alternative adapter and keep normal WebKit origin checks intact. Get an end-to-end CPU-output path passing before tuning D3D11 or claiming HD. No Windows system codec settings were changed.

Sources:
- Playwright browser docs: https://playwright.dev/docs/browsers#webkit
- Native Windows port defaults: https://github.com/WebKit/WebKit/blob/main/Source/cmake/OptionsWin.cmake#L70
- Windows MSE factory: https://learn.microsoft.com/en-us/windows/win32/api/mfmediaengine/nf-mfmediaengine-imfmediaengineclassfactoryex-createmediasourceextension
- Media Foundation service lookup: https://learn.microsoft.com/en-us/windows/win32/medfound/service-interfaces
- Pinned WebKit GStreamer build wiring: https://github.com/WebKit/WebKit/blob/47c7a5771df7f7cb01f3a7b7b618600ae120544e/Source/WebCore/platform/GStreamer.cmake#L2-L17

## YouTube navigation timing and player startup (Windows)

Three isolated, signed-out runs of the same public video on the same PC (one sample per configuration, not a performance ranking):

| Diagnostic setting | First response | DOM ready | Page load event | Video element observed | Decoded video data |
| --- | ---: | ---: | ---: | ---: | --- |
| Stable defaults | 0.352 s | 3.256 s | 4.910 s | 3.730 s | Not observed |
| Requested accelerated compositing and drawing | 0.299 s | 3.265 s | 5.864 s | 3.683 s | Not observed |
| Windows MiniBrowser media capability preference | 0.326 s | 3.923 s | 7.001 s | 5.529 s | Not observed |

Page timings use Navigation Timing; video-element observation is sampled and uses the host stopwatch, not the navigation time origin. The check was capped at 32 seconds from navigation. All three retained an unstarted player, zero video dimensions and playback time, and no MediaSource. WebKit reporting zero drops with zero frames does not measure smoothness. These signed-out samples do not establish the cause of every delay or characterize a signed-in session. Neither workaround was enabled in the app.

Build against the pinned engine and run with --youtube-check and an absolute report path. The test only reads these optional switches: SCARFARI_CHECK_ACCELERATED=1 or SCARFARI_CHECK_MINIBROWSER_MEDIA=1. Leave both unset for the control. The latter matches the pinned Windows MiniBrowser's MediaCapabilities preference, not a change to YouTube traffic. Release build and blank-tab navigation regression check passed. No browser replacement or engine installation.

Pinned MiniBrowser source: https://github.com/WebKit/WebKit/blob/47c7a5771df7f7cb01f3a7b7b618600ae120544e/Tools/MiniBrowser/win/WebKitBrowserWindow.cpp
