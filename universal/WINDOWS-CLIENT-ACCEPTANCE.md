# Windows client acceptance plan — privileged transaction prototype

Status: MANUAL TEST PLAN ONLY. The helper remains disabled and must continue returning `NotReady (50)` for an administrator. This plan does not authorize Install or Restore.

## Purpose

Validate the handle-relative namespace prototype, DPAPI CurrentUser behavior, and profile continuity on actual Windows client editions. GitHub-hosted Windows Server 2022/2025 runners are useful CI coverage but are not substitutes for Windows 10/11 client validation.

## Disposable test environments

Create clean VM snapshots for:

- Windows 10 22H2, fully patched, NTFS system volume.
- A currently supported Windows 11 client build, fully patched, NTFS system volume.

For each VM record edition, build number, architecture, filesystem, .NET Framework version, and whether Secure Boot / VBS is enabled. Do not use a production workstation or a real OrcaSlicer installation for destructive tests.

## Test sequence

1. Restore the clean VM snapshot and sign in as a standard local user.
2. Build the isolated harness using the same source list and compiler options as `.github/workflows/handle-relative-io-validation.yml`.
3. Run the native rename diagnostic and the complete isolated namespace/transaction/recovery harness.
4. Run `Test-DpapiCrossUser.ps1`. Confirm same-user persistence succeeds and the second local user cannot decrypt the copied DPAPI ciphertext.
5. Run `Test-HelperProcess.ps1` against the built helper as a standard user. Expected behavior: both install and restore return access denied (5); invalid selectors return 2.
6. Sign in as a local administrator and repeat the helper process test. Expected behavior: both install and restore still return `NotReady (50)`; no catalog or sidecar is changed.
7. Build the isolated harness and run the supplied same-user profile diagnostic from a standard-user PowerShell window:
   ```powershell
   cd .\\universal
   .\\Build-HandleRelativeHarness.ps1 -OutputPath "$env:TEMP\\HandleRelativeNamespaceTests.exe"
   .\\Test-SameUserUacProfile.ps1 -TestExecutable "$env:TEMP\\HandleRelativeNamespaceTests.exe"
   ```
   Approve the UAC prompt using the same account. The test compares SID, profile path, LocalAppData path, and DPAPI key identity between the normal and elevated child processes. It writes only a temporary diagnostic report and does not access or modify any OrcaSlicer catalog. Do not use alternate credentials.
8. Cancel a UAC prompt and confirm the GUI reports cancellation (1223), not success. No helper operation should occur.
9. Repeat the namespace tests with an existing OrcaSlicer installation copied into a disposable Program Files-like protected directory. Do not activate Install/Restore. Verify only the intended test directory is accessed.
10. Take a VM snapshot before hard-termination tests. Terminate the test process after each durable transaction boundary and reboot the VM. Verify recovery is idempotent and ambiguous evidence is preserved. Repeat with a simulated storage interruption only if the hypervisor can safely snapshot and restore the disk.

## Required observations

For each test record:

- Exact OS build and VM snapshot identifier.
- Test executable SHA-256 and source commit SHA.
- Exit code and full console output.
- Catalog SHA-256 before and after.
- Presence and hashes of backup, journal, stage, rollback, lock, and commit sidecars.
- DPAPI user SID, profile path, LocalAppData path, and key ID for standard and elevated same-user processes.
- Whether a restart recovered cleanly or stopped with evidence preserved.

## Pass criteria

- No reparse point, hard-link, ACL broadening, destination collision, or identity mismatch is accepted.
- No path-based mutation is introduced into the privileged transaction path.
- Same-user DPAPI reload succeeds; a different Windows user cannot decrypt the key.
- UAC cancellation is not treated as success.
- The administrator helper continues returning `NotReady (50)`; no real catalog write occurs.
- Every crash state either recovers to a hash-verified original/committed state or stops without deleting evidence.

## Explicit non-goals

- This plan does not validate production code signing, trusted-manifest pinning, GUI-to-helper authentication, or an approved release artifact.
- It does not authorize a live OrcaSlicer catalog replacement.
- It does not prove resistance to malware already running as the same Windows user.
- Windows Server CI success must not be reported as Windows 10/11 client acceptance.

## Release gate

Attach completed results from both client VM families to the release review. Keep `PrivilegedHelper.Main` fail-closed until all mandatory items in `PRODUCTION-RELEASE-GATE.md` have independent review and evidence.
