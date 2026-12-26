# Safari Reference fullscreen and paint fixes

- Suppressed the Windows DWM border for the dark window, while retaining high-contrast system behavior. Set a dark native caption color as a fallback. The DWM setter accepted the border setting on the test PC.
- Green enters actual fullscreen on the current monitor and exits to the previous bounds and window state. F11 and Escape are keyboard paths. Alt-click preserves Windows maximize/restore, distinct from fullscreen.
- Set a dark canvas while WebKit prepares its frame and removed all on-screen WebKit sampling/forced native paint used by the previous refraction pass. Start Page refraction uses its modeled wallpaper only. The exact cause of any intermittent flash on live sites remains unconfirmed.
- Idle search text is painted directly on the glass capsule. The native editor is only shown while editing; it no longer draws a second idle rectangle. Buttons retain the intended capsule and rim, not a separate idle overlay behind the glyphs.

## Google and WebKit identity

Scarfari pins WebKit Windows 330941@main (47c7a577, Dec 18, 2026), versus Apple's separate Cocoa Safari 27.3 release (Dec 14). The engine is not older by snapshot date and the builds are not interchangeable. The actual default Windows WebKit user agent in the local fixture was `Mozilla/5.0 (Windows NT 6.2; Win64; x64) AppleWebKit/605.1.15 (KHTML, like Gecko)`. Its WebKit token is hardcoded compatibility metadata, not the engine revision. Signed-out requests to the same public Google URL returned different markup with the Windows WebKit-style and Safari-style identifiers. No browser identity spoofing or profile changes were made.

## Verified

Clean Windows x64 build; native Start Page and JavaScript, tab/sidebar/overview and address checks, reload/stop states, centered narrow/wide toolbar, Start Page refraction, native monitor fullscreen and exact bounds restore. Exercised the green control live through Windows accessibility: it used the full 1441×1080 monitor and restored the previous window. Older Safari Reference preview closed gracefully and the final preview opened. Sustained visual flicker on external webpages was not verified.
