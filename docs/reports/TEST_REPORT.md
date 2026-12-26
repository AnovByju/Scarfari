# Safari-reference preview: Windows smoke test

Command: `pwsh -NoProfile -File .\Run.ps1 -Smoke`

- PASS: Compiled the x64 Windows shell with zero warnings and errors.
- PASS: The pinned native WebKit view loaded the Start Page and executed the local JavaScript title fixture.
- PASS: Opened a second tab, switched the visible native view and closed the other tab.
- PASS: Sidebar lists the two open tabs.
- PASS: Overview exposes both tabs and a new-tab tile, hides the browser view, and selecting a tile returns to the correct tab/view.
- PASS: Basic URL and search input parsing.
- Not verified: cross-DPI rendering, public website/DRM compatibility, keyboard routing from all webpage controls, or detailed pixel parity with macOS Safari.

The preview is a clean Windows interpretation with a compact control strip, light blue rounded chrome, original wallpaper and type-based favorites, optional open-tabs sidebar, and tile-based tab overview. Overview tiles use titles, not screenshots. It does not reuse Apple app binaries, source, visual assets, Apple platform integrations, or unrelated local browser data.
