# Third-party notices and redistribution checklist

This document is an inventory and checklist, not a legal certification or a grant of rights. License texts are copied as supplied from exact local packages/checkout wherever available. A choice of license for Scarfari's original code does not change any third-party license.

| Material | License / status | Evidence and files |
| --- | --- | --- |
| WebKit / JavaScriptCore | File-specific BSD and LGPL terms; other components retain their own terms. | [WebKit licensing](https://webkit.org/licensing-webkit/); Licenses/WebKit includes license files from local source checkout 47c7a5771df7f7cb01f3a7b7b618600ae120544e. Original copyright headers remain in patches. Exact binary-to-source patch provenance is not yet verified. |
| GStreamer 1.26.10 MSVC x64 | GStreamer core and its own plugins generally LGPL-2.1; linked libraries/plugins may have additional, GPL, patent or proprietary conditions. | [GStreamer licensing](https://gstreamer.freedesktop.org/documentation/frequently-asked-questions/licensing.html); [1.26.10 sources and checksums](https://discourse.gstreamer.org/t/gstreamer-1-26-10-stable-bug-fix-release/5571). See Licenses/GStreamer and corresponding-source folder. |
| .NET 8.0.34 runtime and Windows Desktop | Exact package license and third-party notices apply; Windows binary distribution is not simply a blanket MIT claim. | [Microsoft license information](https://github.com/dotnet/core/blob/main/license-information.md); Licenses/DotNet. |
| Microsoft.Web.WebView2 1.0.2651.64 (historical comparison fixture only) | Removed from the current source project; retain historical notices for prior candidates. | Licenses/WebView2. Do not ship WebView2 or its loader in the new WebKit-only installer. |
| AdGuard Base ad-server filter subset | GPL-3.0-only as documented by upstream. | [AdGuardFilters](https://github.com/AdguardTeam/AdguardFilters); Filters/ADGUARD-LICENSE.txt, Filters/ADGUARD-SOURCE.txt and Licenses/AdGuard. Preserve this GPL notice, list source, applicable changes and corresponding source. |
| Meridian file icon bundle | Retained from sibling project; attribution in Assets/FileIcons/README.md. | Original ownership and any borrowed designs still need review. |
| Website and favorite logos | Third-party trademarks/artwork; not covered by any Scarfari source license. | Assets/FavoriteIcons, Assets/WebsiteIcons; review actual source/usage per asset. |
| Scarfari supplied branding artwork | User-supplied source image; public redistribution rights not verified (film imagery). | Assets/Brand/README.txt. The public source uses an original geometric placeholder; the supplied film artwork is not included in this repository. |
| WiX 5.0.2 | Installer build tool, not part of the browser runtime payload. | Installer/Build-Msi.ps1. Review WiX and UI extension notices when distributing build tooling. |

## Before distributing the MSI publicly
1. Map every shipped native DLL/plugin and runtime dependency to its exact revision and license. Produce a complete reviewed SBOM; the currently collected binary inventory is not an SBOM.
2. Retain original notices/copyright and fulfill applicable source/relinking obligations for the exact distributed binaries. Keep the full modified native source and build scripts, plus upstream source archives for all covered components; a base revision and selected patches are not sufficient by themselves.
3. Confirm licenses/rights for the branding and all icons. Do not purport to license third-party material under the project's license.
4. Include the verified license directory and notices inside the rebuilt installer payload; the existing RC package's contents remain unchanged for integrity.
5. Resolve GStreamer advisory and WebKit provenance, verify clean install/upgrade/uninstall and code-sign the final artifact. Do not publish the current unsigned RC as production-ready.

Original Scarfari code license: MIT. See LICENSE and LICENSE-SCOPE.md; the MIT grant excludes separately licensed material and unverified artwork.
