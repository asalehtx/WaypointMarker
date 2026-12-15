#!/usr/bin/env python3
# WaypointMarker - Copyright (C) 2026 asalehtx
# SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
# Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
"""Makes res/mapart.bin.gz: the pictures the map is drawn with (1.17; the landmark's symbol since 1.19).

They are Mattekar's, MIT-licensed and drawn for its map (NOTICE.md has the license and where each comes from):
the symbols of the kinds of place, the compass rose's ink and fill, and the page's fibre and aged edge. The map
draws them pixel by pixel inside the plugin, so they are kept here as small pictures:

    python3 -I tools/make_mapart.py <mattekar>/ue/SourceArt/Mattekar/UI [out.bin.gz]

Needs Pillow. The file in res/ was made with Pillow 12.3.0 from Mattekar's snapshot c0689d3; the pictures it was
made from and their SHA-256 are in NOTICE.md.

The file, gzipped, little-endian:
    "WMA1", u8 pictures
    per picture: u8 name length, the name (ASCII), u16 width, u16 height, u8 channels, width*height*channels bytes
channels 1: how much of the pixel it covers (0-255); 4: red, green, blue and coverage, the colors not
multiplied by the coverage. Rows from the top.
"""
import gzip
import io
import struct
import sys

# (name in the file, picture in Mattekar's source art, its size here)
SYMBOLS = ("city", "dungeon", "landmark", "lifestone", "outpost", "portal", "settlement", "star", "vendor")     # (landmark: 1.19)
SYMBOL_SIDE = 48            # the map draws them at up to 36 pixels and makes the smaller sizes from this
ROSE_WIDTH = 112            # the rose is drawn 64 to 112 pixels wide
FIBRE_SIDE = 192            # the fibre tile, drawn with a period of 512 to 1024 pixels (a texel two to five pixels: it is soft)
EDGE_SIDE = 200             # the aged edge, a box whose corners (a quarter of it each way) are drawn 100 pixels wide


def premultiplied_resize(image, size):
    """A picture with coverage made smaller without dark fringes: shrunk with its colors multiplied by coverage."""
    from PIL import Image
    image = image.convert("RGBA")
    r, g, b, a = image.split()
    pre = Image.merge("RGBA", [Image.composite(c, Image.new("L", image.size, 0), a) for c in (r, g, b)] + [a])
    # (composite with the coverage as mask is c * a / 255: the colors multiplied)
    small = pre.resize(size, Image.LANCZOS)
    sr, sg, sb, sa = small.split()
    out = bytearray()
    for (pr, pg, pb, pa) in zip(sr.tobytes(), sg.tobytes(), sb.tobytes(), sa.tobytes()):
        if pa == 0:
            out += b"\0\0\0\0"
        else:
            out += bytes((min(255, (pr * 255 + pa // 2) // pa), min(255, (pg * 255 + pa // 2) // pa), min(255, (pb * 255 + pa // 2) // pa), pa))
    return bytes(out)


def coverage(image, size):
    """Only how much of each pixel a white-on-coverage layer covers."""
    from PIL import Image
    a = image.convert("RGBA").split()[3]
    return a.resize(size, Image.LANCZOS).tobytes()


def picture(name, width, height, channels, data):
    if len(data) != width * height * channels:
        raise SystemExit("%s: %d bytes for %dx%dx%d" % (name, len(data), width, height, channels))
    n = name.encode("ascii")
    return struct.pack("<B", len(n)) + n + struct.pack("<HHB", width, height, channels) + data


def build(source):
    from PIL import Image
    pictures = []
    for s in SYMBOLS:
        im = Image.open("%s/MapSymbols/map_symbol_%s_128.png" % (source, s))
        pictures.append(picture("symbol_" + s, SYMBOL_SIDE, SYMBOL_SIDE, 4, premultiplied_resize(im, (SYMBOL_SIDE, SYMBOL_SIDE))))
    for layer in ("ink", "fill"):
        im = Image.open("%s/MapOrnaments/map_rose_%s_256.png" % (source, layer))
        height = int(round(ROSE_WIDTH * im.size[1] / float(im.size[0])))
        pictures.append(picture("rose_" + layer, ROSE_WIDTH, height, 1, coverage(im, (ROSE_WIDTH, height))))
    im = Image.open("%s/MapVellum/map_vellum_fibre_512.png" % source)
    pictures.append(picture("fibre", FIBRE_SIDE, FIBRE_SIDE, 1, coverage(im, (FIBRE_SIDE, FIBRE_SIDE))))
    im = Image.open("%s/MapVellum/map_vellum_edge_1024.png" % source)
    pictures.append(picture("edge", EDGE_SIDE, EDGE_SIDE, 1, coverage(im, (EDGE_SIDE, EDGE_SIDE))))
    out = bytearray(b"WMA1")
    out.append(len(pictures))
    for p in pictures:
        out += p
    return bytes(out), len(pictures)


def main(argv):
    if len(argv) < 2:
        raise SystemExit(__doc__)
    target = argv[2] if len(argv) > 2 else "res/mapart.bin.gz"
    data, count = build(argv[1])
    buf = io.BytesIO()
    with gzip.GzipFile(fileobj=buf, mode="wb", compresslevel=9, mtime=0) as z:     # no time stamp: the same bytes every time
        z.write(data)
    with open(target, "wb") as f:
        f.write(buf.getvalue())
    print("%s: %d bytes (%d before gzip), %d pictures" % (target, len(buf.getvalue()), len(data), count))


if __name__ == "__main__":
    main(sys.argv)
