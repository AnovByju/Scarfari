# Start Page and tab strip

Scarfari shares one native Start Page across the empty tabs in a window. Its Windows buttons open favorites in the selected tab. Edit controls the Favorites and Privacy sections and the background for the session. Switching back shows the existing Start Page immediately. A WebKit page stays available for Forward until a different destination replaces it.

The previous WebKit Start Page could stop responding while still displaying its last frame. Windows reported a WebKitWebProcess crash in both the original preview and a test that pressed the new-tab button and clicked Edit. The native Start Page removes that renderer and its loading overlay. The HTML version remains a fixture for WebKit smoke and performance checks.

The tab bar keeps one fixed-height row, scrolls horizontally with the mouse wheel and reveals the selected tab. Use the arrow keys, Home, End or Delete while a tab has focus. Middle-click closes a tab.

## Repeat the checks

Run the release executable with one switch and an absolute report filename. Each check exits after writing its report.

- `--blank-check` uses loopback to check six tabs, reorder, wallpaper alignment, selection, navigation, theme color and history. Set `SCARFARI_CHECK_HOME_EDITOR=1` and `SCARFARI_CHECK_HOME_RECOVERY=1` to exercise customization and repaint after Back.
- `--start-input-check` opens public sites. It checks native hit targets and mouse messages, YouTube, +, Edit, returning from video, Google, Apple, Wikipedia, and a narrow window with twenty tabs. It saves images of the app controls beside the report. Set `SCARFARI_TEST_PROFILE=1` for a temporary video profile.
- `--edge-video-check` measures a separate public video. The time when the loading overlay disappears and the time when video starts are different measurements.
