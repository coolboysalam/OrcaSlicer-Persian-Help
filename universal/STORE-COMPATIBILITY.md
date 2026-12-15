# Microsoft Store compatibility — Beta 4 investigation

Status: unsupported / read-only until verified on a real Store installation.

## Source evidence
- OrcaSlicer v2.5.3 `src/slic3r/GUI/GUI_App.cpp` line 8569 registers `localization_dir()` via `wxFileTranslationsLoader::AddCatalogLookupPathPrefix`.
- `deps/wxWidgets/wxWidgets.cmake` pins OrcaSlicer/Orca-deps-wxWidgets commit b44c39c100975a0ac0e46f937aa3f3eae5e18631.
- Its `src/common/translation.cpp` lines 1619–1645 prioritize explicitly registered paths and guard LC_PATH with __UNIX__. LC_PATH is not a Windows override in this implementation.

## Proposed upstream feature
Add an opt-in per-user help catalog directory registered before the bundled localization directory. Validate exact application version and catalog integrity; retain English UI and fall back to bundled strings. Consider a separate help-only translation domain to avoid shared-label collisions. This requires upstream implementation and a new Store build; it does not retrofit the installed signed package.

## Safety gates
Do not change WindowsApps ownership or ACLs, disable package integrity, inject code, or silently install a replacement package. Keep existing Store install/restore guards. Investigate documented package extension points and actual package manifest before claiming compatibility. A separately installed Desktop edition is the current supported alternative.

## Acceptance
Real Store launch, English UI, Persian help, restore, update compatibility, and no package modifications. No Store support is claimed until these pass.
