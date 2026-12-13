# OrcaSlicer 2.5.3 Persian Help — RC1 Validation Record

Date: 2026-12-13
Candidate: `OrcaSlicer_2.5.3_Persian_Help_RC1_Candidate.zip`
Base: OrcaSlicer 2.5.0 Persian Help V3.5

## Build and static validation

- Persian description entries: 807 (802 inherited + 5 2.5.3 additions).
- All five added descriptions were found in the exact upstream v2.5.3 source tree.
- Placeholder parity: PASS.
- Bidi control-character scan: PASS.
- GNU MO raw round-trip: PASS.
- GNU gettext read-back: PASS.
- Baseline fallback catalog entries preserved: 1,338.
- SHA-256 of candidate MO: `45fbc25699d402b204c383eba6f044191365a15dddbc15771e1e3f373d8153e9`.

## Manual acceptance

The project owner confirmed the RC1 test on their installed OrcaSlicer copy. This is recorded as owner acceptance of the candidate, not as an independently reproducible VM test. No detailed screenshots or per-tooltip checklist were supplied.

## Known limitations

- 64 inherited V3.5 source/translation newline-count differences remain unchanged. The five new 2.5.3 entries have no newline-count differences.
- The full inherited 802-key set has not yet been audited against the complete v2.5.3 upstream source diff.
- This candidate replaces only the language catalog. It is not the Universal V4 installer and does not enable privileged Install/Restore.
- Universal V4 production release remains blocked by `PRODUCTION-RELEASE-GATE.md`.

## Decision

**RC1 catalog accepted for continued release-candidate packaging. Not a stable or installation-capable Universal V4 release.**
