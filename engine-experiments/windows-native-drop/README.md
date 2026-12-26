# Native Windows file drag/drop experiment (not yet released)

The shipped WinCairo engine enables DRAG_SUPPORT yet has no Windows WebView OLE IDropTarget registration. Its generated IPC DragData codec also omits Windows DragDataMap (coordinates only) and map-backed numberOfFiles reports zero. Merely registering a WinForms drop handler, injecting file bytes into page JavaScript or enabling DRAG_SUPPORT cannot fix this safely.

This prototype calls the actual WebPageProxy drag controller. It registers only its owned WebKit child window with Windows OLE and accepts CF_HDROP physical local drive files in Copy mode, preserving WebKit hit testing and the existing upload permission route. Hover IPC carries only file count via blank placeholder strings; absolute names never leave the UI process until Drop on the latest accepted point in the same page. The accepted method must be UploadFile or NonDefault (explicit JS drop zone); disabled inputs, ordinary page areas, arbitrary paths/URL navigation, UNC/device paths, virtual-file streams and unsupported effects are refused. Native Drop uses WebPageProxy::performDragOperation and its established approved-file URL handling, not a synthetic JS event. COM STGMEDIUM uses ReleaseStgMedium, not DragFinish.

The prototype cancels pending drag state on main-frame commit and on target destruction. Win32 target pointer is exposed only in the explicit isolated fixture environment for a cursor-free entry-point test; normal windows own registration internally. This initial candidate still requires actual test evidence before deployment, including site-isolated remote iframe behavior as a separate coverage item.

## Reproduce on the existing tuned local build

- Base verified engine is page-load-20261223/native/WebKit2.dll, SHA-256 A8F8099DB4A105B9D77068A97B7D94CC1856E3946C10A8CF535A0CB497730CE1.
- Run build_experiment.py. It stages patched WebView.cpp, DragDataWin.cpp, and the existing generated IPC serializer into Scarfari/TestResults/native-drop-experiment; builds just those three objects and relinks with the verified base response file, preserving its prior memory, network and media object choices. No shared checkout files or installed executable are modified. It preflights free space, refuses to continue below 2.6 GiB, and does not generate a PDB.
- engine.patch is the exact source/derived-source experiment delta. It is **not** an upstream-ready WebKit patch: production regeneration must move the Windows-specific codec changes into the serializer schema/custom coder rather than editing generated code. This prototype deliberately relinks the exact prior compatible generated objects.
- Build Scarfari.csproj -c Release --no-restore -o TestResults/native-drop-experiment/managed. The existing --navigation-check route with SCARFARI_QA_ADDRESS_DROP=1 and SCARFARI_QA_NATIVE_DROP=1 invokes Browser.NativeDropCheck.
- run_fixture.py hardlinks read-only runtime dependencies into the isolated app, verifies the candidate DLL SHA-256 each run, does not touch the user's visible app or cursor, and creates a disposable test profile. It invokes the registered COM target methods, not global drag simulation. The current fixture expects actual loopback multipart file uploads through both trusted input change and explicit DHTML drop, verifies no file exposure in dragenter/over, and refuses disabled/non-target drops. It deletes only its own generated test file after verification.

## Evidence

Initial isolated prototype (before continuous drag-over + lifetime hardening): trusted standard file input change, exact controlled File.text() data read, zero pre-drop file exposure and disabled input rejection. DHTML zone timed out. Do not describe that as a completed end-to-end fix. Final candidate report and SHA are separate from this initial proof; no native DLL deployment is made by this experiment.

Final status on 2026-12-24: the first controlled test report is retained at TestResults/native-drop-experiment/native-drop-first.txt. The bounded drag-over version linked but its retest did not run the new DLL: the old hardlink had a different SHA. That run is NOT evidence for the new version. The revised runner now verifies SHA and refreshes hardlinks before start. A hardened WebView object compiled, but recompilation of the full generated IPC object was stopped at the 2 GiB free-space reserve, and obsolete isolated binaries/objects were removed after confirming process exit. No native file-upload candidate was deployed. Resume only when free space safely permits the generated object compile and relink; rerun the strengthened multipart fixture and navigation/media regression.

