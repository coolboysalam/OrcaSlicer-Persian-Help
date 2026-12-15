# Universal V4 Beta 5 release gate

## Scope
Five exact desktop catalog versions: 2.4.2, 2.5.0, 2.5.1, 2.5.2, 2.5.3.
Microsoft Store remains unsupported for writes. Native helper remains disabled and excluded from installer.
Maintainer-reported practical acceptance applies only to Beta 4 desktop 2.5.3.

## Evidence
CI 48953580010 passed UAC exception tests.
CI 48953636307 passed compilation of helper launch policy.
Binary trust regression run 48953680407 was pending at review.

## Blocking issues
- Existing Beta 4 launcher elevates the entire PowerShell GUI, including custom path selection and online operations. Do not treat this as a safe production fallback.
- Native helper has no approved production binary or manifest pin and does not execute transactions.
- Path-based checks do not establish a race-free privileged write boundary.
- Recovery classification is not a durable recovery journal.
- Authenticode signing, license review and manual tooltip acceptance remain open.

## Distribution decision
Prepare a separate read-only Beta 5 diagnostic preview first, running GUI as normal user, with install, restore and online apply disabled. Do not label it an installation-capable release. Keep existing Beta 4 artifact unchanged.
An installation-capable Beta 5 requires a reviewed privilege boundary and successful Windows acceptance. Do not publish a stable release or package the disabled native helper as an operational component.

## Acceptance
Verify language persistence, detection, catalog and backup status, help counts, maintainer credit, repository link and read-only behavior. Test Windows 10/11 and alternate credentials separately. Record artifact hash and exact CI run.
