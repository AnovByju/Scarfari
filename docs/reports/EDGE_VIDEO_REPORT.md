# Temporary YouTube playback on Windows

Scarfari uses the shared Edge Evergreen WebView2 Runtime for exact HTTPS YouTube hosts. It initializes the runtime only after a YouTube visit and uses an in-private Scarfari profile, not the user's personal Edge profile. Normal websites and the Start Page still use the pinned Windows WebKit. New off-site HTTP(S) links initiated in the YouTube view open in a normal Scarfari tab. The earlier native WebKit compilation effort remains stopped.

## Verified locally

- Standard Windows WebKit smoke test passed: Start Page, tabs, address input, sidebar, fullscreen, and resize.
- Dec 19, 2026: signed-out public YouTube playback with a fresh app profile and 1080p selected through YouTube's own menu. First frame 4.18 s; playback advanced 4.64 s; first observed 1080p 5.81 s. No drops in the following 247 frames sampled.
- Two attempts leaving quality on Auto were inconsistent: one preview reached 1080p at 31.77 s (2 drops in 252 sampled frames); a candidate stayed at 480p over the test window. The browser does not override YouTube's quality setting.
- No general speed comparison, signed-in playback, long-duration playback, or release installer verification is claimed. See WINDOWS_INSTALLER.md for the release requirement.
