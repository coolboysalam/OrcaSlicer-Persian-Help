# Handle-relative I/O prototype — status

Status: EXPERIMENTAL / NOT PRODUCTION-AUTHORIZED. The native rename and delete primitives now pass the isolated Windows test harness on the CI runner. They remain disconnected from the privileged installer until the complete transaction, ACL, recovery and release gates are satisfied.

## Current branch

`step-7-42-handle-relative-io`

## Implemented

- Retains source and destination directory handles and pins their full ancestry through `DirectoryProtection`, with share modes that prevent parent rename/delete while the capability is alive.
- Rejects directory reparse points and opens file objects relative to retained directory handles using `NtOpenFile` with `FILE_OPEN_REPARSE_POINT` and `FILE_NON_DIRECTORY_FILE`.
- Rejects files with multiple hard links using the existing handle identity validator.
- Checks the caller-provided expected file identity and optional content hash on the exact file handle used for rename/delete.
- Keeps the installed target open with a writer-excluding share mode while the commit record is written and cleanup runs.
- Performs directory-relative rename using `NtSetInformationFile` / `FileRenameInformation` (native information class 10), with `ReplaceIfExists=FALSE`, a retained destination directory handle, and a simple leaf name.
- Uses `NtOpenFile` with `FILE_OPEN_REPARSE_POINT` and `FILE_NON_DIRECTORY_FILE`, then verifies the opened object's identity and link count on the same handle.
- Performs identity-checked deletion using `SetFileInformationByHandle(FileDispositionInfo)`.
- Creates new files relative to the retained directory handle using `NtCreateFile(FILE_CREATE)`, without overwriting existing names; flushes file data with `Flush(true)` and verifies the same file identity.
- Reads bounded file contents relative to the retained directory handle.
- Acquires an exclusive transaction lock relative to the retained directory handle using `NtCreateFile(FILE_OPEN_IF)` with share mode zero.
- Includes an experimental `HandleRelativeCatalogTransaction` that performs backup verification/creation, authenticated-record callback writes, stage creation, original-to-rollback rename, stage-to-target rename, target hash verification, per-token commit creation, and identity-checked cleanup using only relative namespace operations.
- Includes a strict pure crash-state classifier, including journal-before-stage, original-moved, target-removed-for-rollback, replaced-before-commit, and committed-cleanup states.
- Includes an experimental `HandleRelativeCatalogRecovery` that authenticates journal/commit records through an injected verifier and recovers journaled-no-stage, prepared, original-moved, target-removed, replaced-uncommitted, and committed-cleanup states using only relative operations.
- Adds `LocalAuthenticatedTransactionAdapter`, which binds the transaction and recovery engines to `LocalAuthenticatedRecordStore` using the current Windows user's LocalAppData DPAPI key store. The catalog directory is never used as the key-store location.
- Adds real Windows DPAPI integration tests: key creation/reload, HMAC record verification, wrong-token rejection, tamper rejection, interrupted prepared-state recovery, successful install, and clean-state idempotency.
- Adds negative tests that deliberately broaden the key-directory ACL, broaden the key-file ACL, and create a second hard link; the key store rejects all three.
- Runs a separate standard-user account test: the creating Windows user can reload/decrypt its DPAPI key after restart, while a second local Windows user cannot decrypt the copied ciphertext.
- Hardens the DPAPI key store: the key directory and file must be owned by the current Windows user, have protected DACLs with only that user's Full Control ACE, and must not be reparse points. Key reads are bounded and use a retained read handle with a single-hard-link identity check.
- Includes isolated tests for relative create-new and collision refusal, flush/read-back, exclusive lock contention and release, cross-directory rename, destination collision/no-replace, wrong identity, traversal, hard links, reparse points where symlink creation is permitted, deletion, and preventing parent-directory rename while handles are retained.
- Includes transaction tests for successful install, interrupted backup-pair repair, and fault injection after journal creation, stage flush, original-to-rollback rename, stage-to-target rename, commit-record creation, rollback cleanup, and journal cleanup.
- Includes authenticated HMAC test records and recovery tests for each recoverable state, including a second interruption after deleting an uncommitted target and idempotent restart.
- Includes a Win32/native parameter matrix that records outcomes.

## Root cause established

