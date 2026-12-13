# Universal V4 Release Candidate Readiness

Review date: 2026-12-13
Branch: `step-7-42-handle-relative-io`

## Decision

**No new Universal V4 release candidate can be built from this branch yet.** The current branch contains installer and diagnostic source code, but the catalog payloads and generated preview manifest required by the Inno Setup definitions are not present. Do not tag or publish a new installer from this branch until the missing inputs are supplied and audited.

## What is present

- Existing downloadable archives:
  - `packages/OrcaSlicer_2.4.2_Persian_Help_V2_698_AutoInstall.zip` — 366,363 bytes.
  - `packages/OrcaSlicer_2.5.0_Persian_Help_V3.5.zip` — 477,946 bytes.
- Universal V4 GUI, detection, installer scripts, prototype helper source, and release-gate documentation.
- Mock named-pipe transport acceptance: maintainer-reported 14/14 pass; Windows Server 2022/2025 CI run 49105549834 passed.

## Concrete packaging blockers found in the branch

1. `universal/manifest.json` marks 2.4.2 and 2.5.0 as `pending-integration`, and 2.5.1–2.5.3 as `pending-audit`. It is not a release manifest.
2. `universal/payloads/` does not exist. No versioned `OrcaSlicer.mo` release payloads are committed in this branch.
3. `universal/gui-candidate/` does not exist. No audited GUI-only candidate catalogs or their audit reports are committed.
4. `universal/manifest-preview.json` is absent, although `Beta6Prototype.iss` and `Universal.iss` expect it.
5. `Universal.iss` references `Test-ManifestSignature.ps1` and `Launch-Universal.exe`; neither file is present in the branch tree. Inno Setup compilation would therefore fail as currently written.
6. `build_preview.py` expects legacy payload `payloads/2.5.0/OrcaSlicer.mo` and version POT files. Those inputs are absent, so the preview catalog build cannot run from this checkout.
7. `PRODUCTION-RELEASE-GATE.md` remains BLOCKED. The privileged helper is intentionally fail-closed and returns `NotReady (50)`. Install/Restore must not be enabled or represented as production-ready.

## Shortest safe route to a usable deliverable

1. Restore or provide the audited source catalogs/POT files and exact upstream source snapshots needed to build each target version.
2. Build the 2.5.3 catalog first; run placeholder, upstream-key, shared-label and manual tooltip audits. Do not infer readiness from the translation JSON alone.
3. Generate and review the manifest and SHA-256 inventory from the built artifacts.
4. Produce a **read-only diagnostic preview** first if the installer source references and launch path are repaired. Keep Install, Restore and online Apply disabled.
5. Treat installation-capable Universal V4 as a separate release. It remains blocked until the privilege-boundary, signing, licensing and Windows client acceptance requirements in `PRODUCTION-RELEASE-GATE.md` are met.

## Release integrity rule

Do not replace either existing archive, do not claim support for versions whose payloads have not been audited, and do not publish a stable release based only on passing mock IPC tests.
