"""Classify Persian records against exact upstream POT and PrintConfig tooltip literals."""
import ast
import gettext
import json
import re
from pathlib import Path
from audit_catalog import keys
ROOT = Path(__file__).resolve().parent
def main():
    import sys
    version = sys.argv[1] if len(sys.argv) > 1 else '2.5.3'
    assert version in {'2.4.2','2.5.0','2.5.1','2.5.2','2.5.3'}
    upstream = keys(ROOT/f'{version}.pot')
    source = (ROOT/f'PrintConfig-{version}.cpp').read_text(encoding='utf-8-sig')
    tooltips = set()
    for m in re.finditer(r'->tooltip\s*=\s*(?:L|_L|N_)\(\s*((?:"(?:\\.|[^"\\])*"\s*)+)', source):
        try:
            tooltips.add(''.join(ast.literal_eval(s) for s in re.findall(r'"(?:\\.|[^"\\])*"',m[1])))
        except (ValueError,SyntaxError):
            pass
    with (ROOT/'payloads'/version/'OrcaSlicer.mo').open('rb') as f:
        catalog = gettext.GNUTranslations(f)._catalog
    groups = {k:[] for k in ('tooltip_and_pot','tooltip_only','pot_only','neither')}
    for k,v in catalog.items():
        if not isinstance(v,str) or not re.search(r'[\u0600-\u06ff]',v):
            continue
        key = (k[0] if isinstance(k,tuple) else k).split('\x04')[-1]
        group = 'tooltip_and_pot' if key in tooltips and key in upstream else 'tooltip_only' if key in tooltips else 'pot_only' if key in upstream else 'neither'
        groups[group].append(key)
    # Surface exact unmatched keys for review; do not delete any records.
    for group in ('pot_only','neither','tooltip_only'):
        for key in sorted(set(groups[group])):
            print('SOURCE_REVIEW',group,json.dumps(key,ensure_ascii=True))
    # CLI-like entries outside the official POT are review candidates, not GUI approvals.
    cli_candidates = sorted(set(groups['tooltip_only']))
    legacy_candidates = sorted(set(groups['neither']))
    counts = {k:len(v) for k,v in groups.items()}
    print('SOURCE_AUDIT_253',json.dumps(counts))
    (ROOT/('source-audit.json' if version == '2.5.3' else f'source-audit-{version}.json')).write_text(json.dumps(dict(counts=counts,groups=groups,cli_review_candidates=cli_candidates,legacy_review_candidates=legacy_candidates,status='manual-review-required'),ensure_ascii=False,indent=2),encoding='utf-8')
if __name__ == '__main__':
    main()
