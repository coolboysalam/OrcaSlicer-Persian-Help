# Universal V4 Release Candidate Readiness

Review date: 2026-12-13
Branch: `step-7-42-handle-relative-io`

## Decision

**The 2.5.3 RC1 language catalog has been built and accepted by the project owner for continued candidate packaging. Universal V4 installer release remains blocked.** The current branch still lacks the versioned payload layout and generated preview manifest required by the Inno Setup definitions. Do not tag or publish an installation-capable Universal V4 installer from this branch.

## What is present

- Existing downloadable archives:
  - `packages/OrcaSlicer_2.4.2_Persian_Help_V2_698_AutoInstall.zip` — 366,363 bytes.
  - `packages/OrcaSlicer_2.5.0_Persian_Help_V3.5.zip` — 477,946 bytes.
- Universal V4 GUI, detection, installer scripts, prototype helper source, and release-gate documentation.
- Mock named-pipe transport acceptance: maintainer-reported 14/14 pass; Windows Server 2022/2025 CI run 49105549834 passed.

## Concrete packaging blockers found in the branch

1. `universal/manifest.json` marks earlier versions as pending. The separately generated 2.5.3 RC1 catalog manifest is local to the candidate archive; it has not yet been integrated into the installer payload manifest.
2. `universal/payloads/` does not exist. The 2.5.3 RC1 MO exists in the candidate archive, but no versioned payloads are committed in the Universal installer tree.
3. `universal/gui-candidate/` does not exist. No audited GUI-only candidate catalogs or their audit reports are committed.
4. `universal/manifest-preview.json` is absent, although `Beta6Prototype.iss` and `Universal.iss` expect it.
5. `Universal.iss` references `Test-ManifestSignature.ps1` and `Launch-Universal.exe`; neither file is present in the branch tree. Inno Setup compilation would therefore fail as currently written.
6. `build_preview.py` expects legacy payload `payloads/2.5.0/OrcaSlicer.mo` and version POT files. Those inputs are absent, so the preview catalog build cannot run from this checkout.
7. `PRODUCTION-RELEASE-GATE.md` remains BLOCKED. The privileged helper is intentionally fail-closed and returns `NotReady (50)`. Install/Restore must not be enabled or represented as production-ready.

## 2.5.3 RC1 catalog status

- Candidate contains 807 Persian description entries (802 inherited + 5 v2.5.3 additions).
- Placeholder parity, bidi scan, MO raw round-trip and GNU gettext read-back passed.
- Owner confirmed the candidate test on an installed OrcaSlicer copy; see `ORCASLICER-2.5.3-RC1-VALIDATION.md`.
- 64 inherited newline-count differences remain; full 802-key upstream v2.5.3 diff audit and broader UI review remain outstanding.
- This is a catalog-only RC1, not a Universal installer.

## Shortest safe route to a usable deliverable

1. Restore or provide the audited source catalogs/POT files and exact upstream source snapshots needed to build each target version.
2. Build the 2.5.3 catalog first; run placeholder, upstream-key, shared-label and manual tooltip audits. Do not infer readiness from the translation JSON alone.
3. Generate and review the manifest and SHA-256 inventory from the built artifacts.
4. Produce a **read-only diagnostic preview** first if the installer source references and launch path are repaired. Keep Install, Restore and online Apply disabled.
5. Treat installation-capable Universal V4 as a separate release. It remains blocked until the privilege-boundary, signing, licensing and Windows client acceptance requirements in `PRODUCTION-RELEASE-GATE.md` are met.

## Release integrity rule

Do not replace either existing archive, do not claim support for versions whose payloads have not been audited, and do not publish a stable release based only on passing mock IPC tests.
