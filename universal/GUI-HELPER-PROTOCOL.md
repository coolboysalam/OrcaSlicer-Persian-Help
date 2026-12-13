# GUI-to-privileged-helper protocol — design gate

Status: DESIGN ONLY. No production helper launch, named pipe, elevation, install, or restore is enabled by this document.

## Objective

Keep the bilingual WinForms GUI in the interactive user's unelevated session. If a protected installation eventually requires elevation, only a separately installed, signed, narrowly scoped helper may perform the privileged operation. The GUI must never elevate PowerShell, the GUI process, a script, or a user-selected executable.

## Current enforced state

- `Universal-GUI.ps1` hard-disables Install, Restore, and online Apply.
- The legacy direct catalog write path returns before reaching its old implementation.
- `Invoke-HelperOperation` returns `NotReady (50)`; it does not launch a process.
- `HelperLaunchPolicy.ApprovedHelperSha256` is empty, so helper screening fails closed.
- `PrivilegedHelper.Main` returns `NotReady (50)` after validating the operation and administrator token.
- No production manifest digest or signing identity is pinned.

These conditions must remain true until the release gates below are independently reviewed and met.

## Proposed trust and invocation model

1. **GUI identity:** GUI runs unelevated as the signed-in interactive user. It detects installations and presents status only. It never writes to a protected OrcaSlicer directory.
2. **Helper provenance:** Helper is installed under a protected Program Files directory by a signed installer. The helper file, parent directories, ACLs, reparse-point state, signer chain, and pinned release digest are verified before any launch. A missing/invalid pin is a hard stop.
3. **Fixed request schema:** Request contains only a protocol version, operation enum (`install` or `restore`), fixed installation selector (`desktop-default`), supported OrcaSlicer version, a one-time request identifier, and a digest of the signed manifest/payload or verified backup. No arbitrary path, script, URL, command line, or caller-provided trust root is accepted.
4. **Canonical resolution in helper:** Helper independently resolves the supported machine installation from trusted machine-level state. It does not trust GUI-supplied paths, HKCU overrides, environment variables, or GUI-provided hashes as authority. It rechecks version, catalog identity, ACLs, reparse points, hard links, payload/backup digest, and manifest signature itself.
5. **Authenticated IPC:** Prefer a local named pipe with an explicit restrictive DACL (SYSTEM, Administrators, and the initiating user's SID only), a random per-request nonce, strict message length limits, and a single request/response. The helper obtains the client token from the pipe, impersonates only long enough to inspect the caller SID/session, then reverts before privileged work. Reject remote clients, unexpected SIDs, duplicate/replayed nonces, malformed messages, and multiple requests on one connection.
6. **No confused deputy:** Helper accepts only the fixed operation and selector allowlist. It must not act on behalf of a different user, accept alternate credentials, or follow a destination selected by the GUI. Any request mismatch is rejected before touching catalog state.
7. **Transaction boundary:** The helper opens protected directory handles and uses the handle-relative transaction/recovery engine through the final replacement and cleanup. No path-based fallback is allowed. Journal, backup, stage, rollback, and commit evidence are authenticated and durable; ambiguous states stop with evidence preserved.
8. **Response:** Return a bounded, versioned response containing request ID, operation, status enum, and a safe diagnostic code. GUI maps known codes to Persian/English text. GUI never interprets process exit code 0 alone as proof that the expected catalog was committed; it refreshes and verifies catalog state independently.
9. **Cancellation:** UAC cancellation is reported as cancellation (1223), not success. No retry loop or automatic elevation prompt is allowed.
10. **Audit:** Record timestamp, request ID, operation, resolved installation version, signer/digest identifiers, result code, and before/after catalog hashes. Do not log secrets, DPAPI material, full payload contents, or arbitrary user-controlled strings.

## Frozen response schema (protocol v1)

The response is a single flat UTF-8 JSON object, framed with a four-byte little-endian unsigned byte length. The maximum encoded frame is 16 KiB. No trailing bytes, additional requests, nested values, or duplicate properties are permitted.

Exactly these five properties are required:

| Property | Type | Rule |
|---|---|---|
| `protocolVersion` | integer | Must equal `1`. |
| `requestId` | string | Canonical lowercase or uppercase GUID in `D` format; must equal the request ID. |
| `operation` | string | Must exactly echo the accepted request operation: `install` or `restore`. |
| `status` | string | One of `accepted`, `rejected`, `completed`, `cancelled`, `failed`, or `not-ready`. |
| `diagnosticCode` | string | Stable allowlisted code; never free-form text. |

Initial diagnostic-code allowlist:

- `none`: no additional diagnostic.
- `invalid-request`: request schema or framing rejected.
- `unauthorized-client`: caller SID/session policy rejected.
- `replay-detected`: request identifier or nonce already consumed.
- `unsupported-installation`: canonical machine installation not eligible.
- `unsupported-version`: product version is outside the supported allowlist.
- `artifact-verification-failed`: signed manifest, payload, or backup validation failed.
- `transaction-not-ready`: production transaction engine is not enabled.
- `cancelled-by-user`: explicit cancellation, including UAC cancellation.
- `operation-timeout`: bounded operation deadline expired.
- `internal-error`: generic failure; sensitive exception details remain in protected local diagnostics only.

The GUI must verify the response protocol version, request ID, operation echo, status, and diagnostic code against strict allowlists. It maps the stable diagnostic code to localized Persian/English text. It must not display or execute server-supplied free-form text. A response with any missing, extra, duplicate, malformed, or mismatched field is a protocol failure. A status of `accepted` is not proof of completion; only a subsequent independently verified catalog state can establish successful installation or restore.

The mock response currently used by `MockNamedPipeTransportTests.cs` is a transport smoke-test payload and is not yet a conforming protocol-v1 production response. This section freezes the target schema; implementation and negative tests are a separate next task. No production client/server is authorized by this schema.

## Rejected approaches

- Elevating the entire GUI or PowerShell host.
- Passing arbitrary file paths, script blocks, URLs, or payload locations to an elevated process.
- Trusting only a GUI-side hash check followed by a path-based helper launch (TOCTOU).
- Treating parent PID as sole caller authentication.
- Allowing network access or online update download inside the elevated helper.
- Falling back from handle-relative operations to `File.Replace`, `File.Delete`, or path reopens.
- Treating UAC cancellation, timeout, malformed response, or missing audit record as success.

## Required implementation sequence

A. Freeze and review the request/response schema and threat model.
B. Implement a small IPC transport with parser fuzzing, length limits, nonce replay tests, pipe DACL tests, remote-client rejection, and client-token SID/session checks. It must be testable with a non-privileged mock server first.
C. Implement helper-side authorization independently of the GUI, including signer/manifest pinning and canonical installation resolution.
D. Add signed helper provenance verification and race-resistant launch/open behavior; a pre-launch hash screen alone is not sufficient.
E. Connect the GUI to the mock protocol while the real helper remains `NotReady (50)`.
F. Only after independent review and disposable-VM tests, connect the signed helper to the authenticated transaction engine. Keep production enablement as a separate explicit release decision.

## Acceptance matrix

- Standard user, local administrator, and alternate-user UAC scenarios.
- UAC accept, cancel, timeout, helper crash, GUI crash, and machine restart.
- Wrong SID/session, remote pipe client, stale/replayed nonce, malformed/oversized messages, unknown protocol version, duplicate request ID, and unexpected response.
- Helper missing, unsigned, wrong signer, wrong digest, writable parent directory, reparse point, and binary replacement race.
- Unsupported OrcaSlicer version, Store installation, ambiguous installation discovery, catalog replacement between scan and apply, changed backup, and payload/manifest mismatch.
- Every transaction crash boundary and recovery state on disposable Windows 10/11 VMs.
- Verify that all failure cases preserve the catalog and leave Install/Restore disabled.

## Release gate

This document does not authorize implementation shortcuts or production activation. Install, Restore, and online Apply remain disabled until all mandatory items in `PRODUCTION-RELEASE-GATE.md` pass independent security review, CI, and manual Windows client VM validation.
