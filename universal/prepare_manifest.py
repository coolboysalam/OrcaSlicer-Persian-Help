"""Generate a non-installable manifest for the five built catalogs."""
import hashlib
import json
import gettext
from pathlib import Path
ROOT = Path(__file__).resolve().parent
def main():
    manifest = json.loads((ROOT/"manifest.json").read_text(encoding="utf-8"))
    for version, item in manifest["versions"].items():
        path = ROOT/"payloads"/version/"OrcaSlicer.mo"
        data = path.read_bytes()
        with path.open("rb") as f:
            gettext.GNUTranslations(f)
        item.update(sha256=hashlib.sha256(data).hexdigest(), sizeBytes=len(data), status="preview-not-approved")
    (ROOT/"manifest-preview.json").write_text(json.dumps(manifest,indent=2)+"\n",encoding="utf-8")
if __name__ == "__main__":
    main()
