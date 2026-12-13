# Universal V4 Production Release Gate

Status: BLOCKED — prototype only. Do not enable privileged install or restore.

## Verified current source conditions

- `PrivilegedHelper.Main` validates the command and administrator token, then returns `NotReady (50)`. No privileged catalog write is enabled.
- An isolated `LocalAuthenticatedTransactionAdapter` now connects the handle-relative transaction/recovery prototypes to a DPAPI CurrentUser key in LocalAppData. Its CI integration tests pass on Windows Server 2022 and 2025, including key owner/DACL, ACL-tamper, hard-link, and cross-Windows-user DPAPI isolation checks. It is not called by `PrivilegedHelper` and does not authorize an elevated write.
- The key-store currently assumes the elevated helper runs under the same Windows user profile as the GUI. A run-as-different-user flow is not supported or validated.
- `HelperLaunchPolicy.ApprovedHelperSha256` is empty; helper launch authorization must fail closed.
- `TrustedManifestResolver.ProductionManifestSha256` is empty; production manifest resolution must fail closed.
- `Launch-Universal.exe` currently starts `Launch-Preview.ps1` with the `runas` verb. This is preview behavior, not an approved production GUI-to-helper elevation flow.
- The successful Beta 6 Prototype acceptance tests cover install of the prototype, GUI startup, version detection, language switching/persistence, and hidden console only. They do not prove production install/restore or UAC helper security.

## Mandatory blockers before enabling Install/Restore

1. Confirm the scope and compatibility of the repository's declared root AGPL-3.0 license for every distributed component; complete component-level rights review. Establish a production signing identity and controlled private-key custody. Never put a private key in the repository or CI logs.
2. Sign the release manifest and helper; pin the approved public certificate/key and helper digest in a controlled release build.
3. Replace preview elevation with a non-elevated GUI and a narrowly scoped, authenticated helper invocation. Elevate only the helper, not PowerShell or the GUI.
4. Bind authorization to the exact operation, supported OrcaSlicer version, canonical installation path, catalog identity, and verified payload/backup. Reject arbitrary paths and caller-supplied hashes.
5. Make the privileged transaction use verified handles and protected directory handles through the final write/replace; avoid path re-open TOCTOU gaps.
6. Complete durable journal ordering, recovery authentication, rollback verification, and safe handling of every crash state. Ambiguous states must fail closed and preserve evidence.
7. Test on disposable Windows VMs with standard-user and administrator accounts, UAC accept/cancel, ACL/reparse/hard-link attacks, process races, all five supported versions, install/restore/reinstall, and forced termination at every transaction boundary.
8. Verify installer and helper signatures, hashes, artifact contents, reproducible release metadata, and publish a signed release with checksums.

## Release criteria

Install/Restore remain disabled until every blocker has a reviewed implementation and passing CI plus manual VM test evidence. A successful prototype build is not production authorization.
