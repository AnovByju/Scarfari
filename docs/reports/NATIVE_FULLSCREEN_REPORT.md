# Native fullscreen transition

The green control uses Windows' native maximize/restore placement path instead of editing frame styles and moving an already-live WebKit window by hand. While fullscreen, Win32 receives monitor bounds for the maximized window and uses the complete window as client area. Leaving fullscreen restores the original normal or Windows-maximized state. Two clicks queued before dispatch coalesce into one toggle. The same WebKit view and browsing session remain attached throughout.

Verification on the connected Windows PC:
- Clean x64 build; WebKit Start Page and the existing toolbar/tab smoke checks pass.
- Three full green-button cycles through the real button handler with a running local HTML page and two tabs. Native child and JavaScript viewport both matched 1096×636 → 1441×1000 → 1096×636; two tabs and normal bounds stayed intact.
- Dispatched the native Win32 button click to the new live preview's green control. Fullscreen and restore passed from normal and Windows-maximized states.
- Gracefully closed the older Safari Reference preview and verified the new window and WebKit worker. No changes to Meridian or Google compatibility.
- Other physical displays, mixed DPI, and prolonged browsing were not verified.
