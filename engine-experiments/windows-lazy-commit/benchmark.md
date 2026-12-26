# Scarfari active-tab allocator memory lab (December 22, 2026)

Four builds, two fresh processes each, identical instrumented Scarfari shell and loopback page. Stock, previous Codex patch, lazy expendable payloads, and aligned lazy payloads. Measured only descendant Scarfari/WebKit executables from their exact app directories; console hosts and unrelated browser processes excluded. All values MiB; two-run means, rounded to one decimal.

| Build | Active renderer private commit | Renderer total working set | Renderer private working set | One active tab app+renderer+network private commit | Seven live tabs private commit | One active + six sleeping private commit |
|---|---:|---:|---:|---:|---:|---:|
| Stock | 283.6 | 72.2 | 22.3 | 855.6 | 2574.7 | 856.8 |
| Codex v1 | 175.7 | 72.2 | 22.3 | 531.6 | 1587.8 | 533.3 |
| Lazy expendable pages v2 | 123.9 | 72.4 | 22.5 | 377.4 | 1137.9 | 378.3 |
| Aligned v3 | 90.9 | 72.3 | 22.4 | 279.0 | 864.5 | 281.1 |

For this lightweight fixture, v3 lowered active renderer private commit by 68.0% versus stock and 48.3% versus Codex v1. Actual resident RAM did not materially change; private working set was already below 30 MiB. Complex active pages can exceed 30 MiB: the 16 MiB JavaScript allocation fixture's live renderer used about 37.2–37.8 MiB private working set. Total working set includes shared pages, so process totals do not represent unique physical RAM. No working-set purges, JIT disabling or process isolation removal were used.

## Native changes
- Corrected compact heap boundary-page commitment, including aligned padding handed back to the allocator.
- Fresh, never-used expendable payload pages are decommitted; requested pages are committed before version metadata or payload access. Existing asynchronous scavenging semantics are unchanged.
- For the specific near-32-MiB plain allocation requiring 32-MiB alignment, VirtualAlloc2 can map exactly aligned storage without the extra committed alignment span. All other cases and API failure retain the original fallback. One first-run renderer showed the higher-commit footprint, consistent with fallback.
- Full patches and rebuild scripts are in this experiment folder. Original engine source/objects, installed application, user profile and main launcher were not replaced.
- Windows APIs: https://learn.microsoft.com/en-us/windows/win32/api/memoryapi/nf-memoryapi-virtualalloc ; https://learn.microsoft.com/en-us/windows/win32/api/memoryapi/nf-memoryapi-virtualalloc2 ; https://learn.microsoft.com/en-us/windows/win32/api/psapi/ns-psapi-process_memory_counters_ex2

## Regression checks
- 8/8 memory runs: active page protected, six sleeping views released, six distinct pages reloaded.
- Aligned v3: real local rendering and rapid tab switches; public example.com body/paint; real YouTube 480p playback with ad filter active, 94 frames and zero reported drops during the sample; three allocation/open-close cycles and dormant Start Pages reopened; settings and native network filtering; isolated persistent profile write/read/private/read.
- Google requested verification; no interaction attempted. The navigation rerun explicitly skipped Google and passed local/public Example controls.
- Original preview-session test lacked fixture parameters; correctly configured write/read/private/read loopback tests all passed.
- Not a long-duration stability proof; 4K video, actual logged-in workflows, high-memory websites and OS-version matrix remain unverified. Native aligned build had two expected generic GetProcAddress function-pointer cast warnings; managed shell build passed with no errors or warnings.
- Experimental candidate only. Do not replace the installed browser or its profile until additional testing has been accepted.
