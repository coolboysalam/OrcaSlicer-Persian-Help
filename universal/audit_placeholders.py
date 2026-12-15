"""Report Persian catalog placeholder discrepancies; never approve a payload."""
import collections
import gettext
import json
import re
from pathlib import Path
from audit_catalog import keys

ROOT = Path(__file__).resolve().parent
TOKEN = re.compile(r'%%|%\d+%|%(?:\d+\$)?[-+#0]*(?:\d+|\*)?(?:\.(?:\d+|\*))?(?:hh|ll|[hlLzjt])?[diuoxXfFeEgGaAcspn]|\{(?:\d+|[A-Za-z_][A-Za-z_0-9]*)(?::[^{}]+)?\}')
def tokens(s):
    # A prose percentage followed by a word is not a printf directive.
    return collections.Counter(m.group() for m in TOKEN.finditer(s)
                               if not m.group().startswith('% '))


def positional_order(s):
    return [t for t in TOKEN.findall(s) if t.startswith('%') and t != '%%' and not re.match(r'^%\d+(?:\$|%$)', t)]
def audit(catalog, upstream):
    issues, obsolete, count = [], [], 0
    for key, value in catalog.items():
        if not isinstance(value, str) or not re.search(r'[\u0600-\u06ff]', value):
            continue
        source = key[0] if isinstance(key, tuple) else key
        source = source.split('\x04')[-1]
        count += 1
        if source not in upstream:
            obsolete.append(source)
        if tokens(source) != tokens(value) or positional_order(source) != positional_order(value):
            issues.append(dict(source=source, translation=value, expected=dict(tokens(source)), actual=dict(tokens(value))))
    return dict(persian_records=count, placeholder_mismatches=issues, absent_from_upstream=sorted(set(obsolete)), status='manual-review-required')

def main():
    assert tokens('%1% %s {name}') == tokens('{name} %s %1%')
    assert tokens('%1%') != tokens('%2%')
    assert not tokens('100% of the width')
    assert not tokens('10% to 90% density')
    assert tokens('%d %s %.2f') == collections.Counter({'%d':1,'%s':1,'%.2f':1})
    assert not tokens('100% density and 50% of width')
    assert positional_order('%s %d') != positional_order('%d %s')
    report = {}
    for version in ('2.5.0','2.5.1','2.5.2','2.5.3'):
        with (ROOT/'payloads'/version/'OrcaSlicer.mo').open('rb') as f:
            catalog = gettext.GNUTranslations(f)._catalog
        report[version] = audit(catalog, keys(ROOT/f'{version}.pot'))
        print(version, 'Persian records:', report[version]['persian_records'], 'placeholder discrepancies:', len(report[version]['placeholder_mismatches']), 'absent keys:', len(report[version]['absent_from_upstream']))
    for issue in report['2.5.3']['placeholder_mismatches']:
        print('REVIEW_253', json.dumps(issue, ensure_ascii=True))
    (ROOT/'placeholder-audit.json').write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding='utf-8')
if __name__ == '__main__':
    main()