## Restricted file-input candidate: verified, not deployed

The full UI/IPC candidate after storage recovery (SHA 26780ced77d300b1f59f646cee1026db01dc34f64124ba2609d6795862f97090) advanced through a real native file input multipart upload and fired a trusted custom drop event, but the latter's file list remained empty. WebKit's intentional non-Cocoa security gate in DataTransfer::allowsFileAccess is documented by [WebKit bug 323277](https://bugs.webkit.org/show_bug.cgi?id=323277); it is a mitigation against untrusted webpage-written URI text becoming filesystem grants. Do not disable that protection. A restricted-only test of the first candidate also exposed stale same-URL reload authority, because WinCairo's PageClientImpl commit callback was a no-op. That candidate is not release-ready.

build_restricted.py preserves that proof and compiles two isolated replacement objects (WebView and PageClientImpl) on top of its exact relink response. Restricted mode accepts only a WebKit-approved standard UploadFile target, not custom DHTML drop zones, and compares exact native source path lists across Enter/Drop entirely in UI memory (no actual filenames leave that process before Drop). It cancels state on main-frame commit/finish, hide/detach, leave and destruction. Source delta relative to the first experiment is restricted-lifetime.patch.

Restricted candidate DLL:
  TestResults/native-drop-input-lifetime/WebKit2.dll
  SHA-256 9b0ef443a30d9819f9facc671e7d660b21c5d7f928b504b1daa19e990e6558d9

Controlled, same-SHA regression reports under TestResults/native-drop-input-lifetime:
- native-drop-restricted.txt: PASS. Trusted input change read exact selected file, actual localhost multipart upload arrived; no hover file leak; disabled input, custom drop zone, plain page, path substitution, stale Drop after DragLeave, and stale Drop after same-URL reload rejected. Closing tab removed the OLE registration and native HWND. Exactly one upload. Exit 0.
- navigation.txt: PASS local red/blue rendering plus 24 accessibility-click tab switches with matching visible host and address.
- address.txt: PASS both address controls process URL copy-drop; FileDrop, credentials, file/javascript schemes, multiline and Move-only rejected.
- keyboard.txt: PASS queued native text, Return form submit, focused page shortcut and all keyups.
- video.txt: PASS local 720p progressive and MSE with zero dropped frames in measured adaptive sample, seek/canvas/mute.
- preview-profile.txt and profile-*.txt: PASS isolated write/read/private/read, cookie and storage survive separate processes, second window shares store, private site data isolated.

No global file-access policy flip, no arbitrary URI promotion, no JavaScript file injection, no cursor movement, no personal files or account used. Custom webpage drop zones intentionally unsupported for this release candidate; ordinary native file input is supported. Cross-origin site-isolated iframe drop remains a separate coverage item. The candidate and reports are separate from the stable launcher.

To combine a separately verified form-reentrancy native object, use combine_verified.py <form-object-path> <original-object-basename>. It validates the restricted SHA and report, substitutes only that object in the exact restricted response, writes a separate combined DLL/provenance report and does not activate it. Rerun both fixture suites on the combined SHA before any release.

## Combined restricted input + form-reentrancy candidate (all checks PASS, not activated)

  TestResults/native-drop-form-combined/WebKit2.dll
  SHA-256 180811cd41d2551a9ba1178c86f16bf0913422e884f7f5130c9ed1ab79c91609

The separately verified HTML form reentrancy replacement object UnifiedSource-html-8.cpp.obj was relinked with the exact restricted drop response; combined-provenance.txt records the source path and SHA. No WebView, PageClient, DragData or IPC object from the restricted candidate was lost. All combined reports in the same folder passed on that exact SHA:
- native-drop-restricted.txt: one exact multipart upload, no hover file leak, denied custom/disabled/non-target/mismatched/stale drops, leave/reload expiration and native teardown.
- form-mutation.txt, form-click.txt, form-enter.txt, form-no-button.txt: exact loopback synthetic form/CSRF POST, native Enter/click, HTTP 303 and cookie, renderer survived. Mutation previously reproduced the native crash.
- navigation.txt: real local red/blue paint and 24 matched tab switches.
- keyboard.txt, address.txt, links.txt: native keyboard submit/shortcuts, valid explicit address drops/rejected schemes, real native right-click/middle-click background links with regular/private cookie isolation and non-link rejection.
- video.txt: controlled 720p progressive/MSE, 0 measured adaptive dropped frames, seek, canvas and mute.
- preview-profile.txt and profile-*.txt: same-DLL loopback write/read/private/read and second-window shared profile.

This proves only standard file inputs; custom page dropzones remain intentionally denied. The stable managed/current launcher and this isolated candidate are separate. The follow-up custom provenance experiment is not a prerequisite to preserve these verified reports.

## Custom webpage drop zones: provenance-gated candidate (all controlled tests PASS)

  TestResults/native-drop-custom-provenance/WebKit2.dll
  SHA-256 4b2d32b29d3032d7a2a7fb9389853abcda8e3f3c084647581d5cbbb57806a8fd

build_custom_provenance.py starts from the exact previously verified combined response and replaces only the restricted WebView object, PasteboardWin object, and UnifiedSource-dom-6 object containing DataTransfer.cpp. custom-provenance.patch retains those precise source deltas. This keeps the earlier form and lifecycle-safe file-input objects and all tuned runtime objects. The global non-Cocoa file-access mitigation is not simply disabled. Only a sanitized, non-source external native file map (exact CF_HDROP + UI-approved file-name list; no arbitrary URI or writable clipboard/COM data) receives a private proof in WebCore's in-process Pasteboard. The marker cannot cross native IPC, is not exposed as a clipboard format, and cannot be supplied by page text. Before Drop, only blank count metadata may cross; protected hover can advertise Files, but blank placeholders cannot be read as File objects. Actual paths must match the exact UI-only source list observed at Enter and approved at the unexpired native Drop.

Same-SHA controlled reports in TestResults/native-drop-custom-provenance:
- native-drop.txt: PASS trusted HTML input change AND explicit JavaScript DHTML drop area (requires Files type) each read and POSTed exactly the controlled local multipart file. Exactly two uploads. No File/getData/getAsFile exposure during protected hover; page-written URI and synthetic clipboard/drop events with a real owned test-file URI did not become grants. Disabled input, non-target, changed paths, stale Drop after DragLeave and same-URL reload rejected. Tab closure removed target and HWND; exit 0.
- form-mutation.txt, form-click.txt, form-enter.txt, form-no-button.txt: all PASS native submit, exact synthetic POST, 303, session cookie, renderer alive.
- navigation.txt, keyboard.txt, address.txt, links.txt: all PASS native local red/blue paint/24 tab switches, keyboard/shortcuts, valid explicit URL drop and unsafe scheme denial, real right-click/middle links and regular/private cookie isolation.
- video.txt: PASS controlled 720p progressive/MSE, zero measured adaptive drops, seek/canvas/mute.
- preview-profile.txt and profile-*.txt: all PASS disposable write/read/private/read, second-window sharing, cookie/storage persisted across four separate processes.

Scope: physical ordinary local-drive CF_HDROP files only, Copy effect only, WebKit-native accepted file input or explicit DHTML target. No virtual streaming attachments, UNC/device paths, arbitrary page file navigation, clipboard filesystem grants, or page-created URI promotion. Actual desktop clipboard was not changed; synthetic event denial and static native clipboard exclusion were checked. Cross-origin remote iframe drops and broad website compatibility are not verified. No live preview/launcher changed by these experiments; integration and release remain separate.
