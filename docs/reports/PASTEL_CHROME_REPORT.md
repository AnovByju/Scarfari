# Continuous Start Page wallpaper and active-site chrome

The reference-inspired pastel blue, mint and yellow artwork is rendered once and shared by the Start Page, the toolbar and the tab strip. The native controls keep their existing hit targets and fullscreen behavior. Site chrome uses the active document's declared theme color, then a visible top header or page background. It does not capture or repaint the website to derive that color. Browser controls choose a contrasting light or dark palette, and native high contrast takes precedence.

On the pinned Windows WebKit runtime, both isolated loopback variants passed: declared theme color and computed page background, with an off-screen seam check and Back/Forward across the shared Start Page. Native window, fullscreen and resize smoke checks passed on the same production code. The artwork is an original approximation of the supplied reference, not a raster capture of Safari. No engine or media behavior changed.
