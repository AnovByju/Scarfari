# Toolbar bugfix and glass pass

Based on the supplied Safari and Scarfari screenshots and the [CustomLiquidGlass](https://github.com/kierajmumick/CustomLiquidGlass) design reference. No source or Apple private effects from that project are bundled. The Windows renderer uses custom highlights, a beveled rim, and a cursor-following light spot. It does not blur or distort the live page.

- Paint the button backgrounds as part of the same dark capsule, rather than allowing the native button backgrounds to show through the custom vector icons.
- Keep the address edit HWND alive across focus changes. A separate idle label shows the domain centered; focusing restores the full URL. Changing TextAlign in the focus handler was recreating the HWND during focus loss and could crash while maximizing.
- Hide the tab strip for a single tab; show it for two or more.
- Reloading the built-in Start Page restores the Start Page. External page reload/stop stays routed to WebKit.

Checks: a clean x64 build and WebKit smoke run passed; layout passed at narrow and wide sizes; focused maximize/restore stayed open. App-only toolbar renders at 1441 and 1096 px (96 DPI) were visually checked for the white button artifacts. Live UI Automation confirmed sidebar, new/close tab, overview, and reload actions. No claim is made for other physical DPI settings, Apple animation timing, a native Downloads popover, or live refraction.
