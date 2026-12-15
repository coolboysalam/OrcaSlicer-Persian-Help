"""Audit exact upstream catalog keys and report missing translations without guessing."""
import argparse
import gettext
import json
from pathlib import Path
import ast
import re

def keys(path):
    data = path.read_text(encoding="utf-8-sig")
    out = set()
    for match in re.finditer(r'^msgid ("(?:[^"\\]|\\.)*")((?:\n"(?:[^"\\]|\\.)*")*)', data, re.M):
        key = ast.literal_eval(match[1]) + ''.join(ast.literal_eval(x) for x in match[2].splitlines() if x)
        if key:
            out.add(key)
    return out

def main():
    p = argparse.ArgumentParser()
    p.add_argument("baseline", type=Path)
    p.add_argument("target", type=Path)
    p.add_argument("mo", type=Path)
    p.add_argument("--report", type=Path, required=True)
    a = p.parse_args()
    old, new = keys(a.baseline), keys(a.target)
    with a.mo.open("rb") as f:
        catalog = gettext.GNUTranslations(f)._catalog
    translated = {k for k,v in catalog.items() if isinstance(k,str) and isinstance(v,str) and any("\u0600" <= c <= "\u06ff" for c in v)}
    report = {"added": sorted(new-old), "removed": sorted(old-new), "retained_persian": len(translated & new), "obsolete_persian": sorted(translated-new), "status": "manual-tooltip-review-required"}
    a.report.write_text(json.dumps(report, ensure_ascii=False, indent=2)+"\n", encoding="utf-8")
if __name__ == "__main__":
    main()
