# Immersive fullscreen and native title bar

This follows Meridian’s F11 behavior: green and F11 use the same fullscreen mode. The toolbar, tab strip and sidebar are hidden by default; the page uses the entire monitor. Moving to the top edge reveals the toolbar and tab strip so the green control can exit; F11 and Escape also exit. Windowed sidebar and tab state return. The traffic lights act on a native left-button press, with normal keyboard and accessibility actions retained.

The yellow control uses Windows minimize. If minimizing while fullscreen, it leaves immersive mode first so restoring from the taskbar has a normal usable window. Ctrl+M also minimizes. In normal mode, empty toolbar space is native caption hit area: move and drag-to-restore, caption double-click maximize/restore, top edge resize, and upper corner resize. The address field and buttons remain interactive.

Checks on the actual Windows PC:
- Clean x64 build and focused browser smoke.
- Three two-tab immersive cycles loaded WebKit at 1096×636 → 1441×1080 → 1096×636. The toolbar hid, revealed, and restored.
- Yellow minimized and restored from both normal and immersive states without dropping the tabs.
- Live native message checks on the opened preview: empty toolbar passed through to the native caption, the top edge returned resize hit, and the green button remained a client control. Native double-click, posted window-button press messages, F11, Escape, and minimize/restore all passed.
- A physical cursor test was not completed because Windows did not give the automation foreground focus. No desktop input was sent in that failed attempt. No changes to Google handling or the other branches.
