# Beta 5 privilege boundary

Status: design gate; existing Beta 4 launcher still elevates the GUI. Do not publish as stable.

- Run GUI, network checks, preferences and browsing as the interactive user.
- Prefer direct unelevated install for writable portable installations.
- For protected desktop installations, invoke a separately installed helper with only an operation enum and a fixed installation selector. Never accept arbitrary elevated destination paths, scripts, URLs or payloads.
- Resolve machine installation roots independently of HKCU, environment overrides and caller-provided registry values. Require protected Program Files paths and validate ACLs and reparse points along the entire path, including catalog, backup, lock and staging files. Reject ambiguous or unsupported layouts.
- Validate exact version and locally installed manifest/payload hashes again inside helper. No network or user-writable scripts in elevated helper.
- Keep online Apply disabled until a signed, independently verified update path is implemented.
- Return explicit exit codes; UAC cancellation is not success. Refresh GUI state after helper exits.
- Test ordinary user, administrator, alternate credentials, junctions/symlinks, writable directories, invalid selectors, concurrent operations and cancellation.
- Do not switch launcher to unelevated mode until the helper and GUI integration pass these gates. Existing unsigned preview is not a production security boundary.
