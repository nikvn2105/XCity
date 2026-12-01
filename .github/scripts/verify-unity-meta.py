"""Check committed Unity assets and folders for stable, unique GUIDs."""

from pathlib import Path
import re
import subprocess
import sys


def main():
    tracked = {
        Path(path)
        for path in subprocess.check_output(["git", "ls-files", "-z", "Assets"]).decode().split("\0")
        if path
    }
    assets = {path for path in tracked if path.suffix != ".meta"}
    folders = {parent for path in assets for parent in path.parents if parent.parts[:1] == ("Assets",)}
    folders.discard(Path("Assets"))
    expected = {Path(f"{path}.meta") for path in assets | folders}
    errors = [f"Missing {path}" for path in sorted(expected - tracked)]
    owners = {}
    for path in sorted(expected & tracked):
        match = re.search(r"^guid: ([0-9a-f]{32})\s*$", path.read_text(encoding="utf-8-sig"), re.MULTILINE)
        if not match:
            errors.append(f"Missing or invalid GUID in {path}")
            continue
        guid = match.group(1)
        if guid in owners:
            errors.append(f"Duplicate GUID in {owners[guid]} and {path}")
        owners[guid] = path
    if errors:
        print("\n".join(errors), file=sys.stderr)
        return 1
    print(f"Verified {len(owners)} Unity asset and folder GUIDs.")


if __name__ == "__main__":
    sys.exit(main())
