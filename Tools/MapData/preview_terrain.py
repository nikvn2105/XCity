#!/usr/bin/env python3
"""Build shaded 8 km terrain previews directly from the public COGs."""
import argparse
import concurrent.futures
import gzip
import json
import math
from pathlib import Path

import numpy as np
from osgeo import gdal, osr
from PIL import Image, ImageDraw, ImageFont, PngImagePlugin
from scipy.ndimage import distance_transform_edt, gaussian_filter, label

SIDE = 8000
SAMPLES = 267
PIXEL = SIDE / SAMPLES
PLAYABLE_SIDE = 5120
MAX_SLOPE = math.tan(math.radians(22))
DEM = "https://copernicus-dem-30m.s3.amazonaws.com"
COVER = "https://esa-worldcover.s3.eu-central-1.amazonaws.com/v200/2021/map"
SITES = {
    "mekong": ("Sông Tiền, Sa Đéc, Việt Nam", 10.333, 105.768),
    "lang-co": ("Lăng Cô, Việt Nam", 16.244, 108.075),
    "mai-chau": ("Mai Châu, Việt Nam", 20.658, 105.076),
    "lofoten": ("Lofoten, Na Uy", 68.245, 14.193),
    "aurlandsfjord": ("Aurlandsfjord, Na Uy", 60.924, 7.126),
    "namibia": ("Sandwich Harbour, Namibia", -23.369, 14.486),
    "amazon": ("Amazon · sông Purus, Brazil", -7.257, -64.814),
    "bohinj": ("Hồ Bohinj, Slovenia", 46.284, 13.856),
}
# ESA classes, in code order. Color is a cartographic aid, not part of the terrain.
COLORS = {
    0: (164, 151, 114), 10: (72, 112, 72), 20: (136, 144, 89),
    30: (150, 166, 106), 40: (176, 181, 109), 50: (172, 153, 134),
    60: (203, 176, 131), 70: (224, 232, 236), 80: (32, 102, 139),
    90: (104, 142, 116), 95: (71, 123, 101), 100: (158, 160, 136),
}


def wgs84():
    srs = osr.SpatialReference()
    srs.ImportFromEPSG(4326)
    srs.SetAxisMappingStrategy(osr.OAMS_TRADITIONAL_GIS_ORDER)
    return srs


def hemisphere(lat, lon):
    return f"{'N' if lat >= 0 else 'S'}{abs(lat):02}{'E' if lon >= 0 else 'W'}{abs(lon):03}"


def dem_url(lat, lon):
    tile = hemisphere(lat, lon)
    name = f"Copernicus_DSM_COG_10_{tile[:3]}_00_{tile[3:]}_00_DEM"
    return f"{DEM}/{name}/{name}.tif"


def cover_url(lat, lon):
    return f"{COVER}/ESA_WorldCover_10m_2021_v200_{hemisphere(lat, lon)}_Map.tif"


