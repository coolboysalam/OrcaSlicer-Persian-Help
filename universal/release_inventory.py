"""Inventory built preview artifacts without executing them; not a complete SBOM."""
import argparse
import hashlib
import json
from pathlib import Path

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("directory", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    root = args.directory.resolve(strict=True)
    rows = []
    for path in sorted(root.rglob("*")):
        if path.is_symlink():
            raise ValueError(f"Unexpected symlink: {path}")
        if not path.is_file() or path.suffix.lower() != ".exe":
            continue
        digest = hashlib.sha256()
        with path.open("rb") as stream:
            for chunk in iter(lambda: stream.read(1024 * 1024), b""):
                digest.update(chunk)
        rows.append({"path": path.relative_to(root).as_posix(),
                     "sizeBytes": path.stat().st_size,
                     "sha256": digest.hexdigest(),
                     "licenseStatus": "review-required",
                     "signatureStatus": "not-verified"})
    if not rows:
        raise ValueError("No executable artifacts found")
    report = {"schema": 1, "releaseStatus": "preview-not-approved",
              "completeSBOM": False, "artifacts": rows}
    args.output.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(f"RELEASE_INVENTORY_PASS: {len(rows)} executable artifacts")

if __name__ == "__main__":
    main()
