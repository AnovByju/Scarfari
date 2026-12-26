# WinCairo page loading improvements

The Windows curl backend's default global connection limit was 17, shared across web pages and origin hosts, with six per host. Resource-heavy pages were frequently waiting for unrelated connections. The shell now initializes bounded defaults of 48 total sockets, 12 per host, and 48 reusable idle connections before the network process starts. Explicit WEBKIT_CURL_* settings remain honored; SCARFARI_NETWORK_LIMITS_DISABLE=1 leaves the previous defaults in place. No site functionality, TLS verification, HTTP/3, cookies, ad blocking, rendering, or JavaScript heap policy is removed.

The native patch makes cancelling a request wake the network worker, performs transfers before waiting, drains queued completion/removal work before polling, and bounds poll latency only while transfers are active. Fully idle networking remains event-driven. Build this incremental WebCore CurlRequestScheduler object against the compatible WinCairo source and link it with the prior verified memory/mute objects. The prior native DLL was 09000AD7EBB25C94928A26A09D5AE0AFDDF8C27F31D710C0D319BFE4499ED708; rebuilt scheduler DLL A8F8099DB4A105B9D77068A97B7D94CC1856E3946C10A8CF535A0CB497730CE1.

## Controlled regression

Run Tests/PageLoadCongestion.py with a disposable benchmark workspace containing app (prior native DLL with updated managed fixture) and app-candidate (new scheduler DLL with updated managed fixture). Both must have their full matching Windows WebKit runtime. Set the normal launch environment including GStreamer PATH/registry and pass the workspace path. The test starts six loopback HTTP origins, each with eight distinct 650 ms delayed images, and records peak concurrent requests and actual navigation timings, twice for each build, with no user profile.

| Run | Peak connections | All 48 images complete | LoadEventEnd |
| --- | ---: | --- | ---: |
| Baseline 1 | 17 | yes | 1990 ms |
| Baseline 2 | 17 | yes | 1994 ms |
| Candidate 1 | 48 | yes | 695 ms |
| Candidate 2 | 48 | yes | 691 ms |

Mean DOM load event elapsed time improved approximately 65%, with no missing images.

## External pages on the test machine

Same-order public, signed-out test: baseline example.com 223 ms; Apple 1026 ms; Wikipedia 11823 ms; GitHub 2126 ms; Reddit failed to complete in 22 s (82.7%). Candidate example.com 206 ms; Apple 3367 ms; Wikipedia 6439 ms; GitHub 7371 ms; Reddit 4454 ms; all five completed. Internet timing is noisy; Apple and GitHub were slower in that sample. A subsequent candidate run saw intermittent Reddit and GitHub stalls again. The independent curl test showed the exact pending GitHub CDN JavaScript module transmitted only 520423 of 2352341 bytes before the 12 s timeout over HTTP/1.1. This establishes that the stalls are not solely a browser rendering bug.

A diagnostic HTTP/3-disabled engine did not remove these stalls: Reddit completed in 16470/27459 ms but GitHub twice remained interactive/incomplete after 35 s, pending its CDN scripts and images, despite receiving its main document in about 225-253 ms. HTTP/3 enabled in the diagnostic run completed Reddit in 4768 ms and GitHub in 2347 ms. Retain HTTP/3 and existing site/security configuration; don't claim the network fix guarantees every site's completion.

For public-page observations, use SCARFARI_QA_PAGE_LOAD=1, SCARFARI_QA_PAGE_ADGUARD=1, SCARFARI_QA_OFFSCREEN_VIDEO=1 and --blank-check report.txt, optionally SCARFARI_QA_PAGE_URLS with semicolon-separated explicit public URLs. SCARFARI_QA_PAGE_TIMEOUT_MS controls the observation deadline only. The check uses a disposable profile and records only the requested public pages, their load phases, resource timing and pending public resources. It does not alter any regular page or profile.

Regression tests passed: two native local tabs, eight rapid selection switches, repaint, public example.com; existing download feedback/popup/file-drop checks; cross-build regular profile read with separate private profile and second read; local progressive/MSE 720p with seek, canvas and mute-rate checks, zero dropped frames in the measured playback sample. No production data, credential or profile reset.