def grid(lat, lon):
    epsg = (32600 if lat >= 0 else 32700) + int((lon + 180) // 6) + 1
    utm = osr.SpatialReference()
    utm.ImportFromEPSG(epsg)
    x, y, _ = osr.CoordinateTransformation(wgs84(), utm).TransformPoint(lon, lat)
    half = SIDE / 2
    bounds = x - half, y - half, x + half, y + half
    to_lonlat = osr.CoordinateTransformation(utm, wgs84())
    corners = [to_lonlat.TransformPoint(a, b) for a in bounds[::2] for b in bounds[1::2]]
    lonlat = (min(p[0] for p in corners), min(p[1] for p in corners),
              max(p[0] for p in corners), max(p[1] for p in corners))
    return epsg, bounds, lonlat


def tile_urls(extent, step, url_for):
    west, south, east, north = extent
    return [url_for(y, x)
            for y in range(math.floor(south / step) * step, math.floor(north / step) * step + 1, step)
            for x in range(math.floor(west / step) * step, math.floor(east / step) * step + 1, step)]


def read_raster(urls, epsg, bounds, samples, algorithm, fill):
    sources = [gdal.Open(f"/vsicurl/{url}") for url in urls]
    result = gdal.Warp("", sources, format="MEM", dstSRS=f"EPSG:{epsg}", outputBounds=bounds,
                       width=samples, height=samples, resampleAlg=algorithm, dstNodata=fill,
                       outputType=gdal.GDT_Float32 if algorithm == "bilinear" else gdal.GDT_Byte)
    if result is None:
        raise RuntimeError("Failed to reproject public source tiles")
    return result.ReadAsArray()


def process(elevation, cover):
    if np.any(~np.isfinite(elevation)):
        raise ValueError("Missing or invalid elevation samples")
    # WorldCover class 80 is permanent water. Ocean outside valid land-cover coverage
    # is accepted only where the real elevation model independently reports sea level.
    water = (cover == 80) | ((cover == 0) & (np.abs(elevation) < 0.05))
    if not np.any(~water):
        raise ValueError("Crop is entirely water")
    if np.any((cover == 0) & ~water):
        raise ValueError("Missing WorldCover samples on land")
    land = ~water
    if water.any():
        shore = distance_transform_edt(land, sampling=PIXEL)
        # Ignore mixed shoreline pixels when estimating the original water surface.
        wetted = distance_transform_edt(water, sampling=PIXEL)
        interior = wetted >= 2 * PIXEL
        water_components, _ = label(water)
        # Smooth only within each connected body, so nearby lakes cannot share a datum.
        weights = np.zeros_like(elevation)
        for region in np.unique(water_components[water]):
            component = water_components == region
            core = component & interior
            if not core.any():
                weights[component] = np.median(elevation[component])
                continue
            # Inland water may have a gentle longitudinal gradient. Use its local
            # reference rather than tilting the synthetic navigable bed.
            weighted = gaussian_filter(np.where(core, elevation, 0), 3)
            support = gaussian_filter(core.astype(np.float32), 3)
            surface = np.divide(weighted, support, out=np.zeros_like(weighted), where=support > 0)
            nearest = distance_transform_edt(~core, return_distances=False, return_indices=True)
            weights[component] = surface[tuple(nearest[:, component])]
        closest = distance_transform_edt(land, return_distances=False, return_indices=True)
        relative = elevation - weights[tuple(closest)]
        raw_land = np.maximum(relative, np.minimum(1.0, shore * .02))
        # Keep the edge shallow; channels at least three pixels across have a core > 2.5 m.
        bed = -np.minimum(18.0, .35 + .05 * np.maximum(0, wetted - PIXEL / 2))
    else:
        raw_land = np.maximum(elevation - elevation.min(), .1)
        bed = np.zeros_like(elevation)
    # Identity below 20 m, progressively flatten high relief without capping peaks.
    compressed = np.minimum(raw_land, 20.0) + 72.0 * np.log1p(np.maximum(0, raw_land - 20) / 72.0)
    heights = np.where(land, compressed, bed).astype(np.float32)
    raw = np.where(land, raw_land, bed).astype(np.float32)
    # Round before measurements so the preview and metrics describe the same encoded tile.
    encoded = np.rint(heights * 10).astype("<i2")
    return encoded, water, raw


def land_stats(heights, raw, water, cover):
    def slope(values):
        dy, dx = np.gradient(values, PIXEL)
        return np.hypot(dx, dy)

    land = ~water
    usable = land & (cover != 70) & (slope(heights) <= MAX_SLOPE)
    half = int((SAMPLES * PLAYABLE_SIDE / SIDE) // 2)
    center = slice(SAMPLES // 2 - half, SAMPLES // 2 + half + 1)
    playable = np.s_[center, center]
    return {
        "buildable_percent": round(float(usable.mean()) * 100, 1),
        "buildable_center_percent": round(float(usable[playable].mean()) * 100, 1),
        "water_percent": round(float(water.mean()) * 100, 1),
        "deep_water_percent_of_water": round(float((heights[water] < -2.5).mean()) * 100, 1) if water.any() else 0,
        "raw_land_slope_p95_deg": round(math.degrees(math.atan(np.percentile(slope(raw)[land], 95))), 1),
        "compressed_land_slope_p95_deg": round(math.degrees(math.atan(np.percentile(slope(heights)[land], 95))), 1),
    }


def render(heights, cover, water):
    dy, dx = np.gradient(gaussian_filter(np.maximum(heights, 0), .55), PIXEL)
    # Steepen shading normals so the preview shows the terrain on a flat display.
    dx *= 1.8
    dy *= 1.8
    normal = np.sqrt(dx * dx + dy * dy + 1)
    lighting = np.clip((.72 + .52 * dx + .46 * dy) / normal, -.16, 1)
    shade = .51 + .54 * lighting
    palette = np.array([COLORS.get(i, COLORS[0]) for i in range(256)], dtype=np.float32)
    colors = palette[cover] * shade[..., None]
    depth = np.clip(-heights / 7, 0, 1)[..., None]
    colors = np.where(water[..., None], (1 - depth) * [71, 131, 152] + depth * [30, 76, 110], colors)
    return Image.fromarray(np.uint8(np.clip(colors, 0, 255))).resize((640, 640), Image.Resampling.BICUBIC)


def build_site(identifier):
    title, lat, lon = SITES[identifier]
    epsg, bounds, extent = grid(lat, lon)
    dem_sources = tile_urls(extent, 1, dem_url)
    cover_sources = tile_urls(extent, 3, cover_url)
    dem = read_raster(dem_sources, epsg, bounds, SAMPLES, "bilinear", float("nan"))
    cover = read_raster(cover_sources, epsg, bounds, SAMPLES, "near", 0)
    encoded, water, raw = process(dem, cover)
    heights = encoded.astype(np.float32) / 10
    # 2 bytes height, 1 byte water, 1 byte ESA class per sample, row-major planes.
    payload = gzip.compress(encoded.tobytes() + water.astype(np.uint8).tobytes() + cover.tobytes(), mtime=0)
    stats = land_stats(heights, raw, water, cover)
    stats.update(id=identifier, title=title, latitude=lat, longitude=lon, epsg=epsg,
                 source_dem=dem_sources, source_cover=cover_sources, compressed_bytes=len(payload))
    result = render(heights, cover, water)
    return stats, result


def card(result, stats, pixel_size, font):
    card = Image.new("RGB", (pixel_size, pixel_size + 90), (20, 30, 37))
    card.paste(result.resize((pixel_size, pixel_size), Image.Resampling.LANCZOS))
    draw = ImageDraw.Draw(card)
    y = pixel_size + 8
    draw.text((12, y), stats["title"], (255, 255, 255), font=font)
    draw.text((12, y + 24), f"8 × 8 km · Đất xây được {stats['buildable_percent']}% · Nước {stats['water_percent']}%",
              (205, 220, 225), font=font)
    draw.text((12, y + 48), f"Vùng giữa {stats['buildable_center_percent']}% xây được · {stats['compressed_bytes'] / 1024:.0f} KiB",
              (205, 220, 225), font=font)
    return card


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--site", choices=SITES, action="append", help="Repeat to process selected crops")
    parser.add_argument("--font", default="DejaVuSans.ttf")
    args = parser.parse_args()
    gdal.UseExceptions()
    gdal.SetConfigOption("GDAL_DISABLE_READDIR_ON_OPEN", "EMPTY_DIR")
    gdal.SetConfigOption("GDAL_HTTP_MAX_RETRY", "3")
    gdal.SetConfigOption("GDAL_HTTP_TIMEOUT", "30")
    sites = args.site or list(SITES)
    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
        # Publish only when all selected crops were obtained and validated.
        results = list(pool.map(build_site, sites))
    args.output.mkdir(parents=True, exist_ok=True)
    credits = PngImagePlugin.PngInfo()
    attribution = Path(__file__).with_name("ATTRIBUTION.md").read_text(encoding="utf-8")
    credits.add_itxt("Attribution", "\n".join(line[2:] for line in attribution.splitlines() if line.startswith("> ")))
    size = 390
    font = ImageFont.truetype(args.font, 16)
    sheet = Image.new("RGB", (size * min(4, len(results)), (size + 90) * math.ceil(len(results) / 4)), (20, 30, 37))
    report = []
    for i, (stats, image) in enumerate(results):
        report.append(stats)
        card(image, stats, 640, ImageFont.truetype(args.font, 19)).save(args.output / f"{stats['id']}.png", pnginfo=credits)
        sheet.paste(card(image, stats, size, font), (i % 4 * size, i // 4 * (size + 90)))
        print(f"{stats['id']}  {stats['buildable_percent']}% buildable  {stats['compressed_bytes']} bytes", flush=True)
    sheet.save(args.output / "contact-sheet.png", pnginfo=credits)
    (args.output / "metrics.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
