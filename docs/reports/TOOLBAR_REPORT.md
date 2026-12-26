# Safari Reference toolbar preview

Reworked only the toolbar and its window frame. The Start Page, tab strip, sidebar content, tab overview content, main branch, and Meridian-experience branch are unchanged.

- One compact dark toolbar, with window controls at left, grouped sidebar/history controls, a responsive centered address pill, and copy-link, new-tab, and tab-overview commands at right.
- Real WebKit navigation. The pill shows progress, distinguishes Reload from Stop loading, and retains the native editable address field. Copy Link is enabled for HTTP(S) pages.
- The preview’s hover and press interpolation is 115 ms with cubic ease-out. It respects the Windows menu-animation setting and high-contrast mode. This is an authored approximation, not a recovered Apple timing.
- The toolbar uses an opaque shaded material, not live Liquid Glass blur. It does not implement Safari’s macOS Share sheet, download popover, or Safari suggestions service.

## REA

Used the already installed REA 7.0.0 in read-only Interface Builder mode on the extracted Safari 27.2 app (build 21625.2.8.18.4). It returned 29 UI-resource documents; the returned observations did not expose toolbar duration, timing-function, damping, or stiffness fields. The compiled asset catalog inspector was unavailable in this environment. The six UnifiedFieldAppearance catalog names show separate appearance variants, not animation timings. No Apple executable was launched and no proprietary assets were bundled. An exact timing comparison needs an observed Safari session or suitable high-frame-rate reference footage.

## Checks

- PASS: Windows x64 build, zero warnings and errors.
- PASS: native WebKit Start Page and JavaScript, opening and closing tabs, sidebar, tab overview, and address parsing.
- PASS: search pill geometry on narrow and wide layouts (610 and 1110 logical pixels at the tested Windows DPI) plus Reload/Stop state changes.
- PASS: launched the distinct interactive Toolbar preview and verified that its main window and native WebKit web process remained open.
- Not tested: exact Safari timing, physical multi-DPI behavior, public site networking, or compositor blur.
