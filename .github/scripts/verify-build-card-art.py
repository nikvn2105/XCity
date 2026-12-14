"""Verify the exported atlas structure and model tiles without needing Unity."""

from collections import Counter
import json
from pathlib import Path
import struct
import sys

from PIL import Image


def is_nearly_single_color(tile):
    colors = Counter(
        (r, g, b) for r, g, b, a in struct.iter_unpack("BBBB", tile.tobytes()) if a >= 128
    )
    if not colors:
        return True
    (red, green, blue), _ = colors.most_common(1)[0]
    similar = sum(
        count for (r, g, b), count in colors.items()
        if max(abs(r - red), abs(g - green), abs(b - blue)) <= 3
    )
    return similar >= 0.95 * sum(colors.values())


def verify_model_tiles(directory, entries, page_count):
    invalid = []
    for page in range(page_count):
        with Image.open(directory / f"build-card-art-{page}.png") as image:
            for entry in entries:
                if entry["page"] != page or not entry["key"].startswith("model/"):
                    continue
                x, y = entry["x"], entry["y"]
                width, height = entry["width"], entry["height"]
                top = image.height - y - height
                if is_nearly_single_color(image.crop((x, top, x + width, top + height))):
                    invalid.append(entry["key"])
    assert not invalid, f"Empty or nearly single-color model tiles: {', '.join(invalid)}"


def verify(directory):
    index = json.loads((directory / "build-card-art.json").read_text(encoding="utf-8"))
    page_size = index["pageSize"]
    tile_size = index["tileSize"]
    assert index["version"] == 1
    assert (page_size, tile_size) == (2048, 160)
    assert index["pages"] >= 1

    for page in range(index["pages"]):
        with (directory / f"build-card-art-{page}.png").open("rb") as image:
            header = image.read(26)
        assert header[:16] == b"\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR"
        assert struct.unpack(">II", header[16:24]) == (page_size, page_size)
        assert header[25] == 6, "Expected RGBA pages"

    keys = set()
    cells = set()
    columns = page_size // tile_size
    for number, entry in enumerate(index["entries"]):
        key, page, x, y, width, height = (
            entry[field] for field in ("key", "page", "x", "y", "width", "height")
        )
        assert key not in keys and (page, x, y) not in cells
        slot = number % (columns * columns)
        assert page == number // (columns * columns)
        assert (x, y) == (slot % columns * tile_size + 2, page_size - (slot // columns + 1) * tile_size + 2)
        assert 0 <= page < index["pages"] and width == height == tile_size - 4
        keys.add(key)
        cells.add((page, x, y))

    assert len(keys) >= 100
    for family in ("model/", "zone/"):
        assert any(key.startswith(family) for key in keys)
    assert any(key.startswith("model/") and key.count("/") == 2 for key in keys)
    expected_tools = {
        "tool/rail-freight-station",
        "tool/diamond-interchange",
        "tool/road-street",
        "tool/road-oneway",
        "tool/road-highway",
        "tool/road-pedestrian",
        "tool/road-roundabout",
        "tool/bus-route",
        "tool/rail-track",
        "tool/rail-passenger-route",
        "tool/rail-freight-route",
        "tool/metro-route",
        "tool/ferry-route",
        "tool/district",
        "tool/power-line",
        "tool/water-pipe",
        "tool/raise-terrain-3d",
        "tool/lower-terrain-3d",
        "tool/level-terrain-3d",
        "tool/slope-terrain",
        "tool/soften-terrain",
        "tool/water-source-3d",
    }
    missing = expected_tools - keys
    assert not missing, f"Missing build card tool keys: {sorted(missing)}"
    expected_models = {f"model/{m}" for m in (46, 47, 48, *range(59, 79))}
    missing_models = expected_models - keys
    assert not missing_models, f"Missing 1:1 Vietnam/port model keys: {sorted(missing_models)}"
    verify_model_tiles(directory, index["entries"], index["pages"])
    print(f"Atlas verified: {len(keys)} tiles on {index['pages']} pages")


if __name__ == "__main__":
    verify(Path(sys.argv[1]))
