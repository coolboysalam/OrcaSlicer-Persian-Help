# Component provenance inventory — preliminary

Assessment ref: universal-v4
Repository tree inspected: 2026-12-12
Scope: tracked files in the recursive Git tree for branch universal-v4.
Purpose: prepare a component-level license and SignPath Foundation review.
This is a provenance triage, not a legal opinion and not a license grant.

## Repository-wide observations

- A root `LICENSE` file is present in the current branch and declares GNU AGPL version 3. This establishes the repository's declared license text, but does not by itself prove the maintainer has relicensing authority over every upstream-derived or third-party component.
- The root README describes the repository as an unofficial Persian tooltip/help package for OrcaSlicer, names Omid Taheri / coolboysalam as maintainer, and says upstream rights/licenses remain applicable.
- The upstream OrcaSlicer README declares AGPL-3.0. Its translation/contribution guidance says translations should change `msgstr`, preserve placeholders/newlines, and follow the localization guide.
- The repository contains two ZIP release packages, a 2.5.3 translation JSON whose `base` is 2.5.0, and a growing set of original-looking installer/GUI/native helper files.
- The archives were not unpacked in this assessment; their internal file-by-file notices and provenance remain unknown.
- Git history/blame and author declarations have not been exhaustively audited. File presence in this repository does not establish authorship or ownership.

## Preliminary component inventory

| Component / paths | Observed evidence | Preliminary provenance | License action |
|---|---|---|---|
| `universal/translations-2.5.3.json` | English source tooltip strings paired with Persian translations; base 2.5.0, target 2.5.3 | Persian translation text may be maintainer-authored; English source strings appear drawn from OrcaSlicer tooltip/config text | Treat as mixed/derivative until source commit and upstream license obligations are reviewed; do not blanket-license whole file independently |
| `packages/*.zip` | Two released archives for OrcaSlicer 2.4.2 and 2.5.0 | Mixed package; may contain catalogs, source strings, installers, scripts, upstream notices and generated files | Must unpack and inventory every member; preserve notices and identify any bundled upstream files |
| `universal/*.cs` | Native helper, transaction, path, ACL, manifest and recovery code | Likely project-specific implementation, but authorship and copied snippets not yet verified | Review git history, dependencies, code origins and contributor ownership before licensing |
| `universal/*.ps1` | GUI, install, detection, helper communication, signing and test scripts | Likely project-specific; imported snippets/dependencies not verified | Same source review; list dependencies and third-party snippets |
| `universal/*.py` | Catalog audits, manifest preparation, build scripts | Likely project-specific tooling; source/catalog dependencies may derive from upstream | Separate tool code from extracted source strings and generated catalogs |
| `universal/*.iss` | Inno Setup installer definitions | Project-specific packaging configuration; embedded assets/icons not inventoried | Check assets and Inno Setup license/redistribution terms; do not assume project license covers compiler |
| `README.md`, `RELEASE_NOTES.md`, `docs/*.md` | Project-specific documentation and attribution | Likely maintainer-authored, but may quote upstream documentation | Mark quoted/derived sections and retain citations/notices |
| `.github/workflows/*.yml` | CI workflow configuration | Likely project-specific automation | Review any copied workflow snippets and third-party actions; pin actions by immutable SHA for supply-chain hardening |
| `SHA256SUMS.txt`, `universal/manifest.json` | Hash list and version/policy metadata | Generated/project metadata | No independent copyright conclusion; hashes do not prove licensing or authenticity |
| Images, icons, fonts, other assets | No full asset inventory completed from this tree snapshot | Unknown | Inspect archive contents and build inputs before release |

## Upstream-derived material requiring special attention

1. OrcaSlicer English tooltip/configuration strings embedded as `msgid` or JSON keys.
2. Any source-code excerpts or generated catalog files copied from OrcaSlicer.
3. Any upstream icons, logos, images, fonts, screenshots or other resources inside the ZIP packages.
4. Any third-party dependencies or code snippets bundled with installer/GUI tools.

The upstream project declares AGPL-3.0 and its translation instructions apply to its own localization workflow. Whether each component here is a derivative work and what obligations attach depends on the exact source, packaging and distribution facts. Obtain a component-level legal review; do not infer that all files in this repository are automatically AGPL-3.0 or that all files can be relicensed by the maintainer.

## Required follow-up evidence

- Extract both ZIP archives and generate a SHA-256 inventory of every member.
- Record for every file: origin URL/repository, source commit/version, author/copyright holder, modifications, license and notice location.
- Inspect git history/blame for all source files and identify any contributions from other people.
- Enumerate Python/.NET/PowerShell/installer dependencies and their licenses.
- Identify all image/icon/font assets and their licenses.
- Compare English tooltip keys against exact upstream source versions and record source paths/commits.
- Determine whether the package includes any OrcaSlicer binary or only translation/tooling files.
- Confirm the maintainer has authority to license each original component and has permission for any third-party material.

## SignPath Foundation readiness

Current result: NOT READY TO APPLY.

Reasons:
- The root LICENSE declares AGPL-3.0, an OSI-approved license, but component-level scope, rights and compatibility for mixed upstream content have not been established.
- The archives are mixed-content and have not been unpacked for provenance review.
- Authorship and rights for all original and third-party components have not been established.
- The repository's release provenance and code-signing policy still require review.
- SignPath's current acceptance criteria must be reconfirmed at application time.

## Safe next action

Complete archive extraction and component-level provenance review first. Only then choose a license for components the maintainer is entitled to license, add notices, and decide whether the entire distributable project satisfies SignPath's requirements. Do not create a repository-wide LICENSE or submit a SignPath application based on this preliminary inventory.


## Upstream localization guidance reviewed (official sources)

The current OrcaSlicer localization guide describes the supported contribution path as obtaining the upstream POT/PO template, editing translations in PoEdit, and contributing the language PO file to the corresponding upstream localization directory. It emphasizes context-aware localization and checking translated UI text in the application. Official guide: https://github.com/OrcaSlicer/OrcaSlicer/wiki/localization_guide

The upstream contribution guide states that OrcaSlicer is AGPL-3.0 and requires attribution/source links and license compatibility when porting code from other projects. Official guide: https://github.com/OrcaSlicer/OrcaSlicer/wiki/how_to_contribute

This is useful evidence for the translation workflow, but it does not by itself determine the copyright status of independently written Persian explanatory expansions, external tooltip packages, or installer/helper code. Keep those categories separate in the provenance inventory.

## Archive extraction status

The two ZIP packages are tracked as binary Git blobs. The connected GitHub file inspection interface returns text files but does not expose the binary archive bytes for extraction in this workflow. Therefore no claim is made here about the archives' internal members, notices, bundled executables, or licenses.

Required to finish this portion: obtain the exact two ZIP files as conversation attachments or provide their extracted directory listings plus contents of all license/notice files. Until then, the ZIP member inventory remains OPEN.

## Archive audit completed

CI run https://github.com/coolboysalam/OrcaSlicer-Persian-Help/actions/runs/48975822077 succeeded. V2 contains 14 files; V3.5 contains 12. Neither contains a standalone LICENSE or an OrcaSlicer executable. V2 contains an original English MO backup and editable PO; V3.5 contains CREDITS.md and editable JSON/TSV translation data. Both contain derived MO catalogs and installer scripts. Member names and SHA-256 hashes are in the CI report. This supersedes the earlier archive access blocker, but does not establish ownership. Proposed license for new project-owned code and compatible derived material: AGPL-3.0, subject to rights confirmation and upstream notices. No certificate has been issued.
