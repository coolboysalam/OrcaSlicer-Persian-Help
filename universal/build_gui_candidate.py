"""Build a separate conservative GUI candidate; never replace the preview payload."""
import ast
import json
import gettext
import re
from pathlib import Path
from build_preview import encode_mo
ROOT = Path(__file__).resolve().parent
def main():
    report = json.loads((ROOT/'source-audit.json').read_text(encoding='utf-8'))
    allowed = set(report['groups']['tooltip_and_pot'])
    # Shared title/help keys must remain English.
    allowed -= {'Enable clumping detection','Enable filament ramming'}
    source = (ROOT/'PrintConfig-2.5.3.cpp').read_text(encoding='utf-8-sig')
    labels = set()
    for m in re.finditer(r'->(?:label|full_label|category)\s*=\s*(?:L|_L|N_)\(\s*((?:"(?:\\.|[^"\\])*"\s*)+)', source):
        try:
            labels.add(''.join(ast.literal_eval(s) for s in re.findall(r'"(?:\\.|[^"\\])*"',m[1])))
        except (ValueError,SyntaxError):
            continue
    shared = allowed & labels
    allowed -= shared
    print('GUI_SHARED_LABELS',json.dumps(sorted(shared),ensure_ascii=True))
    with (ROOT/'payloads/2.5.3/OrcaSlicer.mo').open('rb') as f:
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
    dest = ROOT/'gui-candidate'/'2.5.3'/'OrcaSlicer.mo'
    dest.parent.mkdir(parents=True,exist_ok=True)
    dest.write_bytes(encode_mo(entries))
    with dest.open('rb') as f:
        assert gettext.GNUTranslations(f)._catalog == entries
    result = dict(shared_labels=sorted(shared),allowed=sorted(allowed),included=len(entries)-1,excluded=sorted(excluded),status='candidate-not-approved')
    (ROOT/'gui-candidate-audit.json').write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding='utf-8')
    print('GUI_CANDIDATE',len(entries)-1,'excluded',len(excluded))
if __name__ == '__main__':
    main()
