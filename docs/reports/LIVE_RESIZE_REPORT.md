# Live resize and tab strip follow-up

The marked screenshot showed a dark band to the right of the WebKit page while the user dragged the window wider, with the tabs above the main toolbar.

The previous preview deferred the native viewport resize until the drag ended; it now tracks the host dimensions throughout the Windows size loop. Scarfari explicitly positions the toolbar, tabs, sidebar, and page so fullscreen overlay stacking cannot change their normal order.

Release build passed with zero warnings/errors. Focused checks widened and narrowed the actual HWND within a simulated native size loop, verified full page coverage at every step, and sampled painted WebKit pixels at the newly exposed right edge before the simulated release. Verified toolbar then tabs in three fullscreen exits, with fullscreen reveal, minimize/restore, Sidebar, and All Tabs retained. No desktop pixels were captured for the test.