On the GitHub Windows runner, the Win32 `SetFileInformationByHandle(FileRenameInfo)` call returned `ERROR_INVALID_PARAMETER (87)` for the non-null `RootDirectory` relative-name form, even with both tested directory access masks and buffer layouts. The equivalent native `NtSetInformationFile` call with the same retained directory handle and relative leaf returned `STATUS_SUCCESS (0x00000000)`.

The Win32 absolute-path form also succeeded, but it does not provide the same directory-handle-relative namespace anchoring. The prototype therefore uses the native relative form for this isolated validation.

## Validation

- C# compilation: passed.
- Native relative rename diagnostic: passed.
- Isolated namespace tests: passed after the relative `NtOpenFile` hardening, including identity mismatch, destination collision, parent-directory pinning, hard-link rejection, and symlink rejection where the runner permits symlink creation.
- Windows Server 2022 CI: passed.
- Windows Server 2025 CI: passed.
- Previous native transaction/recovery matrix: https://github.com/coolboysalam/OrcaSlicer-Persian-Help/actions/runs/49089716045
- DPAPI adapter and key-store ACL/hard-link negative tests: https://github.com/coolboysalam/OrcaSlicer-Persian-Help/actions/runs/49090569795
- Latest matrix including cross-Windows-user DPAPI isolation (Windows Server 2022 and 2025): https://github.com/coolboysalam/OrcaSlicer-Persian-Help/actions/runs/49090698734
- Both Windows Server 2022 and 2025 runners passed the create/read/lock, same-handle mutation validation, transaction, authenticated recovery, DPAPI-backed adapter, key-store ACL/owner checks, explicit ACL-tamper and hard-link rejection, cross-user DPAPI isolation, crash-boundary, and namespace harness.
- Both runners compiled the harness, passed the Win32/native parameter diagnostic, and passed the isolated namespace tests.

## Important limitations

- `NtSetInformationFile` is a Native API exported by `ntdll.dll`; it is not the ordinary documented Win32 application API. Its user-mode compatibility must be treated as a platform dependency and tested on the actual supported Windows client versions. Do not silently fall back to path-based mutation if the call fails.
- Both `HandleRelativeCatalogTransaction` and `HandleRelativeCatalogRecovery` are isolated prototypes, not yet integrated into `NativeCatalogTransaction` or `PrivilegedHelper`.
- The isolated engine tests still use a fixed test-only HMAC key. A separate integration test now exercises the actual DPAPI-backed adapter and its default LocalAppData key store. This proves same-user persistence and HMAC verification on the CI runners, but not cross-user isolation, key-store ACL attack resistance, or elevated-helper profile behavior.
- Fault injection throws at durable boundaries; it is not a substitute for hard process termination, VM power-cut, or filesystem crash testing.
- The existing transaction still uses path-based `File.Replace`, `File.Delete`, and path reopens. It is not safe to activate for elevated writes.
- `PrivilegedHelper.Main` intentionally returns `NotReady (50)`. Keep Install and Restore disabled.
- A successful isolated rename test is not proof of complete installer security, crash consistency, or production readiness.

## Windows client validation plan

Added [WINDOWS-CLIENT-ACCEPTANCE.md](WINDOWS-CLIENT-ACCEPTANCE.md), a controlled manual test plan for Windows 10 22H2 and a supported Windows 11 client build. Added [Build-HandleRelativeHarness.ps1](Build-HandleRelativeHarness.ps1) to compile the isolated harness locally and [Test-SameUserUacProfile.ps1](Test-SameUserUacProfile.ps1) to compare SID, profile, LocalAppData, and DPAPI key identity before and after same-user UAC elevation. These diagnostics do not access or modify any OrcaSlicer catalog. The helper remains fail-closed.

## GUI release gate and helper protocol

