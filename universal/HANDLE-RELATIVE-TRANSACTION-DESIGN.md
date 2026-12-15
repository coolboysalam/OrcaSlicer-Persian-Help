# Handle-relative catalog transaction design

Status: DESIGN / PROTOTYPE ONLY. This document defines the next implementation boundary. It does not authorize elevated installation or enable the helper.

## Scope

Replace the path-based mutation sequence in `NativeCatalogTransaction.Execute` with operations anchored to retained directory handles. The production helper remains fail-closed until this design is implemented, crash-tested, ACL-reviewed, and independently reviewed.

## Namespace API now available

`HandleRelativeNamespace` currently provides:

- Full ancestry pinning and directory identity revalidation.
- Relative `NtOpenFile` with `FILE_OPEN_REPARSE_POINT` and `FILE_NON_DIRECTORY_FILE`.
- Relative `NtCreateFile` using `FILE_CREATE` for create-new semantics.
- Write-through data flush with `FileStream.Flush(true)`.
- Relative bounded read-back.
- Relative rename with no replacement.
- Identity-checked relative deletion.
- Exclusive lock acquisition using `FILE_OPEN_IF` and share mode zero.

These methods are experimental and only exercised in the isolated test harness. They are not yet a complete transactional storage abstraction.

## Required transaction layout

All catalog transaction files live in the catalog's already-validated parent directory and are addressed only by validated leaf names:

- Target: `OrcaSlicer.mo`
- Persistent first-install backup: `OrcaSlicer.mo.universal-<version>.previous`
- Backup digest: backup leaf plus `.sha256`
- Exclusive lock: `OrcaSlicer.mo.universal.lock`
- Active journal: `OrcaSlicer.mo.universal.journal`
- Per-transaction staging: `OrcaSlicer.mo.<token>.stage`
- Per-transaction rollback: `OrcaSlicer.mo.<token>.rollback`
- Per-transaction commit record: `OrcaSlicer.mo.<token>.commit`

Tokens are cryptographically random lowercase 128-bit hex. All record contents are bounded and authenticated with the local DPAPI-protected HMAC key. The release payload itself must still be verified against an embedded publisher-controlled manifest pin; the local HMAC is not a publisher signature.

## Commit protocol

1. Open and retain the parent directory and its ancestry. Reject reparse points and unsupported volumes.
2. Acquire the per-catalog lock relative to that directory. The handle is opened with share mode zero and held until the transaction exits.
3. Open the catalog relative to the retained directory handle. Verify regular-file type, one hard link, stable identity, bounded size, and SHA-256.
4. Verify an existing backup pair through relative reads, or create the backup and digest with create-new semantics and flush both before proceeding. Never overwrite an existing backup. If a crash leaves only the backup, repair the missing digest only when the backup hash equals the still-unchanged target hash.
5. Write and flush the authenticated journal. It binds version, token, original hash, and next hash. No paths are stored in the journal.
6. Create the stage file with create-new semantics, flush it, and verify its identity and hash by reopening it relative to the retained directory.
7. Rename target to rollback using handle-relative no-replace semantics.
8. Rename stage to target using handle-relative no-replace semantics.
9. Reopen target relative to the retained directory and verify identity, type, link count, size, and full hash.
10. Create and flush the per-token authenticated commit record. A commit record is written only after target verification succeeds.
11. Delete rollback by its verified identity. Delete the journal last. Preserve the commit record for audit and recovery classification.

No path-based `File.Replace`, `File.Move`, `File.Delete`, or path reopen may appear in the elevated mutation path.

## Crash-state classification

The recovery classifier must accept only exact, authenticated combinations:

| State | Target | Stage | Rollback | Commit record | Recovery |
|---|---|---|---|---|---|
| Journaled, no stage | original | absent | absent | absent | remove journal only after authenticating it and verifying original |
| Prepared | original | next | absent | absent | remove stage after verifying original |
| Original moved | absent | next | original | absent | restore rollback to target |
| Target removed during rollback | absent | absent | original | absent | restore rollback to target |
| Replaced, not committed | next | absent | original | absent | quarantine next, restore original, verify, then remove quarantine |
| Committed, cleanup pending | next | absent | original | valid | verify next, remove rollback, then journal |
| Clean | next | absent | absent | valid | no recovery |
| Any inconsistent/tampered combination | any | any | any | invalid/mismatched | stop and preserve all evidence |

