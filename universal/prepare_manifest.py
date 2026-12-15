"""Generate a non-installable manifest for the five built catalogs."""
import hashlib
import shutil
import json
import gettext
from pathlib import Path
ROOT = Path(__file__).resolve().parent
def main():
    manifest = json.loads((ROOT/"manifest.json").read_text(encoding="utf-8"))
    legacy = json.loads((ROOT/"legacy-audit.json").read_text(encoding="utf-8"))
    for version, label in {"2.4.2":"V2","2.5.0":"V3.5"}.items():
        digest = legacy[version]["sha256"]
        assert len(digest) == 64 and all(c in "0123456789abcdef" for c in digest)
        manifest["versions"][version]["knownLegacyCatalogs"] = [{"release":label,"sha256":digest}]
    for version, item in manifest["versions"].items():
        path = ROOT/"payloads"/version/"OrcaSlicer.mo"
        data = path.read_bytes()
        with path.open("rb") as f:
            gettext.GNUTranslations(f)
        item.update(sha256=hashlib.sha256(data).hexdigest(), sizeBytes=len(data), status="preview-not-approved")
    for version, item in manifest["versions"].items():
        candidate = ROOT/"gui-candidate"/version/"OrcaSlicer.mo"
        report = "gui-candidate-audit.json" if version == "2.5.3" else f"gui-candidate-audit-{version}.json"
        audit = json.loads((ROOT/report).read_text(encoding="utf-8"))
        data = candidate.read_bytes()
        assert hashlib.sha256(data).hexdigest() == audit["sha256"]
        assert len(data) == audit["sizeBytes"]
        assert audit["included"] > 0
        assert not audit["validation"]["placeholder_mismatches"]
        assert not audit["validation"]["absent_from_upstream"]
        shutil.copyfile(candidate, ROOT/"payloads"/version/"OrcaSlicer.mo")
        item.update(status="beta-test",sha256=audit["sha256"],sizeBytes=len(data),translatedHelpKeys=audit["included"],validation="automated-pass",catalogRelease="Universal V4")
    (ROOT/"manifest-preview.json").write_text(json.dumps(manifest,indent=2)+"\n",encoding="utf-8")
if __name__ == "__main__":
    main()