- The latest source revision hard-disables legacy Install, Restore, and online Apply in `Universal-GUI.ps1`. The legacy direct-write function exits before its former path-based implementation; the online Apply handler also exits before any download or write.
- The GUI self-test now asserts that all three sensitive actions remain disabled after language switching and control refresh.
- The user manually ran `Universal-GUI.ps1 -SelfTest` on a Windows client and reported successful completion. The earlier diagnostic GUI gate, catalog regression, and settings/logging tests also passed.
- GitHub Actions for commit `c34a9657db6bfa723edf2c0f23ffc1619c51379a` passed on both Windows Server 2022 and 2025: [workflow run](https://github.com/coolboysalam/OrcaSlicer-Persian-Help/actions/runs/49095792400).
- Added [GUI-HELPER-PROTOCOL.md](GUI-HELPER-PROTOCOL.md), a design-only trust boundary for a future unelevated GUI and authenticated, narrowly scoped helper. It specifies fixed request fields, named-pipe restrictions, nonce/replay protection, helper-side canonical resolution, response validation, cancellation handling, and a negative-test matrix.
- No GUI-to-helper launch has been enabled. `Invoke-HelperOperation` remains `NotReady (50)`; helper digest and production manifest pins remain empty; `PrivilegedHelper.Main` remains fail-closed. The design document does not authorize privileged writes.

## Protocol contract prototype

- Added [HelperProtocolContract.cs](HelperProtocolContract.cs): a versioned, bounded, flat JSON request schema with fixed operation and installation-selector allowlists, GUID request ID, 256-bit nonce syntax, product-version validation, and SHA-256 digest validation.
- The parser rejects unknown/missing fields, nested values, duplicate keys (including escaped aliases), malformed JSON, unsupported protocol versions, invalid identifiers, invalid nonce/digest, arbitrary paths, and oversized messages.
- Added [HelperProtocolContractTests.cs](HelperProtocolContractTests.cs) and [Test-HelperProtocolContract.ps1](Test-HelperProtocolContract.ps1) for positive and negative tests. The script compiles and runs a non-elevated local test executable.
- Added the protocol contract test step to Windows Server 2022/2025 CI. Latest run passed on both Windows Server 2022 and 2025, including the strict protocol-contract step: https://github.com/coolboysalam/OrcaSlicer-Persian-Help/actions/runs/49096235839. Each runner reported 13 protocol-contract cases passed and 0 failed.
- This is schema validation only, not authenticated IPC. It does not implement a named pipe, nonce replay cache, client-token inspection, signer validation, helper launch, or privileged operation. Those remain separate mandatory gates.

## Non-privileged named-pipe mock transport

- Added [MockNamedPipeTransportTests.cs](MockNamedPipeTransportTests.cs), a test-only local named-pipe server/client using an explicit protected DACL for the current user and LocalSystem, client SID impersonation check, bounded length-prefixed UTF-8 frames, strict request parsing, and a one-time nonce replay guard.
- Added [Test-MockNamedPipeTransport.ps1](Test-MockNamedPipeTransport.ps1) to compile and run the mock transport without elevation.
- Added the mock transport test to Windows Server 2022/2025 CI. Run: https://github.com/coolboysalam/OrcaSlicer-Persian-Help/actions/runs/49096571899 (running at the time of this update).
- This is a same-user mock proof only. It is not connected to `Universal-GUI.ps1` or `PrivilegedHelper.exe`. It does not yet reject remote pipe clients at the native pipe-creation boundary, test alternate-user denial, authenticate a signed helper binary, or authorize privileged writes. Do not treat it as production IPC.

## Mock named-pipe frame and DACL hardening

- The user ran the mock transport locally after commit `b03890d5`: all seven frame-boundary/fragmentation checks, nonce replay guard, same-user request/response, and SID check passed. The source printed an incorrect aggregate summary of 4 because the original four transport checks were counted but the seven new frame checks were omitted.
- Corrected the aggregate to 11 and replaced the former informational DACL line with an assertion over the actual generated `PipeSecurity`: inheritance must be disabled and exactly two allow principals must exist (current user with ReadWrite, SYSTEM with FullControl); unexpected principals/rights fail the test.
- Added commit `9f53893b`. Windows CI run: https://github.com/coolboysalam/OrcaSlicer-Persian-Help/actions/runs/49098043155 (queued at time of update).
- This validates the mock DACL construction, not a second-user connection denial or native remote-client rejection. Those are still required before describing the transport as hardened.

## Native remote-client rejection policy probe

- Local user reported the mock transport run passed all 11 checks after commit `9f53893b`. This is a local result; the user-facing test summary now correctly reports 11 rather than 4.
- Added [NativeRemotePipePolicyTests.cs](NativeRemotePipePolicyTests.cs) and [Test-NativeRemotePipePolicy.ps1](Test-NativeRemotePipePolicy.ps1). This isolated native probe creates a local duplex named pipe with the Win32 `PIPE_REJECT_REMOTE_CLIENTS` mode flag and a protected DACL, then verifies a local PING/PONG exchange.
- Added the probe to Windows Server 2022/2025 CI. Runs: https://github.com/coolboysalam/OrcaSlicer-Persian-Help/actions/runs/49098217576 and https://github.com/coolboysalam/OrcaSlicer-Persian-Help/actions/runs/49098207769 (in progress at time of update).
- A successful local handshake proves the native creation call accepts local clients with the remote-rejection flag set. It does NOT constitute an end-to-end remote-host denial test. Remote rejection is enforced by the Win32 flag at pipe creation; a separate networked test environment would be needed to exercise a remote client attempt.
- The existing .NET mock server still does not use this native creation path. Production transport remains unimplemented and disconnected.

## Alternate-user denial test disposition

- The project owner explicitly elected to skip the separate interactive second-Windows-account connection-denial test.
- Record this as a waived test, not a passed test. The current mock DACL construction and same-user SID checks passed, but cross-user denial was not exercised end-to-end.
- Before any production deployment, retain an independent security review of the actual production pipe creation path and its DACL. Do not describe cross-user isolation as fully verified based only on the current mock test.
- Proceed with non-privileged GUI-to-mock-helper integration and protocol review while keeping the privileged helper and all install/restore operations disconnected.

## Non-privileged GUI-to-mock-helper bridge

- Added `Invoke-MockHelperGuiTest.ps1`: a constrained GUI bridge that accepts only language selection, runs the isolated mock named-pipe transport harness in the current unelevated process context, requires the explicit success marker, and reports `Mode=mock-only`, `Elevated=false`, and `ProductionHelperLaunched=false`. It accepts no operation, installation path, URL, arbitrary executable, or elevation request.
- Added a bilingual `Test Mock Helper` / `تست ارتباط آزمایشی` button to `Universal-GUI.ps1`. The control is diagnostic-only; Install, Restore, and Updates remain hard-disabled. The real `PrivilegedHelper.exe` is never launched.
- Added Windows CI checks for GUI and bridge PowerShell syntax, button wiring, production-action release gates, bridge execution, and bilingual GUI self-test. Workflow: https://github.com/coolboysalam/OrcaSlicer-Persian-Help/actions/runs/49102568694 (in progress at time of update).
- Commits: `f299e1cb` (bridge), `62af150b` (GUI button), `4b761ede` and `aaf80d0b` (CI and regex correction).
- Scope: this is a GUI-triggered diagnostic harness that performs a local mock client/server round-trip, not a production GUI-to-helper IPC implementation. It does not invoke or elevate the helper and does not modify OrcaSlicer files.

## Protocol-v1 response schema frozen

- Added a strict target response schema to [GUI-HELPER-PROTOCOL.md](GUI-HELPER-PROTOCOL.md): exactly five flat fields (`protocolVersion`, `requestId`, `operation`, `status`, `diagnosticCode`), bounded 16 KiB UTF-8 frame, no duplicate/extra fields, no free-form server message, and explicit allowlists.
- Defined statuses `accepted`, `rejected`, `completed`, `cancelled`, `failed`, and `not-ready`, plus stable diagnostic codes. GUI must localize codes itself and independently verify catalog state; `accepted` is never treated as completed.
- Commit: `751606a0d9f87d0eed50e0ea5d14b040d8172501`.
- This is a frozen design contract only. The existing mock transport response is explicitly not yet a conforming protocol-v1 response. Next implement a strict response parser and positive/negative contract tests; keep the GUI bridge diagnostic-only and production helper disconnected.

## Strict response contract implementation

- Implemented `HelperProtocolResponseContract.cs` against the frozen protocol-v1 response schema. It validates exact fields, protocol version, request-ID correlation, operation echo, status allowlist, and diagnostic-code allowlist. It reuses the strict flat-object scanner to reject duplicate properties (including escaped aliases), nested values, and trailing data.
- Added `HelperProtocolResponseContractTests.cs` and `Test-HelperProtocolResponseContract.ps1`. Negative cases cover malformed JSON, missing/extra/duplicate fields, wrong version, mismatched request ID/operation, unknown status/diagnostic code, free-form diagnostic text, and oversized messages.
- Added the response contract test to Windows 2022/2025 CI in commit `067e34fa259d17d729f76436ef9d57aa312cc453`. CI run is triggered by this commit.
- The parser is not yet wired into the mock transport or GUI. Next make the mock server emit the frozen response shape, have the client validate correlation, and only then replace the current GUI diagnostic harness with a true non-privileged GUI-to-mock IPC client. Production helper remains disconnected.

## Mock transport aligned to protocol-v1 response

- Updated `MockNamedPipeServer` to emit the frozen five-field protocol-v1 response: version, correlated request ID, echoed operation, `not-ready` status, and `transaction-not-ready` diagnostic. The mock explicitly does not execute install/restore.
- The same-user named-pipe round-trip now validates the received response using `HelperProtocolResponseContract.Parse`, including request correlation and operation echo, rather than accepting the former non-standard `mock-accepted` payload.
- Updated `Test-MockNamedPipeTransport.ps1` to compile and link the strict response parser into the transport harness.
- Commits: `23b5285e`, `7ad217ee`, `147eb25f`. Windows 2022/2025 CI run: https://github.com/coolboysalam/OrcaSlicer-Persian-Help/actions/runs/49104488748 (in progress at time of update).
- This establishes a protocol-conforming non-privileged mock round-trip, not a production GUI-to-privileged-helper connection. The GUI diagnostic button invokes this isolated test harness. Production helper remains disconnected and Install/Restore/online Apply remain disabled.

## Live-pipe timeout, cancellation, and response-correlation tests

- Added bounded response waiting to the test-only named-pipe client. The response wait is capped, and cancellation disposes the client pipe to unblock the pending read. Connect timeout remains bounded separately.
- Added live named-pipe negative coverage for a response carrying a mismatched request ID; the strict response parser must reject it.
- Added tests for response timeout and explicit cancellation while the server is connected but does not send a response.
- Existing transport framing, DACL, SID, nonce, and valid protocol-v1 round-trip tests remain in the same harness.
- Commits: `6beab6b0`, `3546d666`, `562df30a`. Windows 2022/2025 CI: https://github.com/coolboysalam/OrcaSlicer-Persian-Help/actions/runs/49105091450 (in progress at time of update). An earlier run failed because the transport test compiler command did not link the response parser; the runner was corrected in `147eb25f`, and the subsequent full workflow passed before these timeout/cancellation additions.
- These are still mock-only tests. No production helper is launched and no installation or restore is performed.

## Latest mock transport acceptance — 2026-12-13

- Maintainer ran `Test-MockNamedPipeTransport.ps1` on the Windows workstation after commit `7d98a3c7001a7ab89b80c7d5caaeaf0a52f3c309`: **14 passed, 0 failed**.
- The passing set includes frame validation, invalid UTF-8, fragmentation, nonce replay guard, bounded response timeout, response cancellation, live mismatched-request-ID rejection, same-user round-trip, restricted DACL, and client SID verification.
- GitHub Actions run `49105549834` passed on both Windows Server 2022 and 2025.
- This closes the current mock transport test task. Do not add more transport edge-case tests unless a concrete defect is reported. Return focus to the release candidate scope; production Install/Restore remains blocked by `PRODUCTION-RELEASE-GATE.md`.

## Next mandatory work

1. Execute [WINDOWS-CLIENT-ACCEPTANCE.md](WINDOWS-CLIENT-ACCEPTANCE.md) on disposable Windows 10/11 VMs, including same-user UAC profile continuity and hard process-termination recovery. CI on Windows Server 2022/2025 is not a substitute for this client-OS validation.
2. Complete Windows client compatibility testing (Windows 10 and 11 disposable VMs) for the Native API calls, DPAPI profile loading, and filesystem behavior.
3. Treat the alternate-user denial test as explicitly waived by the project owner; do not report it as passed. The GUI-triggered mock diagnostic bridge is now present, but it is not production IPC. Next review nonce replay persistence across server restarts and response validation, then design a real GUI client against the documented protocol without launching the privileged helper. Keep production actions disconnected. Before deployment, independently review production pipe DACL and cross-user isolation.
4. Add hard process-termination and VM power-loss tests after every namespace mutation; preserve evidence on ambiguous states.
5. Complete signing, trusted-manifest pinning, and the production release gate.
