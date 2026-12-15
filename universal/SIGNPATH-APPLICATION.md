# SignPath Foundation application — draft, not submitted

Project: OrcaSlicer Persian Help Universal V4
Maintainer: Omid Taheri (https://github.com/coolboysalam)
Repository: https://github.com/coolboysalam/OrcaSlicer-Persian-Help
Development branch: universal-v4
License: AGPL-3.0-only for authorized project contributions; third-party provenance review pending.

## Description
An unofficial Windows desktop localization utility that provides Persian help and tooltips while retaining English menus in OrcaSlicer. It supports version-specific catalogs, backup and restoration. Microsoft Store installations are excluded. Distribution is intended to be free of charge.

## Signing scope
Only reviewed project-built Windows helper, launcher and installer binaries. No signing of upstream OrcaSlicer executables. Current prototypes are unsigned and not production-ready.

## Eligibility blockers
Foundation terms require an existing release in the form intended for signing, open-source components, and a signing policy linked from the project home and download pages. Do not claim a released Universal V4 installer or complete provenance until verified. GitHub MFA is maintainer-confirmed; SignPath MFA remains pending. Contact email must be supplied by maintainer directly.

## Integration
Official action: https://github.com/SignPath/github-action-submit-signing-request
After acceptance configure organization ID, project slug, signing policy slug, artifact configuration slug, and a least-privilege CI API token in protected GitHub secrets. Pin reviewed action revisions. Submit the same-run upload-artifact ID, require manual approval, retrieve signed output, verify signer and timestamp, then hash signed bytes. Follow SIGNPATH-BUILD-PLAN.md. No live signing workflow enabled before approval and production security gates.

Terms: https://signpath.org/terms
Application: https://signpath.org/apply.html
