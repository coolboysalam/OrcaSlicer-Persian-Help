"""Build a separate conservative GUI candidate; never replace the preview payload."""
import ast
import json
import gettext
import re
from pathlib import Path
from build_preview import encode_mo
from audit_placeholders import audit
from audit_catalog import keys
import hashlib
ROOT = Path(__file__).resolve().parent
def main():
    import sys
    version = sys.argv[1] if len(sys.argv) > 1 else '2.5.3'
    assert version in {'2.4.2','2.5.0','2.5.1','2.5.2','2.5.3'}
    report = json.loads((ROOT/('source-audit.json' if version == '2.5.3' else f'source-audit-{version}.json')).read_text(encoding='utf-8'))
    allowed = set(report['groups']['tooltip_and_pot'])
    # Shared title/help keys must remain English.
    allowed -= {'Enable clumping detection','Enable filament ramming'}
    source = (ROOT/f'PrintConfig-{version}.cpp').read_text(encoding='utf-8-sig')
    labels = set()
    for m in re.finditer(r'->(?:label|full_label|category)\s*=\s*(?:L|_L|N_)\(\s*((?:"(?:\\.|[^"\\])*"\s*)+)', source):
        try:
            labels.add(''.join(ast.literal_eval(s) for s in re.findall(r'"(?:\\.|[^"\\])*"',m[1])))
        except (ValueError,SyntaxError):
            continue
    # Reviewed explanatory strings, not short UI labels or validation errors.
    reviewed_help = {
        "Drives every sliced path. Always tool 1 — use Tool 1 Position above to choose which corner of the bed it occupies. It cannot be moved from the grid.",
        "The Type 1 prime tower takes the prime volume from each filament, on its Multimaterial page.",
        "Select wipe tower Type 1 in the printer settings to use this setting.",
        "Select wipe tower Type 1 on a printer whose extruder holds more than one nozzle to use this setting.",
        "Bed temperature when the Cool Plate SuperTack is installed. A value of 0 means the filament does not support printing on the Cool Plate SuperTack."
    }
    restored = reviewed_help & set(report['groups']['pot_only'])
    allowed |= restored
    shared = allowed & labels
    allowed -= shared
    print('GUI_SHARED_LABELS',json.dumps(sorted(shared),ensure_ascii=True))
    with (ROOT/'payloads'/version/'OrcaSlicer.mo').open('rb') as f:
        catalog = gettext.GNUTranslations(f)._catalog
    entries = {'':catalog['']}
    excluded = []
    for k,v in catalog.items():
        if not isinstance(v,str) or not re.search(r'[\u0600-\u06ff]',v):
            continue
        if isinstance(k,str) and k in allowed:
            entries[k] = v
        else:
            excluded.append(str(k))
    dest = ROOT/'gui-candidate'/version/'OrcaSlicer.mo'
    dest.parent.mkdir(parents=True,exist_ok=True)
    dest.write_bytes(encode_mo(entries))
    with dest.open('rb') as f:
        assert gettext.GNUTranslations(f)._catalog == entries
    validation = audit(entries, keys(ROOT/f'{version}.pot'))
    print('GUI_CANDIDATE_VALIDATION',json.dumps(dict(records=validation['persian_records'],mismatches=len(validation['placeholder_mismatches']),absent=len(validation['absent_from_upstream']))))
    assert not validation['placeholder_mismatches'], "GUI candidate placeholder mismatch"
    assert not validation['absent_from_upstream'], "GUI candidate contains absent upstream keys"
    assert not ((set(entries) - {''}) & labels), "GUI candidate contains shared labels"
    result = dict(sha256=hashlib.sha256(dest.read_bytes()).hexdigest(),sizeBytes=dest.stat().st_size,validation=validation,reviewed_help_candidates=sorted(restored),shared_labels=sorted(shared),allowed=sorted(allowed),included=len(entries)-1,excluded=sorted(excluded),status='candidate-not-approved')
    (ROOT/('gui-candidate-audit.json' if version == '2.5.3' else f'gui-candidate-audit-{version}.json')).write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding='utf-8')
    print('GUI_CANDIDATE',len(entries)-1,'excluded',len(excluded))
if __name__ == '__main__':
    main()
