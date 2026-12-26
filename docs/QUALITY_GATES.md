# Scarfari release quality gates

Scarfari is a desktop Windows WebKit browser. The app has no owned production web server, database, queue, or payment environment. Test those only if an owned staging service is established in the future. Never use public websites as load/stress targets. The local harness hardcodes loopback.

## Every pull request
- `.github/workflows/pr-quality.yml`: read-only hosted Windows runner; pinned action commits and a SHA-256-pinned Gitleaks binary. Fully redacted Git history + checked-out tree scans must report no matches.
- Locked NuGet restore/audit and public advisory query: block any managed known vulnerability or unavailable audit. Security analyzer category enabled and full compile warnings treated as errors. Offline behavioral filter test must pass.
- After the workflow is merged, configure branch protection to require **security-and-smoke**. Local tests do not activate GitHub branch protection. The canonical development checkout has no remote configured; do not blindly publish a dirty tree.

## Trusted staging/nightly
- `.github/workflows/nightly-quality.yml` only executes if SCARFARI_STAGING_ENABLED is true, default branch only, on an independent Windows runner labeled scarfari-staging. Do not register a personal browsing computer as this runner. Never run pull-request code on it.
- Supply SCARFARI_STAGING_CANDIDATE and SCARFARI_STAGING_GSTREAMER with verified packaged runtime paths; candidate source-commit.txt must match GitHub SHA. Include the silent synthetic progressive and fragmented clips used by regression fixtures (not protected media).
- `Tests/Run-LocalQuality.ps1 -Candidate <candidate> -GStreamerRuntime <runtime> -ReportDirectory <new-dir> -Endurance`: auth/session/permissions, native upload/download, chrome, keyboard, PiP and fullscreen, renderer recovery, scroll, streaming, tab activation and sleep/wake. Gate on exit status, explicit outcomes, and numeric budgets. Use a fresh report directory. Duration must be ≥1800 seconds for the endurance trial; no forced working-set trims.
- Scroll: DOM rAF p95 ≤33 ms, ≥90 posted wheel events, exactly matching WebKit delivered and DOM wheel counts. Tab activation callback p90 ≤100 ms and maximum ≤250 ms. These are software timestamps, not monitor FPS measurements.
- `Tests/LocalQualityLoad.py <candidate> <new-report-dir>`: 6 navigations per stage, deterministic 500–20,000 rows, bounded 12–192 local resource fan-out across six loopback origins. Gates set before launch and written to load-gates.json. Normal/recovery p95 ≤1500 ms, peak ≤3500 ms, stress ≤6500 ms, spike ≤8000 ms, volume ≤5000 ms. Normal/peak/volume/recovery 0% resource errors, stress/spike ≤5%. Deliberate overload has an 8-slot local server and should reject some requests cleanly, finish page navigations, then recover. Record synthetic resource throughput, p95/p99 (nearest-rank; six-sample p99=max), and error counts. Larger sample counts needed for reliable tail estimates.
- Real authenticated local fixtures exercise synthetic login, consent and browser state; they are not a third-party authenticated DAST assessment. Include a dedicated API/permission DAST runner only for owned future staging services with approved accounts and scope.

## Major release / production readiness
- `Tests/Verify-ReleaseReadiness.ps1` is deliberately fail-closed on missing native provenance and signed binaries. It verifies file hashes, native runtime identity, present patch baseline and recent documented advisory review, not proof of absence of vulnerabilities.
- Current GStreamer 1.26.10 is affected by newer official security advisories, including GST-SA-2026-0110 (fixed in gst-plugins-bad 1.28.10). Upgrade and test all matching native core/parser libraries and plugins as one verified runtime; do not mix versions. Source WebKit snapshot also needs exact upstream security patch provenance against published advisories. Public Apple Safari release patch claims do not automatically establish WinCairo patch coverage. Do not publish as production-ready while either is outstanding.
- Require native CycloneDX SBOM, exact source/engine revision and patch evidence, current advisory review with no blocking findings, valid Authenticode signatures, release integrity manifest, and passing full staging tests. The signatures must chain to a trusted intended publisher; file hashes alone are not signatures.
- Dependabot configuration proposes weekly NuGet and Actions updates after merge; weekly PR-security workflow also audits managed packages. Native libraries require their own version-aware advisory inventory and update workflow. Opt-in crash monitoring can track app-owned crashes without logging visited URLs, credentials or content. No production telemetry or scanning of user browsing is authorized or enabled by these files.
- For long-term throughput/SLA benchmarking, use dedicated hardware and workloads; laptop shared-load timing is useful regression evidence but not a production service SLA.

Primary documentation:
- https://github.com/gitleaks/gitleaks/releases/tag/v8.30.0
- https://learn.microsoft.com/nuget/concepts/auditing-packages
- https://learn.microsoft.com/dotnet/fundamentals/code-analysis/predefined-configurations
- https://gstreamer.freedesktop.org/security/sa-2026-0110.html
- https://gstreamer.freedesktop.org/security/sa-2026-0008.html
- https://support.apple.com/en-us/150293
