#!/usr/bin/env python3
"""Build the UI Toolkit fonts in Assets/Resources/UI/Fonts and check they cover every displayed character.

Usage: python3 .github/scripts/build-ui-fonts.py SYMBOLS_TTF SYMBOLS_CODEPOINTS BE_VIETNAM_PRO_DIR INTER_TTF
  SYMBOLS_TTF, SYMBOLS_CODEPOINTS: MaterialSymbolsRounded[FILL,GRAD,opsz,wght].ttf and .codepoints from
      https://github.com/google/material-design-icons/tree/master/variablefont (Apache 2.0)
  BE_VIETNAM_PRO_DIR: BeVietnamPro-{Regular,Medium,SemiBold,Bold}.ttf from
      https://github.com/google/fonts/tree/main/ofl/bevietnampro (OFL)
  INTER_TTF: Inter[opsz,wght].ttf from https://github.com/google/fonts/tree/main/ofl/inter (OFL)

XCitySymbols.ttf: Material Symbols Rounded outline (FILL 0, GRAD 0, opsz 24, wght 400) with only the glyphs named
in Assets/Scripts/UiIcon.cs, mapped to UiIcon's own codepoints so the constants also work with the old icon font.
BeVietnamPro-*.ttf: copies of Be Vietnam Pro with any character a C# string literal uses but the font lacks (arrows,
for example) taken from Inter at the same weight and scaled to the same cap height. Needs fontTools.
"""
import re
import sys
from pathlib import Path

from fontTools import subset
from fontTools.misc.roundTools import otRound
from fontTools.pens.recordingPen import DecomposingRecordingPen
from fontTools.pens.transformPen import TransformPen
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer

ROOT = Path(__file__).resolve().parents[2]
FONTS = ROOT / "Assets/Resources/UI/Fonts"
WEIGHTS = {"Regular": 400, "Medium": 500, "SemiBold": 600, "Bold": 700}
ICON_RE = re.compile(r'const string (\w+) = "\\u([0-9a-fA-F]{4})"; // ([a-z0-9_]+)')
LITERAL_RE = re.compile(r'"(?:[^"\\\n]|\\.)*"')


def icons():
    found = ICON_RE.findall((ROOT / "Assets/Scripts/UiIcon.cs").read_text(encoding="utf-8"))
    if not found:
        sys.exit("No UiIcon constants with a symbol name comment.")
    return [(name, int(code, 16), symbol) for name, code, symbol in found]


def displayed_chars():
    chars = {chr(c) for c in range(0x20, 0x7F)}
    for source in (ROOT / "Assets/Scripts").rglob("*.cs"):
        for literal in LITERAL_RE.findall(source.read_text(encoding="utf-8")):
            text = re.sub(r"\\u([0-9a-fA-F]{4})", lambda m: chr(int(m.group(1), 16)), literal[1:-1])
            chars.update(c for c in text if ord(c) > 0x7E and not 0xE000 <= ord(c) <= 0xF8FF)
    return chars


def build_symbols(variable_font, codepoints_file):
    by_name = dict((n, int(c, 16)) for n, c in
                   (line.split() for line in Path(codepoints_file).read_text(encoding="utf-8").splitlines()))
    font = instancer.instantiateVariableFont(
        TTFont(variable_font), {"FILL": 0, "GRAD": 0, "opsz": 24, "wght": 400})
    source = font.getBestCmap()
    mapping = {}
    for name, code, symbol in icons():
        if by_name.get(symbol) not in source:
            sys.exit(f"UiIcon.{name}: Material Symbols has no glyph named {symbol}.")
        mapping[code] = source[by_name[symbol]]
    for table in font["cmap"].tables:
        if table.isUnicode():
            table.cmap = dict(mapping)
    options = subset.Options()
    options.layout_features = []
    options.hinting = False
    options.name_IDs = [0, 1, 2, 3, 4, 5, 6]
    subsetter = subset.Subsetter(options)
    subsetter.populate(unicodes=mapping.keys())
    subsetter.subset(font)
    for record in font["name"].names:
        if record.nameID in (1, 4):
            record.string = "XCity Symbols"
        elif record.nameID == 6:
            record.string = "XCitySymbols"
    font.save(FONTS / "XCitySymbols.ttf")


def build_text(source_dir, inter_path):
    chars = displayed_chars()
    for weight, value in WEIGHTS.items():
        font = TTFont(Path(source_dir) / f"BeVietnamPro-{weight}.ttf")
        missing = sorted(c for c in chars if ord(c) not in font.getBestCmap())
        if missing:
            donor = instancer.instantiateVariableFont(TTFont(inter_path), {"opsz": 14, "wght": value})
            add_glyphs(font, donor, missing)
        if "DSIG" in font:
            del font["DSIG"]  # the signature no longer matches once glyphs are added
        font.save(FONTS / f"BeVietnamPro-{weight}.ttf")
        print(f"BeVietnamPro-{weight}: added {''.join(missing) or 'nothing'}")


def add_glyphs(font, donor, chars):
    scale = font["OS/2"].sCapHeight / donor["OS/2"].sCapHeight
    donor_cmap, donor_glyphs = donor.getBestCmap(), donor.getGlyphSet()
    for char in chars:
        if ord(char) not in donor_cmap:
            sys.exit(f"Inter has no glyph for U+{ord(char):04X} ({char}).")
        source = donor_cmap[ord(char)]
        recording = DecomposingRecordingPen(donor_glyphs)
        donor_glyphs[source].draw(recording)
        pen = TTGlyphPen(None)
        recording.replay(TransformPen(pen, (scale, 0, 0, scale, 0, 0)))
        glyph = pen.glyph()
        name = f"uni{ord(char):04X}"
        font["glyf"][name] = glyph
        glyph.recalcBounds(font["glyf"])
        font["hmtx"][name] = (otRound(donor["hmtx"][source][0] * scale), getattr(glyph, "xMin", 0))
        for table in font["cmap"].tables:
            if table.isUnicode():
                table.cmap[ord(char)] = name


def check():
    font = TTFont(FONTS / "XCitySymbols.ttf")
    cmap, glyf = font.getBestCmap(), font["glyf"]
    missing = [name for name, code, _ in icons() if code not in cmap or glyf[cmap[code]].numberOfContours == 0]
    if missing:
        sys.exit(f"XCitySymbols.ttf lacks glyphs for: {', '.join(missing)}")
    print(f"symbols: {len(cmap)} glyphs, {(FONTS / 'XCitySymbols.ttf').stat().st_size // 1024} KB")
    chars = displayed_chars()
    for weight in WEIGHTS:
        cmap = TTFont(FONTS / f"BeVietnamPro-{weight}.ttf").getBestCmap()
        missing = sorted(c for c in chars if ord(c) not in cmap)
        if missing:
            sys.exit(f"BeVietnamPro-{weight} lacks: {' '.join(f'U+{ord(c):04X}' for c in missing)}")
    print(f"text: all {len(chars)} characters covered in {len(WEIGHTS)} weights")


if __name__ == "__main__":
    if len(sys.argv) != 5:
        sys.exit(__doc__)
    build_symbols(sys.argv[1], sys.argv[2])
    build_text(sys.argv[3], sys.argv[4])
    check()
