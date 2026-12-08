"""Verify the IL2CPP application packaged for the phone, and report its exact size."""
from argparse import ArgumentParser
from pathlib import Path
import plistlib
from zipfile import ZipFile

parser = ArgumentParser(description=__doc__)
parser.add_argument("package", type=Path)
parser.add_argument("--ios-version", help="Expected CFBundleShortVersionString for a tagged IPA")
args = parser.parse_args()
package = args.package
with ZipFile(package) as archive:
    names = archive.namelist()
    if any(Path(name).name == "XCityOpeningFrames.zip" for name in names):
        raise SystemExit("Opening frame archive in release")
    metadata = [name for name in names if name.endswith("/Metadata/global-metadata.dat")]
    if len(metadata) != 1:
        raise SystemExit(f"Expected one IL2CPP metadata file, found {metadata}")
    if b"CapturePreviewShots" in archive.read(metadata[0]):
        raise SystemExit("Preview code in release metadata")
    if args.ios_version:
        plists = [name for name in names if Path(name).match("Payload/*.app/Info.plist")
                  and len(Path(name).parts) == 3]
        if len(plists) != 1:
            raise SystemExit(f"Expected one main IPA Info.plist, found {plists}")
        version = plistlib.loads(archive.read(plists[0])).get("CFBundleShortVersionString")
        if version != args.ios_version:
            raise SystemExit(f"Expected CFBundleShortVersionString {args.ios_version}, found {version!r}")
        print(f"Verified iOS version {version}")
print(f"{package.name}: {package.stat().st_size} bytes")
