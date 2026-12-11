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
    # Preserve raw MO records, including plural originals and contextual keys.
    raw = (ROOT/"payloads/2.5.0/OrcaSlicer.mo").read_bytes()
    endian = "<" if raw[:4] == b"\xde\x12\x04\x95" else ">"
    _, _, n, ot, tt = struct.unpack_from(endian+"5I",raw)
    def record(table,i):
        length, offset = struct.unpack_from(endian+"II",raw,table+8*i)
        return raw[offset:offset+length].decode("utf-8")
    records = {record(ot,i):record(tt,i) for i in range(n)}
    corrections = {k:v.replace("۱۵ تا ۲۵%%","۱۵ تا ۲۵ درصد") for k,v in records.items()
                   if k.startswith("Fuzzy skin generation mode. Works only with Arachne!") and "۱۵ تا ۲۵%%" in v and "\x00" not in k}
    assert len(corrections) == 1, "Expected exactly one reviewed Fuzzy Skin correction"
    records.update(corrections)
    base.update(corrections)
    patch = json.loads((ROOT/"translations-2.5.3.json").read_text(encoding="utf-8"))["translations"]
    report = {}
    for version in ("2.5.0","2.5.1","2.5.2","2.5.3"):
        upstream = keys(ROOT/f"{version}.pot")
        # Retain legacy entries absent from POT for manual review; never activate automatically.
        entries = dict(records)
        applied = {k:v for k,v in patch.items() if k in upstream}
        entries.update(applied)
        data = encode_mo(entries)
        dest = ROOT/"payloads"/version/"OrcaSlicer.mo"
        dest.parent.mkdir(parents=True,exist_ok=True)
        dest.write_bytes(data)
        with dest.open("rb") as f:
            assert gettext.GNUTranslations(f)._catalog == {**base, **applied}
        report[version] = {"sha256":hashlib.sha256(data).hexdigest(),"entries":len(entries),"applied":list(applied),"legacy_absent_from_pot":sorted(set(records)-upstream-{""}),"status":"preview-not-approved"}
    (ROOT/"build-audit.json").write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding="utf-8")
if __name__ == "__main__":
    main()
