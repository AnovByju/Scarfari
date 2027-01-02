# Building Scarfari

The Windows shell is a net10.0-windows x64 application. Building the C# project does not require a WebKit checkout. Running the application requires a complete compatible Windows WebKit runtime, including WebKit2.dll, WebKitWebProcess.exe and WebKitNetworkProcess.exe, with all dependencies.

1. Install .NET 10 SDK (10.0.405) and the Microsoft Visual C++ x64 runtime.
2. Review ENGINE.md and stage the pinned upstream runtime with Fetch-Engine.py or use a compatible, locally rebuilt Windows WebKit runtime.
3. For the experimental native adaptive media and D3D12 rendering changes used in the optimized development build, review engine-experiments/gstreamer-mse/ and its win-repaint-followup patches. These are development patches and require the matching WebKit revision, MSVC tools and GStreamer SDK/runtime. Do not assume an unmodified upstream binary has identical functionality.
4. Optional native AdGuard bundle: Native/Build-AdGuardBundle.ps1 requires the matching WebKit SDK headers and import library. Set OutputDirectory to the intended build folder and pass Engine explicitly.
5. Run `dotnet restore Scarfari.csproj -r win-x64 --locked-mode` and then `dotnet build Scarfari.csproj -c Release -r win-x64 --no-restore`. With the appropriate runtime staged, Run.ps1 launches it, or Run.ps1 -Smoke runs the baseline smoke fixture.

The engine builds, application binaries, generated logs, browser profiles, sign-in data and local secrets are not version-controlled. No binary installer or release package is included. Treat this repository as a source backup/development snapshot.
