# OrcaSlicer 2.5.3 Persian Help — RC1 Candidate Build

Date: 2026-12-13

## Artifact

Locally generated review bundle: `OrcaSlicer_2.5.3_Persian_Help_RC1_Candidate.zip`

MO SHA-256:
`45fbc25699d402b204c383eba6f044191365a15dddbc15771e1e3f373d8153e9`

## Build inputs

- 2.5.0 V3.5 fallback catalog and 802-entry Persian translation map.
- Five added Persian tooltip translations confirmed against exact v2.5.3 upstream source files.
- Version-specific 2.4.2 and 2.5.0 archives remain unchanged.

## Build validation

- 807 translated descriptions included.
- 5/5 added descriptions matched to upstream v2.5.3 source.
- Placeholder parity: PASS.
- Bidi-control scan: PASS.
- GNU MO raw round-trip: PASS.
- Python GNUTranslations read-back: PASS.
- 1,338 non-header baseline catalog entries preserved.
- Selected English UI labels remain unchanged.
- No new line-break mismatches in the five added descriptions.

## Known inherited condition

The 802-entry V3.5 translation set contains 64 source/translation newline-count differences. They were inherited unchanged and were not silently rewritten during this build. They require a separate content review before stable release.

## Release status

**RC1 review candidate only — not a stable release and not an installer.**

Pending:
1. Full upstream source audit beyond the four changed tooltip-bearing source files.
2. Human review of inherited newline differences.
3. Visual validation in a clean, separate OrcaSlicer 2.5.3 portable installation.
4. Only after those pass, prepare the final distributable installer/package.
