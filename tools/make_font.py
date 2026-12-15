#!/usr/bin/env python3
# WaypointMarker - Copyright (C) 2026 asalehtx
# SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
# Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
"""Makes res/mapfont.bin.gz: the letters the map writes its names with (1.16; Fira Sans since 1.17).

The map is drawn pixel by pixel inside the plugin, so its letters are small pictures too: every character
of five faces of Fira Sans, each as a little grid of how much ink a pixel has (0-255). Fira Sans is under the
SIL Open Font License 1.1 (NOTICE.md has it), which lets it be passed on like this.

    python3 -I tools/make_font.py <folder with FiraSans-Regular.ttf and FiraSans-Bold.ttf> [out.bin.gz]

Needs Pillow. The file in res/ was made with Pillow 12.3.0 from Fira Sans 4.203 as Google Fonts has it (the
SHA-256 of the two files are in NOTICE.md); another version of either may draw a pixel here and there
differently, which is why the file is kept in the repository.

The faces, in order: the names of places (Regular, 12 pixels), of towns (Regular, 15), and of regions (Bold,
19, 16 and 14: from close to far). The sizes are those Mattekar's map has on screen.

The file, gzipped, little-endian:
    "WMF1", u8 faces
    per face:  u8 pixel size, u8 ascent, u8 descent, u8 line height, u16 glyphs
    per glyph: u16 character, u8 advance, i8 left, i8 top, u8 width, u8 height, width*height bytes of ink
left: pixels from the pen to the picture's left edge. top: pixels from the line the letters stand on up to
the picture's top edge.
"""
import gzip
import io
import struct
import sys

FACES = (("FiraSans-Regular.ttf", 12), ("FiraSans-Regular.ttf", 15), ("FiraSans-Bold.ttf", 19), ("FiraSans-Bold.ttf", 16), ("FiraSans-Bold.ttf", 14))
# Latin letters, digits and signs, and the accented letters of western Europe
CHARS = [chr(c) for c in range(32, 127)] + [chr(c) for c in range(0xA1, 0x100)]


def build(folder):
    import os
    from PIL import ImageFont
    out = bytearray(b"WMF1")
    out.append(len(FACES))
    for name, size in FACES:
        font = ImageFont.truetype(os.path.join(folder, name), size)
        ascent, descent = font.getmetrics()
        glyphs = bytearray()
        count = 0
        for ch in CHARS:
            advance = int(round(font.getlength(ch)))
            mask = font.getmask(ch, mode="L")
            width, height = mask.size
            left, top = 0, 0
            ink = b""
            if width and height:
                box = font.getbbox(ch)                  # the picture's place, measured from the top of the line
                left = box[0]
                top = ascent - box[1]
                ink = bytes(mask)
                if len(ink) != width * height:
                    raise SystemExit("unexpected glyph data for %r" % ch)
            if not (0 <= advance < 256 and -128 <= left < 128 and -128 <= top < 128 and width < 256 and height < 256):
                raise SystemExit("a glyph of %r does not fit the file's fields" % ch)
            glyphs += struct.pack("<HBbbBB", ord(ch), advance, left, top, width, height) + ink
            count += 1
        out += struct.pack("<BBBBH", size, ascent, descent, ascent + descent, count) + glyphs
    return bytes(out)


def main(argv):
    if len(argv) < 2:
        raise SystemExit(__doc__)
    target = argv[2] if len(argv) > 2 else "res/mapfont.bin.gz"
    data = build(argv[1])
    buf = io.BytesIO()
    with gzip.GzipFile(fileobj=buf, mode="wb", compresslevel=9, mtime=0) as z:     # no time stamp: the same bytes every time
        z.write(data)
    with open(target, "wb") as f:
        f.write(buf.getvalue())
    print("%s: %d bytes (%d before gzip), %d faces, %d characters each" % (target, len(buf.getvalue()), len(data), len(FACES), len(CHARS)))


if __name__ == "__main__":
    main(sys.argv)
