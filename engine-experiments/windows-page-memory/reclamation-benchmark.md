# Webpage resident memory test (December 22, 2026)

Private working set is actual private resident RAM, distinct from total working set (which includes shared DLL/data pages) and private commit (which may not be resident).

| Workload | Before | After 14s | Interpretation |
|---|---:|---:|---|
| Local allocation, no native release | 150.64 MiB | 150.46 MiB | Retention control |
| Local allocation, reclaim | 151.16 MiB | 22.55 MiB | 85.1% reduction; renderer and page unchanged |
| YouTube results, no native release | 420.70 MiB | 412.19 MiB | Public signed-out page control |
| YouTube results, reclaim | 401.64 MiB | 279.54 MiB | 30.4% reduction in this run; page and renderer unchanged |
| YouTube, DocumentViewer cache + reclaim | 447.61 MiB | 297.82 MiB | No demonstrated benefit versus existing cache budget |
| YouTube, disabled memory cache + reclaim | 464.77 MiB | 328.66 MiB | No demonstrated benefit; avoid disabling cache |

The target of less than 100 MB private resident was achieved for a local page with obsolete allocations, but not for a heavy live YouTube results page. Real pages can retain live DOM, JS objects, images and media that cannot be freed without damaging functionality. Different public runs have content/network variability. No working-set trimming, hard process memory limit, process termination, active page reload, or disabling renderer isolation was used.

## Changes

- Native WebKit C API WKWinScarfariReleasePageMemory invokes WebKit's existing asynchronous per-process ReleaseMemory IPC. WebKit's renderer-side implementation handles garbage collection and unused cache release while preserving the active renderer.
- Test UI reads the exact renderer PID with WKPageGetProcessIdentifier and actual private working set. When private working set exceeds 100 MiB, eligible inactive pages are reclaimed after 20 seconds; foreground pages are reclaimed only after idle input, never while playing or capturing media. Cooldown is 60 seconds, at most one renderer request per tick. Login/private pages, downloads and in-flight navigation are skipped.
- The isolated test offers a right-click Reclaim Unused Page Memory action. Manual Sleep Background Tabs remains a distinct operation requiring confirmation because it reloads pages and discards state.
- A separate profile and nonpersistent website data protect the normal browser. Fullscreen cursor hiding is disabled for this candidate. Standard cache model retained; smaller cache budgets did not improve the measured public page.
- Test engine source patch is under native/engine.patch; original engine source and main launcher unchanged. All four original controlled fixtures preserved the same document URL/generation and renderer PID. Initial local fixture crashes came from calling LoadHtml before a native page existed, including with reclamation disabled; that fixture bug was corrected before measurement.

## Limits

The test is experimental and not merged. The 100 MB target cannot be guaranteed for arbitrary active websites without functionality tradeoffs. Complex sites and long-duration playback need further verification; reclaiming unused data is preferable to forcing OS paging. Google verification wasn't attempted in the navigation regression. For background tabs, explicit sleeping releases the process when no other page uses it. An optional automatic sleeping mode would require explicit user opt-in and safeguards for unsaved state and playback.
