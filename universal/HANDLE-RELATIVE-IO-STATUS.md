# Handle-relative I/O prototype — status

Status: EXPERIMENTAL / NOT PRODUCTION-AUTHORIZED. The native rename and delete primitives now pass the isolated Windows test harness on the CI runner. They remain disconnected from the privileged installer until the complete transaction, ACL, recovery and release gates are satisfied.

## Current branch

`step-7-42-handle-relative-io`

## Implemented

- Retains source and destination directory handles and pins their full ancestry through `DirectoryProtection`, with share modes that prevent parent rename/delete while the capability is alive.
- Rejects directory reparse points and opens file objects relative to retained directory handles using `NtOpenFile` with `FILE_OPEN_REPARSE_POINT` and `FILE_NON_DIRECTORY_FILE`.
- Rejects files with multiple hard links using the existing handle identity validator.
- Checks the caller-provided expected file identity immediately before mutation.
- Performs directory-relative rename using `NtSetInformationFile` / `FileRenameInformation` (native information class 10), with `ReplaceIfExists=FALSE`, a retained destination directory handle, and a simple leaf name.
- Uses `NtOpenFile` with `FILE_OPEN_REPARSE_POINT` and `FILE_NON_DIRECTORY_FILE`, then verifies the opened object's identity and link count on the same handle.
- Performs identity-checked deletion using `SetFileInformationByHandle(FileDispositionInfo)`.
- Creates new files relative to the retained directory handle using `NtCreateFile(FILE_CREATE)`, without overwriting existing names; flushes file data with `Flush(true)` and verifies the same file identity.
- Reads bounded file contents relative to the retained directory handle.
- Acquires an exclusive transaction lock relative to the retained directory handle using `NtCreateFile(FILE_OPEN_IF)` with share mode zero.
- Includes an experimental `HandleRelativeCatalogTransaction` that performs backup verification/creation, authenticated-record callback writes, stage creation, original-to-rollback rename, stage-to-target rename, target hash verification, per-token commit creation, and identity-checked cleanup using only relative namespace operations.
- Includes a strict pure crash-state classifier, including the journal-before-stage window and committed-cleanup states.
- Includes isolated tests for relative create-new and collision refusal, flush/read-back, exclusive lock contention and release, cross-directory rename, destination collision/no-replace, wrong identity, traversal, hard links, reparse points where symlink creation is permitted, deletion, and preventing parent-directory rename while handles are retained.
- Includes transaction tests for successful install, interrupted backup-pair repair, and fault injection after journal creation, stage flush, original-to-rollback rename, stage-to-target rename, commit-record creation, rollback cleanup, and journal cleanup.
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
- Combined latest matrix run (including the transaction prototype and crash-boundary tests): https://github.com/coolboysalam/OrcaSlicer-Persian-Help/actions/runs/49089215562
- Both Windows Server 2022 and 2025 runners passed the create/read/lock, transaction, crash-boundary, and namespace harness.
- Both runners compiled the harness, passed the Win32/native parameter diagnostic, and passed the isolated namespace tests.

## Important limitations

- `NtSetInformationFile` is a Native API exported by `ntdll.dll`; it is not the ordinary documented Win32 application API. Its user-mode compatibility must be treated as a platform dependency and tested on the actual supported Windows client versions. Do not silently fall back to path-based mutation if the call fails.
- `HandleRelativeCatalogTransaction` is an isolated prototype, not yet integrated into `NativeCatalogTransaction` or `PrivilegedHelper`.
- Its CI test injects a test record factory; production must supply records from `LocalAuthenticatedRecordStore` and independently verify the release manifest. The test record factory is not a production authentication implementation.
- A separate handle-relative recovery executor is still required; the classifier and fault-injection tests do not themselves recover interrupted transactions.
- The existing transaction still uses path-based `File.Replace`, `File.Delete`, and path reopens. It is not safe to activate for elevated writes.
- `PrivilegedHelper.Main` intentionally returns `NotReady (50)`. Keep Install and Restore disabled.
- A successful isolated rename test is not proof of complete installer security, crash consistency, or production readiness.

## Next mandatory work

1. Complete Windows client compatibility testing (Windows 10 and 11 disposable VMs) for the Native API calls and filesystem behavior.
2. Implement a handle-relative recovery executor for every classified state, with authenticated journal/commit verification and idempotent restart tests.
3. Add transaction recovery tests for process termination after each namespace mutation and preserve evidence on ambiguous states.
4. Integrate only after the transaction and ACL boundary are independently reviewed; keep helper fail-closed until then.
5. Complete signing, trusted-manifest pinning, and the production release gate.
