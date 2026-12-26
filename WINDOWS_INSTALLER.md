# Windows release installer

Release goal: one signed x64 Windows installer, with an Install button and no separate downloads or developer tools. Start with a conventional per-user installer; add a machine-wide MSI only if needed. Do not change the default browser, auto-start, or restart Windows during install.

## What ships

- Scarfari and its self-contained .NET Desktop Runtime, plus the approved Windows WebKit build and matching helper processes.
- The temporary YouTube renderer uses the Windows Evergreen WebView2 Runtime. Detect it during setup and include the Microsoft offline installer as a fallback so users do not have to install it themselves. Keep it separate from the user's Edge profile.
- If a future native WebKit build ships GStreamer, include only the runtime, scanner and plugins needed by its validated playback paths. Use the app's private plugin directory, not a machine-wide PATH or GStreamer installation. Keep the developer SDK and build tools out of the installer.
- Any required redistributable dependencies through Microsoft's supported deployment method. Include version and license notices and fulfill applicable corresponding-source and redistribution obligations before publication.

## Release checks

1. Install on a clean Windows 11 x64 machine without .NET Desktop Runtime, GStreamer, or developer tools, using a normal user account. Confirm setup does not need to fetch components.
2. Launch from Start and verify basic browsing plus local progressive playback and adaptive playback. Verify public YouTube at 1080p, seek, audio/video sync and dropped frames before describing it as fixed.
3. Test upgrade and uninstall. Preserve user data by default, and make sure uninstall does not affect Meridian or another user's installation.
4. Verify the signed package and document release version, checksums and engine/component provenance.

This is a release specification, not a built or tested installer.
