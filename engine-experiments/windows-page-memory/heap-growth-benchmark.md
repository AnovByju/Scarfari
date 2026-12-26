# Full-functionality heap growth experiment
User chose preserve full functionality: no site feature disabling, image suppression, automatic tab unloading, hard memory cap, or working-set trim. Tested JavaScriptCore's existing growth factor options with concurrent GC and JIT unchanged. Native memory reclamation stays identical to the earlier candidate.

| A/B run | Before reclaim private resident MiB | After 14s private resident MiB | After private commit MiB |
|---|---:|---:|---:|
| Baseline 1 | 459.48 | 307.57 | 582.23 |
| Compact 1 | 415.27 | 268.88 | 496.91 |
| Baseline 2 | 446.81 | 301.14 | 633.43 |
| Compact 2 | 421.14 | 291.92 | 523.87 |
| Baseline average | 453.15 | 304.36 | 607.83 |
| Compact average | 418.21 | 280.40 | 510.39 |

Observed averages: 7.9% lower private resident after reclaim and 16.0% lower private commit. Only two pairs of live public YouTube results, with content/network variability; not evidence of a universal improvement. All retained the same page and process. No claim of <100 MiB on heavy live sites.

Settings: JSC_smallHeapGrowthFactor=1.5, JSC_mediumHeapGrowthFactor=1.3, JSC_largeHeapGrowthFactor=1.15, JSC_heapGrowthMaxIncrease=0.8. No hard memory cap. Defaults 2, 1.5, 1.24, 3.0. Engine source version unchanged. The Windows process launcher inherits the environment; diagnostics showed accepted options (no parse error), but did not print individual values in child output.

Regressions: YouTube signed-out 480p playback, 66 decoded frames, 0 dropped, first decoded at 5613 ms, quality menu and filter active. Navigation passed eight rapid switches, local paint and Example.com. Google challenge skipped. Long-running/high-resolution media, signed-in content and broad performance benchmark remain unverified. More frequent GC may cost CPU or latency, so the variant remains separate from main pending broader testing. Launch with Scarfari Full Function Memory Test.cmd. Main launcher and profile unchanged.

Primary sources: WebKit JavaScriptCore/runtime/OptionsList.h and heap/Heap.cpp in checked-out engine; https://webkit.org/blog/12967/understanding-gc-in-jsc-from-scratch/ .