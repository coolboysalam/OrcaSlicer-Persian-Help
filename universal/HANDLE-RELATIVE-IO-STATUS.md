# Handle-relative I/O prototype — status

Status: EXPERIMENTAL / BLOCKED. This code is not connected to the privileged helper or installer and must not be used for production writes.

## Current branch

`step-7-42-handle-relative-io`

## Implemented prototype

- Opens and retains source and destination directory handles.
- Rejects directory reparse points.
- Opens source files with `DELETE` access and `FILE_FLAG_OPEN_REPARSE_POINT`.
- Rejects files with multiple hard links using the existing handle identity validator.
- Checks the caller-provided expected file identity before mutation.
- Uses `SetFileInformationByHandle(FileRenameInfo)` with a destination directory handle and a simple relative leaf name.
- Uses `SetFileInformationByHandle(FileDispositionInfo)` for identity-checked deletion.
- Includes an isolated Windows CI harness for rename, collision, wrong-identity, traversal, hard-link and delete cases.

## Current validation result

The code compiles with the .NET Framework 4 compiler on Windows Server 2025 GitHub Actions. The runtime rename test still fails with Win32 error 87 (`ERROR_INVALID_PARAMETER`) in `SetFileInformationByHandle`. Earlier attempts also exposed path-form and buffer-size mistakes; the latest attempt reserves the fixed structure plus the variable name payload, but the runtime failure remains.

Latest checked CI run: https://github.com/coolboysalam/OrcaSlicer-Persian-Help/actions/runs/49087281883

## Safety decision

- Do not wire this prototype into `PrivilegedHelper`.
- Do not enable Install or Restore.
- Do not remove the existing path-based safeguards.
- Continue with a minimal Windows-native reproduction that records the exact `FILE_RENAME_INFO` bytes, handle access/share masks, filesystem type and Windows build. Compare the documented same-volume relative rename forms before adapting the transaction layer.
- Keep ambiguous failures fail-closed and preserve transaction evidence.

A successful compile is not proof of correct namespace behavior or production security.
