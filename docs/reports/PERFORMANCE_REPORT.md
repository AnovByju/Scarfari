# Windows WebKit memory and media check

The original build stabilized around 1,066–1,071 MiB private memory after three rounds of opening and closing six local fixture tabs. The fixture peaked around 2,760 MiB. This demonstrates high memory use but not a growing close-tab leak in this scenario. Long-lived media pages and site-specific leaks were not profiled.

With the change, six empty background Start Pages fell from 2,803.4 MiB to 1,103.7 MiB private memory (19 to 7 processes) in the same run and a sleeping Start Page reopened successfully. Private memory includes commit, not only resident RAM. Closing used tabs continued to return to the one-tab level. A trial disabling the process cache and spare workers did not materially lower the measured one-tab memory and was not kept.

Only the app's original untouched Start Page without history sleeps. Real pages are not discarded, so background videos and browser forms are not reloaded. Closed tabs explicitly release their native WebKit page, hidden overview cards are cleared, and inactive tab UI polling is reduced. The renderer process model and existing resize protection are preserved.

The Windows runtime returned typeof MediaSource === "undefined" and false for MSE H.264, VP9 and AV1. A positive canPlayType response is only a progressive capability advertisement, not proof of actual decoding or adaptive streaming. The pinned Windows port disables Media Source Extensions at build time. YouTube HD and playback smoothness were not fixed or verified by the memory change. Do not fake codec support or interpret the Google Search UA fix as a fix for YouTube.

Reproduction: build with Run.ps1, then launch the Windows build with --perf-check and an absolute output filename. It uses only local HTML fixtures and sums private memory across the Scarfari process and its descendants.

Upstream build flag: https://github.com/WebKit/WebKit/blob/47c7a5771df7f7cb01f3a7b7b618600ae120544e/Source/cmake/OptionsWin.cmake#L70
