# Scarfari: black frames and toolbar pointer regression

The provided recording shows intermittent black content during window resizing and persistent black content after exiting fullscreen. The toolbar remains visible. These are symptoms of the page surface rather than the choice of dark theme.

- Preserve the existing WebKit child and backing pixels. Batch fullscreen layout, resize the child only when the client size changed, and invalidate without erasing or forcing a synchronous paint. Request a repaint after resize settles.
- Reveal fullscreen controls as an overlay; hovering at the top no longer resizes the live page.
- Notify the WebKit child itself when tabs or All Tabs hide/show it. Its Win32 port does not infer visibility from an ancestor's show/hide message. See [pinned WebKit Win32 source](https://github.com/WebKit/WebKit/blob/47c7a5771df7f7cb01f3a7b7b618600ae120544e/Source/WebKit/UIProcess/win/WebView.cpp#L578-L587).
- Custom toolbar buttons own pointer capture until release; a release outside or capture loss cancels. Keyboard/accessibility still use standard button activation.

## Focused verification
Release build: zero warnings and errors. Local WebKit fixture passed three immersive cycles, fullscreen toolbar reveal without viewport resize, normal and immersive minimize/restore, Sidebar and All Tabs pointer message activation before and after fullscreen, and eight repeated resize steps followed by original-size restore. Verified DOM versus native content dimensions and that the loaded test document persisted. No system screen capture or unrelated app interaction was used for the test. The assertions do not rule out an intermittent one-frame GPU/compositor flash on real desktop input; that still needs visual confirmation.
