"""Prepare legacy catalogs for Universal V4 review; never mark them ready automatically."""
import hashlib
import json
from pathlib import Path
import zipfile
import gettext
import io

ROOT = Path(__file__).resolve().parents[1]
PACKAGES = {
    "2.4.2": "OrcaSlicer_2.4.2_Persian_Help_V2_698_AutoInstall.zip",
    "2.5.0": "OrcaSlicer_2.5.0_Persian_Help_V3.5.zip",
}
def main():
    report = {}
    for version, filename in PACKAGES.items():
        with zipfile.ZipFile(ROOT / "packages" / filename) as archive:
            candidates = []
            for item in archive.infolist():
                if item.is_dir() or Path(item.filename).name.lower() != "orcaslicer.mo":
                    continue
                if item.file_size > 32 * 1024 * 1024:
                    raise ValueError("Catalog exceeds size limit")
                data = archive.read(item)
                catalog = gettext.GNUTranslations(io.BytesIO(data))
                translated = sum(isinstance(v, str) and any("\u0600" <= c <= "\u06ff" for c in v) for v in catalog._catalog.values())
                if translated:
                    candidates.append((item.filename, data, translated))
            if len(candidates) != 1:
                raise ValueError(f"{version}: expected one Persian catalog, found {len(candidates)}")
            name, data, count = candidates[0]
            dest = ROOT / "universal" / "payloads" / version / "OrcaSlicer.mo"
            dest.parent.mkdir(parents=True, exist_ok=True)
            dest.write_bytes(data)
            report[version] = {"source": filename, "member": name, "sha256": hashlib.sha256(data).hexdigest(), "persian_entries": count, "status": "pending-audit"}
    (ROOT / "universal" / "legacy-audit.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(report, indent=2))
if __name__ == "__main__":
    main()
