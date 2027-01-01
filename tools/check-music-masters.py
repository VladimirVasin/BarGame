"""Check installed music or identify a candidate before any processing."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
REGISTRY = ROOT / "tools/music-masters.json"


def digest(path):
    checksum = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            checksum.update(block)
    return checksum.hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("files", nargs="*", type=Path, help="Candidate files, including renamed copies")
    files = parser.parse_args().files
    records = json.loads(REGISTRY.read_text(encoding="utf-8"))["tracks"]
    known = {}
    for record in records:
        for key in ("source", "game", "wav", "mp3", "ogg"):
            if key in record:
                action = "Reuse existing master for this source" if key == "source" else "Already mastered"
                known[record[key]] = f"{action} — {record['path']}"
    issues = 0
    if files:
        for path in files:
            match = known.get(digest(path))
            print(path, match or "Unknown — check provenance before processing")
            issues += match is None
    else:
        for record in records:
            path = ROOT / record["path"]
            if not path.is_file() or digest(path) != record["game"]:
                print("Missing or changed — review before updating registry:", record["path"])
                issues += 1
        print(f"Checked {len(records)} installed masters, {issues} requiring review")
    return int(issues > 0)


if __name__ == "__main__":
    raise SystemExit(main())
