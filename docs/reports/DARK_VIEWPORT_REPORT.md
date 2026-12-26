# Loaded-page fullscreen and dark defaults

The supplied screenshot showed the toolbar at fullscreen size while the native WebKit drawing viewport was still the old window size. Fullscreen now explicitly synchronizes the WinForms host, native WebKit child, and WebKit ancestry after each frame transition, and rechecks once after layout settles. The native resize does not copy an old-size backing surface during the operation. Normal navigation does not reload when toggling fullscreen.

Dark is the default for the browser chrome, multi-tab strip, sidebar, overview, and built-in Start Page. Scarfari requests dark appearance from the running WebKit content process. A site may still choose its own colors. Existing Windows high-contrast colors take precedence.

- PASS: native x64 build and focused browser smoke.
- PASS: a loaded two-tab HTML fixture reported the same dimensions from the native child and JavaScript on all three stages: 1096×636 → 1441×1000 → 1096×636 on the main display. The fixture reported `prefers-color-scheme: dark`.
- The existing app-only Start Page refraction is retained; window sampling remains disabled.
- Google compatibility findings are in GOOGLE_COMPATIBILITY.md. Declaring Windows compatibility corrects the misleading Windows NT 6.2 identifier. It does not, by itself, replace Google’s reduced-layout response.
