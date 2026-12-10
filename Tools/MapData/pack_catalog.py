#!/usr/bin/env python3
"""Package and verify the first XCity real-terrain catalog."""
import argparse
import concurrent.futures
import csv
import gzip
import hashlib
import json
import math
import struct
import uuid
from pathlib import Path
from xml.sax.saxutils import escape

import numpy as np
from osgeo import gdal
from PIL import Image, ImageDraw, ImageFont
from scipy.ndimage import distance_transform_edt, find_objects, label, maximum_filter, minimum_filter

from preview_terrain import (
    MAX_SLOPE, PIXEL, PLAYABLE_SIDE, SAMPLES, SIDE, cover_url, dem_url, grid,
    process, read_raster, render, tile_urls,
)

STYLES = ("RiverDelta", "CoastalBay", "HighlandValley", "Continent", "Islands")
CLIMATES = {"Tropical", "Temperate", "Dry", "Cold"}
LAND, SEA, RIVER, LAKE = range(4)
MAX_BYTES = 15_000_000
MIN_BUILDABLE = 0.18
SLOTS_PER_STYLE = 12
HEADER = struct.Struct("<4sHHH")
TILE_HEADER = HEADER.pack(b"XCTM", 1, SAMPLES, SIDE)
UNITY_NAMESPACE = uuid.UUID("3fbab6e3-577b-4b53-851c-2f9b1b7edef0")
TOOL_ROOT = Path(__file__).parent


def water_kinds(elevation, water, allows_sea, style):
    kinds = np.zeros(water.shape, dtype=np.uint8)
    regions, count = label(water)
    for index, box in enumerate(find_objects(regions, max_label=count), 1):
        component = regions[box] == index
        r, c = box
        crop_edge = r.start == 0 or c.start == 0 or r.stop == SAMPLES or c.stop == SAMPLES
        heights = elevation[box][component]
        near_sea_level = abs(float(np.median(heights))) <= 1.0
        if allows_sea and crop_edge and near_sea_level:
            kind = SEA
        elif style == "RiverDelta" and crop_edge:
            kind = RIVER
        else:
            kind = LAKE
        kinds[box][component] = kind
    return kinds


def playable_metrics(encoded, water, cover):
    heights = encoded.astype(np.float32) * .1
    dy, dx = np.gradient(heights, PIXEL)
    buildable = (water == LAND) & (cover != 70) & (np.hypot(dx, dy) <= MAX_SLOPE)
    cells = math.ceil(160 / PIXEL)
    # Seven center samples span just under 180 m. The rule tests the whole square,
    # including samples around the 160 m footprint and its immediate approaches.
    window = cells + 1 if cells % 2 == 0 else cells
    usable = minimum_filter(buildable, size=window, mode="constant", cval=False)
    relief = maximum_filter(heights, size=window) - minimum_filter(heights, size=window)
    shore = distance_transform_edt(water == LAND, sampling=PIXEL)
    center = (np.abs((np.arange(SAMPLES) + .5) * PIXEL - SIDE / 2) <= PLAYABLE_SIDE / 2)
    inside = center[:, None] & center[None, :]
    starter = minimum_filter(inside, size=window, mode="constant", cval=False) & usable & (relief <= 38) & (shore <= 300)
    candidates = np.argwhere(starter)
    best = None
    if candidates.size and np.any(water):
        midpoint = (SAMPLES - 1) / 2
        row, col = min(candidates, key=lambda point: (point[0] - midpoint) ** 2 + (point[1] - midpoint) ** 2)
        best = [int(col), int(row)]
    return float(buildable[inside].mean()), best


