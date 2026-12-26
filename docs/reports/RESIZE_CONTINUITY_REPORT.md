# Live resize: preserve the last painted frame

In the supplied clip, the toolbar reaches the new right edge while the page still ends at the old one (visible around 3.7 s). Updating the HWND bounds alone is not enough: the old surface can be smaller than the new viewport until WebKit paints again.

During a native resize drag, preserve the current page's own rendered pixels in memory before changing WebKit's size. This temporary, non-interactive layer spans the new viewport; the live view continues to receive real bounds and the layer goes away after the resize settles. If WebKit cannot draw the original frame, fall back to ordinary live resize. No desktop capture or snapshot files are involved.

The Windows fixture verified immediate color at the widened edge on four widening steps, real HWND bounds on all eight resize steps, WebKit repaint before simulated mouse release, and overlay disposal after the drag. Three fullscreen cycles and the existing toolbar controls passed. Physical mouse drag and DWM presentation were not observed.
