# Native dependency review -- December 26, 2026

This is an **experimental source update**, not a verified native SBOM or a
release attestation. The upstream WebKit pin
`47c7a5771df7f7cb01f3a7b7b618600ae120544e` specifies a WebKitRequirements
registry at `9a80b82f283a1d69ffdc64e32536627ae738a65b`; that registry selects
curl 8.23.0. The project's current published
[8.23.0 vulnerability listing](https://curl.se/docs/vuln-8.23.0.html)
identifies 19 advisories. Some are TLS-backend-specific, so binary feature
and backend applicability must be reviewed. The manifest selects HTTP/3;
an upgrade is necessary rather than assuming none apply.

The replacement overlay preserves the exact pinned
[WebKitRequirements curl port](https://github.com/WebKitForWindows/WebKitRequirements/tree/9a80b82f283a1d69ffdc64e32536627ae738a65b/ports/curl)
features and license. It sets 8.24.0 and the SHA-512 of the independently
downloaded upstream tarball. The upstream release has no published
vulnerabilities as of this check:
[8.24.0 listing](https://curl.se/docs/vuln-8.24.0.html).

Archive `curl-8.24.0.tar.xz`, signed December 9, 2026:
- SHA-256: `fc2186817a3966cc99567da5d7284bcd5ed0538d654a634f666ebeeeebe4b174`
- SHA-512: `531973c6eaaa93bb8951c8f8a9e625eead002f729fa4a9cc6dd1d57f11df1f3c4e9f24d6c494e122a876034248dce4817b67c724ac429b44707225afd30da52c`
- Detached signature: verified against the full upstream-documented fingerprint
  `27EDEAF22F3ABCEB50DB9A125CC908FDB71E12C2` in an isolated GPG keyring.
  This establishes a matching cryptographic signature; the keyring did not
  independently certify the identity. See [curl release verification](https://curl.se/docs/verify.html).

Build using the overlay for the isolated candidate. Verify the resolved
curl version, actual loaded binary, corresponding source and licenses.
Exercise HTTPS/TLS, HTTP/2 and HTTP/3, proxy authentication, downloads and
uploads in a controlled fixture. Do not mix existing DLLs or ship this
overlay before a successful build and tests. A direct vcpkg manifest review
does not establish the actual package closure or any shipped binary version.

## Further confirmed baseline updates (not yet built)

The baseline registry still selects Brotli 1.2.0, Expat 2.9.0, and libjxl
0.12.0. Upstream releases contain subsequent security fixes. Stage only
these three additional ports, copied without source modification from
[Microsoft vcpkg revision 41536654189961b6bf8ff603207f7efc2cf98ca3](https://github.com/microsoft/vcpkg/tree/41536654189961b6bf8ff603207f7efc2cf98ca3/ports).
The default registry baseline and WebKit-specific port variants remain
unchanged; the overlay selects these updated package definitions. The
port license is retained in MICROSOFT-VCPKG-PORT-LICENSE.txt.

| Dependency | Old baseline | Updated overlay | Primary advisory or release |
| --- | --- | --- | --- |
| Brotli | 1.2.0 | 1.2.1 | [CVE-2026-111497 fix](https://github.com/google/brotli/releases/tag/v1.2.1) |
| Expat | 2.9.0 | 2.11.0 | [Upstream 2.11.0 security release](https://github.com/libexpat/libexpat/releases/tag/R_2_11_0) |
| libjxl | 0.12.0 | 0.13.0 | [Upstream 0.13.0 security release](https://github.com/libjxl/libjxl/releases/tag/v0.13.0) |
| libpng | 1.6.59 | unchanged for this advisory | [GHSA-qvg3-h654-xq3j fixed in 1.6.59](https://github.com/pnggroup/libpng/security/advisories/GHSA-qvg3-h654-xq3j) |

All three replacement source archives downloaded from their official project
repositories matched the SHA-512 in the exact pinned Microsoft portfiles.
The versions, licenses and source references are in the overlay manifests.
The upgraded ports have not yet been built with the older WebKit registry
closure; require successful resolution, actual binary version validation,
WebKit compile, image/decompression/parser regressions and license checks.
Do not substitute binary DLLs from unrelated toolchains.

The adjacent direct-baseline JSON inventories 20 declared default feature
dependencies, all matched against the exact registry manifests. It remains
a starting point only: transitive libraries, separately built Skia/ANGLE,
native video dependencies, specific binary hashes and source obligations
still need review. Four direct port manifests lack explicit license metadata;
review their original license files rather than inferring permission.
