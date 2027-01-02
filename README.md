# Scarfari

An experimental WebKit Windows browser created by Anov Byju, with the help of Robot. This source-only development snapshot updates the managed shell to Scarfari 1.0.1 W63 (January 2027). It is not a security-cleared stable release.

## Rendering engine

Normal browsing, YouTube, and the custom media player use the Windows WebKit port and JavaScriptCore. The old WebView2 comparison fixture has been removed from the application and NuGet dependency graph. The PR pipeline compiles the C# shell and runs source checks; the native WebKit build is staged separately and must pass its own release checks. See [ENGINE.md](ENGINE.md).

## Screenshot

![Scarfari start page on Windows](docs/screenshots/scarfari-start-page.png)

## Layout
- src/App — application and default-browser activation.
- src/Browser — browser behavior and native WebKit integration.
- src/Chrome — Safari-inspired window, toolbar, menus, tabs and animations.
- src/Input — input, shortcuts and gestures.
- src/Settings — preferences and settings UI.
- src/StartPage — start page, wallpapers and favorites.
- src/Downloads — save sheets and download handling.
- src/Media — playback, fullscreen and picture-in-picture.
- src/PrivacyAndSecurity — browser profiles, filtering, permission and privacy policy.
- src/Testing, Tests — regression and test tools.
- Assets, Filters, Native, engine-experiments — original resources, filters, native bundle and experimental engine source patches.
- Installer — WiX generator; build artifacts are separate.
- Licenses — collected native/managed dependency license texts. See THIRD_PARTY_NOTICES.md.
- docs/reports — historical reports; their observations apply to their original builds.

## Build
Run from this directory on Windows x64 with the .NET 10 SDK (10.0.405):
    dotnet restore Scarfari.csproj -r win-x64 --locked-mode
    dotnet build Scarfari.csproj -c Release -r win-x64 --no-restore

The managed source compiles without local WebKit binaries. To run the full app, stage a compatible engine and dependencies as described in ENGINE.md and engine-experiments/gstreamer-mse/README.md. The baseline upstream CI archive is not interchangeable with the patched native runtime used by local previews. Run.ps1 is the developer entry point. The MSI generator expects a prepared self-contained app/runtime payload, not the source folder alone.

The installer offers Settings > General > Make Default Browser and registers HTTP/HTTPS capabilities without changing user defaults. The release candidate uses the normal Windows Default Apps consent flow.

See docs/QUALITY_GATES.md and THIRD_PARTY_NOTICES.md for release blockers. Nothing here establishes that the native binaries have been fully security-reviewed or that all redistribution rights have been resolved.

## License

Original Scarfari code: [MIT](LICENSE). See [license scope](LICENSE-SCOPE.md) and [third-party notices](THIRD_PARTY_NOTICES.md). Separate licenses are preserved.

## Public source snapshot

This source-only update uses the existing public placeholder artwork and resource paths, not the private W63 artwork. It incorporates the W63 managed shell changes, but does not contain the W63 native runtime or represent a byte-reproducible W63 installer. No MSI, native runtime, user profile, symbol files, build outputs or private test data are included. The experimental native build scripts use SCARFARI_NATIVE_TEST_ROOT and SCARFARI_MANAGED_TEST_ROOT where needed. Windows builds still require a separately prepared compatible runtime. Release remains blocked by native security, license/source provenance and signing.

## Support development

If you enjoy this project, [buy me a coffee](https://buymeacoffee.com/anov). Thank you for supporting independent development!
