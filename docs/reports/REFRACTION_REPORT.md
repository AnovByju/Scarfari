# Page-colored toolbar refraction

The glass capsules bend a tiny, in-memory color band from the active WebKit child view, using stronger displacement near curved edges. The renderer never samples the desktop or other windows and does not persist captured pixels. Sampling is paused when the preview is inactive, minimized, or in tab overview and backs off on slower paints. Windows high-contrast mode retains solid toolbar controls.

WinCairo did not return chromatic pixels from the GPU-composited Start Page during verification. The built-in Start Page therefore has a matching wallpaper-color fallback, and the renderer uses the native band when WebKit exposes it. The fallback reproduces the Start Page colors, not a screenshot or exact duplicate of the page. Live pixel refraction on arbitrary GPU-composited sites remains unverified; this is not macOS Liquid Glass parity.

Checks: zero-warning x64 build; local native WebKit Start Page and JavaScript; new/close/select tabs; overview/sidebar; address handling; toolbar narrow/wide geometry; Reload/Stop; colored Start Page refraction when composited pixels are unavailable.

## Window control and preview handoff

The green traffic light now invokes Windows' native maximize/restore command after the button click has completed. The three dot diameters are scaled by exactly 1.03; the other toolbar buttons are unchanged. The reported older Google page was not reproduced in the fresh preview.

- PASS: the actual green toolbar button was invoked through Windows accessibility, maximized the new window, and restored it on a second press. The Start Page's empty-address prompt was still present after both actions.
- PASS: closed only the prior Safari Reference preview gracefully before launching the verified replacement. The Meridian branch was untouched.
