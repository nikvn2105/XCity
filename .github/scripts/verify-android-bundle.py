"""Verify the exported Android app bundle's manifest and native libraries."""
from argparse import ArgumentParser
from pathlib import Path
import struct
from xml.etree import ElementTree
from zipfile import ZipFile


ANDROID = "{http://schemas.android.com/apk/res/android}"
PAGE_SIZE = 16 * 1024


def check_native_library(name, data):
    # Unity's arm64 libraries are ELF64 little-endian with AArch64 machine ID 183.
    if len(data) < 64 or data[:6] != b"\x7fELF\x02\x01" or struct.unpack_from("<H", data, 18)[0] != 183:
        raise SystemExit(f"{name} is not an arm64 ELF library")
    header_offset = struct.unpack_from("<Q", data, 32)[0]
    header_size, header_count = struct.unpack_from("<HH", data, 54)
    if header_size < 56 or header_offset + header_size * header_count > len(data):
        raise SystemExit(f"{name} has an invalid ELF program header table")

    load_segments = 0
    for index in range(header_count):
        offset = header_offset + index * header_size
        segment_type, _, file_offset, address, _, _, _, alignment = struct.unpack_from("<II6Q", data, offset)
        if segment_type == 1:  # PT_LOAD
            load_segments += 1
            if alignment < PAGE_SIZE or (address - file_offset) % PAGE_SIZE:
                raise SystemExit(f"{name} has a load segment incompatible with 16 KB pages")
    if not load_segments:
        raise SystemExit(f"{name} has no ELF load segments")


def main():
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("bundle", type=Path)
    parser.add_argument("manifest", type=Path, help="XML from bundletool dump manifest")
    parser.add_argument("--version-code", required=True)
    parser.add_argument("--version-name", required=True)
    args = parser.parse_args()

    manifest = ElementTree.parse(args.manifest).getroot()
    if manifest.get("package") != "com.nikstudiovn.xcity":
        raise SystemExit(f"Unexpected package ID: {manifest.get('package')!r}")
    for attribute, expected in (("versionCode", args.version_code), ("versionName", args.version_name)):
        actual = manifest.get(ANDROID + attribute)
        if actual != expected:
            raise SystemExit(f"Expected Android {attribute} {expected}, found {actual!r}")

    sdk = manifest.find("uses-sdk")
    if sdk is None:
        raise SystemExit("Bundle manifest has no uses-sdk element")
    for attribute, expected in (("minSdkVersion", "25"), ("targetSdkVersion", "36")):
        actual = sdk.get(ANDROID + attribute)
        if actual != expected:
            raise SystemExit(f"Expected Android {attribute} {expected}, found {actual!r}")

    with ZipFile(args.bundle) as archive:
        libraries = []
        for name in archive.namelist():
            parts = Path(name).parts
            if len(parts) == 4 and parts[1] == "lib" and name.endswith(".so"):
                if parts[2] != "arm64-v8a":
                    raise SystemExit(f"Unexpected native ABI in {name}")
                libraries.append(name)
        if "base/lib/arm64-v8a/libil2cpp.so" not in libraries:
            raise SystemExit("Android App Bundle has no base arm64-v8a libil2cpp.so")
        for name in libraries:
            check_native_library(name, archive.read(name))

    print(f"Verified arm64-v8a and 16 KB ELF alignment, min SDK 25, target SDK 36, "
          f"version {args.version_name} ({args.version_code})")


if __name__ == "__main__":
    main()
