# SignPath Foundation eligibility assessment

Assessment date: 2026-12-12
Repository: https://github.com/coolboysalam/OrcaSlicer-Persian-Help
Maintainer stated identity: individual maintainer, Omid Taheri
Distribution intent: free and public open-source project
Decision: NOT READY TO APPLY — licensing and release-provenance blockers remain.

## Facts verified from this repository

- The root README identifies Omid Taheri / GitHub account coolboysalam as maintainer.
- The root README describes an unofficial Persian tooltip/help translation package for Windows OrcaSlicer.
- The root README explicitly states that the project is not officially affiliated with OrcaSlicer and that upstream rights and licenses remain applicable.
- No root LICENSE file was found during this assessment.
- The repository contains translation catalogs/payloads, installers, scripts, GUI prototypes, native helper source, and CI/build workflows. Their authorship and applicable license must be inventoried separately before declaring that every component is under an OSI-approved license.
- The upstream OrcaSlicer README declares AGPL-3.0. This does not by itself establish the license of every separately authored translation, asset, or tool in this repository.

## SignPath Foundation requirements relevant to this project

The Foundation requires an OSI-approved license for all components and no proprietary code. It requires the project to be actively maintained, already released in the form to be signed, and documented. Its certificate is issued to SignPath Foundation, not to the individual maintainer. Only binaries built from the project's own source may be signed. The project must publish a code-signing policy, identify team roles, state its privacy behavior, and provide verifiable CI provenance. Every release signing request is subject to manual approval.

Official policy: https://signpath.org/terms
Official application: https://signpath.org/apply.html
Upstream license statement: https://github.com/OrcaSlicer/OrcaSlicer/blob/main/README.md

## Blocking questions — do not assume answers

1. Which files are original works created by the maintainer, and which are copied, adapted, generated from, or derived from OrcaSlicer or other third-party projects?
2. Which license applies to each translation catalog, source string, script, native helper, installer, icon, image, and other asset?
3. Does the maintainer own or have permission to license every original component under an OSI-approved license?
4. Is the intended license for modifications/derivative components compatible with upstream AGPL-3.0 obligations? This needs a component-level review; do not apply AGPL-3.0 indiscriminately to all files.
5. Does the current release process build the exact binaries to be signed from this repository with verifiable origin? Beta 6 Prototype acceptance tests are not evidence of production install/restore readiness.

## Safe next steps

- Create a file inventory with provenance and copyright owner for each distributable component.
- Inspect existing package archives and generated catalogs; identify embedded upstream material and third-party assets.
- Decide licenses only for components the maintainer is entitled to license.
- Add a root LICENSE and per-directory notices only after that decision.
- Add the required code-signing policy to README only after the project satisfies the requirements and has been accepted.
- Publish a documented, free release built from the repository and review CI provenance.
- Submit the SignPath Foundation application only after all blocking questions are resolved.

## Safety boundary

Do not claim SignPath eligibility or submit an application yet. Do not add a blanket LICENSE or claim the entire repository is AGPL-3.0 based only on the upstream project's license. Keep privileged Install and Restore disabled until the separate production security release gate is satisfied.
