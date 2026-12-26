# Windows Web-content sandbox experiment (not release-ready)

These two patches are an experiment against WebKit revision
`47c7a5771df7f7cb01f3a7b7b618600ae120544e`. They have been checked for clean
application to the exact upstream files. They have **not yet been compiled
into the actual Scarfari native runtime or exercised in a Windows browser**.
Do not ship a runtime containing these changes until the qualification below
is complete.

1. `01-explicit-ipc-handle-list.patch` fixes INVALID_HANDLE_VALUE handling in
   the Windows pipe initializer, passes only the intended client pipe handle
   to each launched child, uses an absolute executable name, and reports a
   null connection when creation fails. It does not implement a sandbox.
2. `02-web-content-appcontainer-experiment.patch` requires a disposable
   `Scarfari.SandboxTest.<32 lowercase hex digits>` AppContainer profile for
   WebContent in the staging build. It supplies no capability SIDs, starts the
   renderer suspended, and checks its actual token's AppContainer flag, SID,
   and empty capability set before resuming it. Failure stops the launch; no
   unsandboxed retry. Network and GPU helpers still need their own policies.

Use a separate native checkout and build tree. Check the pinned revision,
compare existing local patches and apply the two files in sequence; do **not**
reset or overwrite an existing development checkout. Rebuild all affected
native artifacts with the matching toolchain; record exact source, patches,
build options and hashes. The Windows launcher changes are derived from
upstream BSD-licensed WebKit files (copyright and original terms remain in
the underlying checkout and project license notices).

## Staging

Run `Tests/Test-WebContentSandbox.ps1` on an isolated Windows test computer
with a complete rebuilt self-contained app folder. It deliberately copies
the app to a fresh directory, provisions a unique app-container profile
without capabilities and grants that SID read/execute only on the copied
runtime. It uses the existing synthetic local login fixture and observes
actual renderer children by parent PID and exact executable path. It fails
if any observed renderer has an incorrect token, if no renderer is observed,
or if the functional fixture fails. The profile is deleted after the test.
The application directory must not contain user data or reparse points.

A successful result is only an initial live-browser token/IPC check, not
proof that all browser exploits are contained. Do not add an exemption for
loopback, grant access to the user's profile, or use ordinary process launch
when the sandbox fails. Exercise and review at least:

- Positive control for actual navigation, rendering, shared-memory IPC,
  video decoding, GPU, downloads, upload picker, private sessions, crashes
  and renderer replacement.
- Negative native tests in the actual web helper for access to synthetic
  private files (read and write), unrelated handles, direct network sockets,
  and unauthorized process launch. Verify the expected broker operations
  separately, and bind all evidence to candidate hashes.
- Define and review narrow storage, network, graphics and IPC policies for the
  other native helpers. Evaluate less-privileged AppContainer versus plain
  AppContainer and the remaining ALL APPLICATION PACKAGES access. Verify
  browser-origin isolation independently of OS process confinement.
- Replace the disposable-profile experiment with a reviewed installer/runtime
  profile lifecycle, including safe ACL provisioning, user/profile separation,
  update, uninstall and failure handling. The test profile is not a production
  installation strategy.

Primary Microsoft references:
- https://learn.microsoft.com/windows/win32/secauthz/implementing-an-appcontainer
- https://learn.microsoft.com/windows/win32/secauthz/appcontainer-isolation
- https://learn.microsoft.com/windows/win32/api/processthreadsapi/nf-processthreadsapi-updateprocthreadattribute
- https://learn.microsoft.com/windows/win32/api/winnt/ne-winnt-token_information_class
