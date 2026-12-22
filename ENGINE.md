# Engine provenance

- Engine: x64 WebKit Windows port (the port historically called WinCairo; this revision defaults to Skia).
- Revision: [330941@main](https://commits.webkit.org/330941@main), [47c7a5771df7f7cb01f3a7b7b618600ae120544e](https://github.com/WebKit/WebKit/commit/47c7a5771df7f7cb01f3a7b7b618600ae120544e).
- [Official Windows release-configuration CI build 26970](https://build.webkit.org/#/builders/1192/builds/26970). This is an upstream development snapshot, not a Safari binary or stable consumer distribution.
- The runtime and build outputs are deliberately excluded from source control. Before distributing binaries, review all applicable third-party license/source obligations, update and signing policy, and test Windows isolation and feature support.

On Windows run `python .\Fetch-Engine.py` to fetch only the required runtime members of the pinned archive and stage them together under `runtime/engine/`. Alternatively download the Archive from the linked CI build and pass its local ZIP path as the sole argument. The extractor checks each member against the archive CRC and records local SHA-256 values in `runtime/engine-sha256.json`. These checks detect corruption; they are not publisher signatures. No dependency installers or application registrations are run.