def make_candidate(site):
    lat, lon = float(site["latitude"]), float(site["longitude"])
    epsg, bounds, extent = grid(lat, lon)
    try:
        dem = read_raster(tile_urls(extent, 1, dem_url), epsg, bounds, SAMPLES, "bilinear", float("nan"))
        cover = read_raster(tile_urls(extent, 3, cover_url), epsg, bounds, SAMPLES, "near", 0)
        encoded, water, _ = process(dem, cover)
    except (RuntimeError, ValueError) as error:
        return site, None, None, {"rejected": f"source: {error}"}
    kinds = water_kinds(dem, water, site["sea"] == "1", site["style"])
    fraction, starter = playable_metrics(encoded, kinds, cover)
    metrics = {"buildablePercent": round(fraction * 100, 1), "starterSample": starter,
               "waterPercent": round(float(water.mean()) * 100, 1),
               "waterKinds": [name for code, name in ((SEA, "Sea"), (RIVER, "River"), (LAKE, "Lake"))
                              if np.any(kinds == code)]}
    if fraction < MIN_BUILDABLE or starter is None:
        metrics["rejected"] = "buildable below 18%" if fraction < MIN_BUILDABLE else "no 160 m shore starter"
        return site, None, None, metrics
    if (site["sea"] == "1" and not np.any(kinds == SEA)) or (site["style"] == "RiverDelta" and not np.any(kinds == RIVER)):
        metrics["rejected"] = "missing water type for style"
        return site, None, None, metrics
    if site["style"] == "Islands":
        land, _ = label(~water)
        large_islands = np.count_nonzero(np.bincount(land.ravel())[1:] >= 60)
        if large_islands < 2:
            metrics["rejected"] = "fewer than two substantial land components"
            return site, None, None, metrics
    payload = gzip.compress(TILE_HEADER + encoded.tobytes() + kinds.tobytes() + cover.tobytes(), mtime=0)
    metrics.update(epsg=epsg, bounds=list(bounds))
    return site, payload, render(encoded.astype(np.float32) * .1, cover, water), metrics


