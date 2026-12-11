"""Build preview MO catalogs from audited legacy translations and exact upstream keys."""
import gettext
import hashlib
import json
import struct
from pathlib import Path
from audit_catalog import keys

ROOT = Path(__file__).resolve().parent

def encode_mo(entries):
    pairs = sorted((k.encode("utf-8"), v.encode("utf-8")) for k,v in entries.items())
    n = len(pairs)
    start = 28 + 16*n
    originals = b"".join(k+b"\0" for k,v in pairs)
    translations = b"".join(v+b"\0" for k,v in pairs)
    def table(values, offset):
        result = b""
        for value in values:
            result += struct.pack("<II", len(value), offset)
            offset += len(value)+1
        return result
    return (struct.pack("<7I",0x950412de,0,n,28,28+8*n,0,0)
            + table([k for k,v in pairs],start)
            + table([v for k,v in pairs],start+len(originals))
            + originals + translations)

def main():
    with (ROOT/"payloads/2.5.0/OrcaSlicer.mo").open("rb") as f:
        base = gettext.GNUTranslations(f)._catalog
    if any(not isinstance(k,str) or not isinstance(v,str) for k,v in base.items()):
        raise ValueError("Plural or unsupported catalog entries require explicit handling")
    patch = json.loads((ROOT/"translations-2.5.3.json").read_text(encoding="utf-8"))["translations"]
    report = {}
    for version in ("2.5.1","2.5.2","2.5.3"):
        upstream = keys(ROOT/f"{version}.pot")
        # Retain legacy entries absent from POT for manual review; never activate automatically.
        entries = dict(base)
        applied = {k:v for k,v in patch.items() if k in upstream}
        entries.update(applied)
        data = encode_mo(entries)
        dest = ROOT/"payloads"/version/"OrcaSlicer.mo"
        dest.parent.mkdir(parents=True,exist_ok=True)
        dest.write_bytes(data)
        with dest.open("rb") as f:
            assert gettext.GNUTranslations(f)._catalog == entries
        report[version] = {"sha256":hashlib.sha256(data).hexdigest(),"entries":len(entries),"applied":list(applied),"legacy_absent_from_pot":sorted(set(base)-upstream-{""}),"status":"preview-not-approved"}
    (ROOT/"build-audit.json").write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding="utf-8")
if __name__ == "__main__":
    main()
