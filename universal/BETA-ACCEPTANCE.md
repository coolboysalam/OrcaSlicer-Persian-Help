# Universal V4.0 Beta 1 — acceptance checklist

Status: preview only; not a production release.
Baseline CI: run 48892604673 (success).

## Windows acceptance
Test on Windows 10 and 11 using disposable installations or a VM.
For each OrcaSlicer version 2.4.2, 2.5.0, 2.5.1, 2.5.2, 2.5.3:
- Record actual executable ProductVersion and English catalog path.
- Verify auto-detection and custom path selection.
- Verify English/Persian UI and RTL rendering.
- Confirm preview payload installation is rejected.
- Verify unsupported version is rejected.
- Confirm running OrcaSlicer is not modified.
- Verify protected directory access message.
- After catalog audit and explicit approval, test install, reinstall, restore and English UI preservation.
- Record original and restored SHA256, screenshots and errors.

## Release blockers
- Manual tooltip and catalog audit; confirm actual upstream catalog location.
- Trusted manifest signing certificate and signed release assets.
- Trusted EXE code signing and license review.
- Safe privileged installation design; no elevation of mutable scripts.
- Online update and downgrade integration tests.
- No production release until all blockers resolved.

The current preview is unsigned. Do not bypass Windows security warnings.

## Beta 4 practical acceptance — 2026-12-12

Maintainer Omid Taheri reported successful practical Install and Restore on the Windows desktop OrcaSlicer 2.5.3 installation. The screenshot also confirms Persian GUI rendering and version detection. Online status Persian encoding was defective and a UTF-8 BOM fix was committed; retest remains pending. Other versions, Windows version, UAC behavior and detailed hash verification were not independently confirmed by this report. This is beta acceptance evidence, not stable release approval.