def dump_json(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def asset_meta(path, is_folder=False):
    key = path.name if not is_folder else "Terrain"
    folder = "folderAsset: yes\n" if is_folder else ""
    path.with_name(path.name + ".meta").write_text(
        f"fileFormatVersion: 2\nguid: {uuid.uuid5(UNITY_NAMESPACE, key).hex}\n{folder}", encoding="utf-8")


def contact_sheet(selected, report):
    width, picture, caption = 216, 216, 52
    by_style = [[item for item in selected if item[0]["style"] == group] for group in STYLES]
    heights = [34 + (picture + caption) * math.ceil(len(items) / 6) for items in by_style]
    sheet = Image.new("RGB", (width * 6, sum(heights)), "#14222c")
    draw = ImageDraw.Draw(sheet)
    title_font = ImageFont.truetype("DejaVuSans.ttf", 17)
    font = ImageFont.truetype("DejaVuSans.ttf", 12)
    y = 0
    for group, items, group_height in zip(STYLES, by_style, heights):
        draw.text((10, y + 6), f"{group} · {len(items)}", fill="white", font=title_font)
        for i, (site, _, image, metrics) in enumerate(items):
            x = (i % 6) * width
            top = y + 34 + (i // 6) * (picture + caption)
            tile = image.resize((picture, picture), Image.Resampling.LANCZOS)
            point = metrics["starterSample"]
            px = round((point[0] + .5) * picture / SAMPLES)
            py = round((point[1] + .5) * picture / SAMPLES)
            marker = ImageDraw.Draw(tile)
            gutter = picture * (SIDE - PLAYABLE_SIDE) / (2 * SIDE)
            marker.rectangle((gutter, gutter, picture - gutter, picture - gutter), outline="#d5e2df")
            marker.ellipse((px - 3, py - 3, px + 3, py + 3), fill="#ffe075", outline="#2d2410")
            sheet.paste(tile, (x, top))
            title = site["title"]
            if draw.textlength(title, font=font) > width - 12:
                while draw.textlength(title + "…", font=font) > width - 12:
                    title = title[:-1]
                title = title.rstrip() + "…"
            draw.text((x + 6, top + picture + 5), title, fill="white", font=font)
            draw.text((x + 6, top + picture + 24), f"{metrics['buildablePercent']}% đất xây · {site['climate']}",
                      fill="#cfe1e9", font=font)
        y += group_height
    save_contact_sheet(sheet, report / "contact-sheet.webp")


def save_contact_sheet(sheet, path):
    attribution = (TOOL_ROOT / "ATTRIBUTION.md").read_text(encoding="utf-8")
    credits = escape("\n".join(line[2:] for line in attribution.splitlines() if line.startswith("> ")))
    xmp = ('<x:xmpmeta xmlns:x="adobe:ns:meta/">'
           '<rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">'
           '<rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/">'
           f'<dc:rights><rdf:Alt><rdf:li xml:lang="x-default">{credits}</rdf:li></rdf:Alt></dc:rights>'
           '</rdf:Description></rdf:RDF></x:xmpmeta>')
    sheet.save(path, lossless=True, xmp=xmp.encode("utf-8"))



def verify(assets):
    index = json.loads((assets / "catalog.json").read_text(encoding="utf-8"))
    if index["version"] != 1 or index["sizeM"] != SIDE or index["samples"] != SAMPLES:
        raise ValueError("Unknown catalog format")
    rows = index["tiles"]
    names = set()
    total = (assets / "catalog.json").stat().st_size
    for row in rows:
        name = row["id"]
        if name in names or row["style"] not in STYLES or row["climate"] not in CLIMATES:
            raise ValueError(f"Invalid index entry: {name}")
        names.add(name)
        payload = (assets / f"{name}.bytes").read_bytes()
        total += len(payload)
        if len(payload) != row["bytes"] or hashlib.sha256(payload).hexdigest() != row["sha256"]:
            raise ValueError(f"Wrong size or checksum: {name}")
        raw = gzip.decompress(payload)
        size = SAMPLES * SAMPLES
        if len(raw) != HEADER.size + size * 4 or not raw.startswith(TILE_HEADER):
            raise ValueError(f"Wrong tile format: {name}")
        height = np.frombuffer(raw, dtype="<i2", count=size, offset=HEADER.size).reshape(SAMPLES, SAMPLES)
        water, cover = np.frombuffer(raw, dtype=np.uint8, offset=HEADER.size + size * 2).reshape(2, SAMPLES, SAMPLES)
        if water.max() > LAKE or not np.array_equal(height > 0, water == LAND) or np.any(height == 0):
            raise ValueError(f"Invalid water elevations: {name}")
        fraction, starter = playable_metrics(height, water, cover)
        if fraction < MIN_BUILDABLE or starter != row["starterSample"]:
            raise ValueError(f"Ineligible tile: {name}")
    if {row["style"] for row in rows} != set(STYLES) or total > MAX_BYTES:
        raise ValueError("Missing style or over the 15 MB limit")
    if {path.stem for path in assets.glob("*.bytes")} != names:
        raise ValueError("Index and tile files disagree")
    print(f"Verified {len(rows)} tiles, {total:,} bytes including index")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--assets", required=True, type=Path)
    parser.add_argument("--report", type=Path)
    parser.add_argument("--verify-only", action="store_true")
    args = parser.parse_args()
    if args.verify_only:
        verify(args.assets)
        return
    if args.report is None or args.assets.exists():
        parser.error("generate into a new --assets directory with --report; published indexes are immutable")

    gdal.UseExceptions()
    gdal.SetConfigOption("GDAL_DISABLE_READDIR_ON_OPEN", "EMPTY_DIR")
    gdal.SetConfigOption("GDAL_HTTP_MAX_RETRY", "3")
    gdal.SetConfigOption("GDAL_HTTP_RETRY_DELAY", "1")
    gdal.SetConfigOption("GDAL_HTTP_TIMEOUT", "30")
    with (TOOL_ROOT / "catalog_sites.csv").open(encoding="utf-8", newline="") as source:
        sites = list(csv.DictReader(source))
    with concurrent.futures.ThreadPoolExecutor(max_workers=8) as pool:
        candidates = []
        for result in pool.map(make_candidate, sites):
            candidates.append(result)
            print(result[0]["id"], result[3].get("rejected", "eligible"), flush=True)

    write_catalog(candidates, args.assets, args.report)


def write_catalog(candidates, assets, report):
    selected, audit, rows = [], [], []
    total, counts = 0, dict.fromkeys(STYLES, 0)
    for item in candidates:
        site, payload, _, metrics = item
        record = {**site, **metrics}
        audit.append(record)
        group = site["style"]
        if payload is None or counts[group] == SLOTS_PER_STYLE or total + len(payload) > MAX_BYTES - 65536:
            if payload is not None:
                record["rejected"] = "group quota" if counts[group] == SLOTS_PER_STYLE else "byte cap"
            continue
        selected.append(item)
        counts[group] += 1
        total += len(payload)
        rows.append({
            "id": site["id"], "style": group, "title": site["title"], "climate": site["climate"],
            "latitude": float(site["latitude"]), "longitude": float(site["longitude"]),
            "epsg": metrics["epsg"], "bounds": metrics["bounds"], "starterSample": metrics["starterSample"],
            "bytes": len(payload), "sha256": hashlib.sha256(payload).hexdigest(),
        })
    if min(counts.values()) == 0:
        raise SystemExit(f"No assets written; failed to fill all groups: {counts}")
    assets.mkdir(parents=True)
    report.mkdir(parents=True, exist_ok=True)
    asset_meta(assets, is_folder=True)
    for site, payload, _, _ in selected:
        output = assets / f"{site['id']}.bytes"
        output.write_bytes(payload)
        asset_meta(output)
    manifest = assets / "catalog.json"
    dump_json(manifest, {"version": 1, "sizeM": SIDE, "samples": SAMPLES, "tiles": rows})
    asset_meta(manifest)
    dump_json(report / "audit.json", audit)
    contact_sheet(selected, report)
    verify(assets)


if __name__ == "__main__":
    main()
