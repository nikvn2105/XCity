"""Verify the IL2CPP application packaged for the phone, and report its exact size."""
from pathlib import Path
import sys
from zipfile import ZipFile

package = Path(sys.argv[1])
with ZipFile(package) as archive:
    names = archive.namelist()
    if any(Path(name).name == "XCityOpeningFrames.zip" for name in names):
        raise SystemExit("Opening frame archive in release")
    metadata = [name for name in names if name.endswith("/Metadata/global-metadata.dat")]
    if len(metadata) != 1:
        raise SystemExit(f"Expected one IL2CPP metadata file, found {metadata}")
    if b"CapturePreviewShots" in archive.read(metadata[0]):
        raise SystemExit("Preview code in release metadata")
print(f"{package.name}: {package.stat().st_size} bytes")
