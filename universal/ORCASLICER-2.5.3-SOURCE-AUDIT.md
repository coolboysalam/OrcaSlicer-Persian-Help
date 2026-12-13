# OrcaSlicer 2.5.3 — Targeted Source-Key Audit

Date: 2026-12-13
Upstream tag: `v2.5.3`
Upstream release commit shown by the official release page: `40c0512`

## Result

**5 of 5 provisional delta descriptions were located in the exact v2.5.3 source tree.** No delta key was rejected by this targeted source check.

| Translation key | Exact v2.5.3 source file |
|---|---|
| Physical position on the bed where tool T1 is located… | `src/libslic3r/PrintConfig.cpp` |
| The Type 1 prime tower takes the prime volume from each filament… | `src/slic3r/GUI/ConfigManipulation.cpp` |
| Drives every sliced path. Always tool 1… | `src/slic3r/GUI/IMEXModesCtrl.cpp` |
| Select wipe tower Type 1 in the printer settings… | `src/slic3r/GUI/Tab.cpp` |
| Select wipe tower Type 1 on a printer whose extruder holds more than one nozzle… | `src/slic3r/GUI/Tab.cpp` |

The exact source files were fetched from the `v2.5.3` tag and searched for the full key text (allowing C++ adjacent string-literal concatenation where applicable).

## Scope and limitations

- This verifies the five added descriptions in `universal/translations-2.5.3.json` against their upstream source locations.
- It does **not** constitute a full 807-key audit. The 802 inherited descriptions were previously audited against the 2.5.0 source snapshot; they still need a 2.5.3 source-diff check to identify changed or removed descriptions.
- Placeholder parity, format-token parity, PO/MO generation, and in-application tooltip display remain pending.
- The provisional 2.5.3 merge remains **not release-ready** until those checks pass.

## Next minimal work

1. Diff the tooltip-bearing upstream source files between `v2.5.0` and `v2.5.3` and isolate changed/removed descriptions.
2. Run placeholder parity only on keys that are unchanged or newly confirmed.
3. Build and validate the 2.5.3 MO catalog; retain version-specific 2.4.2 and 2.5.0 packages unchanged.

## Follow-up source diff

A targeted literal-string comparison was run between upstream tags `v2.5.0` and `v2.5.3` for the four source files containing the five delta descriptions:

| Source file | Added literals | Removed literals | Notes |
|---|---:|---:|---|
| `src/libslic3r/PrintConfig.cpp` | 2 | 2 | Tool label changes from Tool 0 to Tool 1; tooltip changes from T0 to T1. |
| `src/slic3r/GUI/Tab.cpp` | 5 | 0 | Includes Prime volume label and the two new Type 1 availability help strings; also two unrelated UI strings. |
| `src/slic3r/GUI/ConfigManipulation.cpp` | 1 | 0 | New Type 1 prime-volume explanation. |
| `src/slic3r/GUI/IMEXModesCtrl.cpp` | 1 | 1 | Primary tool hint changes from tool 0 to tool 1. |

All five new descriptions in the provisional delta are accounted for in these source changes. The two removed T0 descriptions were not present in the 802-entry V3.5 Persian translation map, so no stale Persian key needed removal from that map.

This is a targeted four-file comparison, not a complete repository-wide source diff.