Missing files must be distinguished from access-denied, sharing-violation, and I/O errors. An unreadable sidecar is never treated as absent.

## Rollback and recovery invariants

- Recovery itself uses the same retained directory handles and no-replace operations.
- Before restoring, authenticate the journal and commit record and verify every file's identity, link count, and hash.
- If target is absent and stage still contains the next payload, restore rollback to target only if target leaf is still absent; then delete the verified stage.
- If target contains the uncommitted next payload, delete it by its verified identity, then restore rollback to target. If recovery is interrupted after deleting the target, the target-removed state is explicitly classified and the next recovery attempt restores rollback.
- Verify the original hash after every restore before deleting the journal.
- If any state is ambiguous, do not clean up, overwrite, or guess. Preserve journal, stage, rollback, and commit evidence for manual review.
- Fault-injection tests must terminate at every durable boundary and prove idempotent restart behavior.

## Validation gates

1. Unit tests for NTSTATUS mapping, create-new collision, exclusive lock contention, identity/link checks, bounded reads, durable flush, and no-replace rename.
2. Crash tests after each backup write, stage flush, journal flush, target-to-rollback rename, stage-to-target rename, target verification, commit flush, rollback deletion, and journal deletion.
3. Recovery tests for every state in the table, corrupted HMAC, wrong version/token/hash, unexpected extra files, access denied, sharing violations, and disk-full conditions.
4. Windows 10 and 11 client testing on NTFS; unsupported filesystems must fail closed.
5. ACL/ownership review for Program Files target, backup, journal, lock, and sidecars.
6. Trusted release manifest pin and publisher code-signing verification.
7. Independent security review before changing `PrivilegedHelper.Main` from `NotReady (50)`.

## Prototype implementation status

`HandleRelativeCatalogTransaction.cs` now implements the forward commit sequence with the handle-relative namespace API. Its isolated CI harness verifies a successful transaction and injects interruptions after backup creation, journal creation, stage flush, moving the original to rollback, moving stage to target, commit-record creation, rollback cleanup, and journal cleanup. It also verifies repair of an interrupted backup/digest pair only when the backup matches the still-unchanged catalog.

The CI harness supplies a deliberately simple test record factory. It does not prove production HMAC integration. The production call site must supply `LocalAuthenticatedRecordStore.Create` through an adapter and verify authenticated records during recovery. The recovery executor itself has not yet been implemented.

## Prototype implementation status

The forward prototype is implemented in `HandleRelativeCatalogTransaction.cs`. The recovery prototype is implemented in `HandleRelativeCatalogRecovery.cs`; it verifies the journal and commit through an injected record-verifier callback, classifies the exact file/hash state, and performs only handle-relative operations. Rename and delete now verify the expected content on the exact handle used for the namespace mutation; the forward transaction keeps the installed target open against writers while committing and cleaning up. The CI test uses a fixed test-only HMAC key with the real `AuthenticatedTransactionRecord` codec. Production must inject `LocalAuthenticatedRecordStore.Verify` backed by DPAPI and must not use the test key.

Cross-runner CI currently exercises successful installation, interrupted backup repair, each principal forward crash boundary, all recoverable journal states, and a second interruption during rollback recovery. Latest run: https://github.com/coolboysalam/OrcaSlicer-Persian-Help/actions/runs/49089495375

The fault-injection callbacks simulate exceptions at durable boundaries; they are not yet hard process-termination or power-loss tests. Windows Server runners are not a substitute for Windows 10/11 client validation.

## Current release posture

The helper remains disabled. The path-based `NativeCatalogTransaction` and `TransactionRecovery.RecoverAuthenticatedPrototype` are not acceptable elevated mutation paths. The current isolated namespace tests are necessary but not sufficient for production.
