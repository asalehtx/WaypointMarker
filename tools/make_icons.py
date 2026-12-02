#!/usr/bin/env python3
# WaypointMarker - Copyright (C) 2026 asalehtx
# SPDX-License-Identifier: AGPL-3.0-only (see LICENSE)
# Additional terms under section 7 of that license apply: see "Additional terms" in NOTICE.md.
"""Draws WaypointMarker's pictures: a gold "!", a gold "?" and a gold diamond, each with a dark outline,
128x128 PNG with transparency. Since 1.12 also all three in green and in gray, for quests below your level.

usage: make_icons.py <output dir>
Original artwork, drawn from plain shapes and a free font (DejaVu / Liberation). Needs Pillow.
"""
import os
import sys
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

S = 512            # draw big, shrink for smooth edges
OUT = 128
TOP = (255, 232, 110)
BOTTOM = (245, 160, 0)
EDGE = (52, 30, 0)
GOLD = (TOP, BOTTOM, EDGE)
GREEN = ((176, 246, 132), (38, 164, 44), (6, 44, 10))       # a quest somewhat below your level
GRAY = ((232, 232, 228), (136, 136, 132), (30, 30, 28))     # a quest far below it


def gradient(top=TOP, bottom=BOTTOM):
    g = Image.new("RGB", (S, S))
    px = g.load()
    for y in range(S):
        t = y / float(S - 1)
        c = tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(3))
        for x in range(S):
            px[x, y] = c
    return g


def bang_mask():
    m = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(m)
    cx = S // 2
    # the bar: wide rounded top, tapering down
    top, bottom, w_top, w_bottom = 74, 312, 76, 38
    d.polygon([(cx - w_top, top + 40), (cx + w_top, top + 40), (cx + w_bottom, bottom), (cx - w_bottom, bottom)], fill=255)
    d.ellipse([cx - w_top, top - 22, cx + w_top, top + 102], fill=255)
    d.ellipse([cx - w_bottom, bottom - w_bottom, cx + w_bottom, bottom + w_bottom], fill=255)
    # the dot
    r = 56
    cy = 408
    d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=255)
    return m


def question_mask():
    m = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(m)
    font = None
    for path in ("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
                 "/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf",
                 "/usr/share/fonts/truetype/dejavu/DejaVuSerif-Bold.ttf"):
        if os.path.isfile(path):
            font = ImageFont.truetype(path, 520)
            break
    if font is None:
        raise SystemExit("no bold font found")
    box = d.textbbox((0, 0), "?", font=font)
    w, h = box[2] - box[0], box[3] - box[1]
    d.text(((S - w) // 2 - box[0], (S - h) // 2 - box[1]), "?", font=font, fill=255)
    return m


def diamond_mask():
    """The marker for the exact spot: a diamond standing on its tip, a little taller than wide."""
    m = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(m)
    cx = cy = S // 2
    half_w, half_h = 150, 205
    d.polygon([(cx, cy - half_h), (cx + half_w, cy), (cx, cy + half_h), (cx - half_w, cy)], fill=255)
    return m.filter(ImageFilter.GaussianBlur(4)).point(lambda v: 255 if v > 127 else 0)   # take the needle points off


def render(mask, colors=GOLD):
    top, bottom, edge = colors
    outline = mask.filter(ImageFilter.MaxFilter(31))                 # the dark edge, 15 px all round at 512
    halo = outline.filter(ImageFilter.MaxFilter(21)).filter(ImageFilter.GaussianBlur(14))

    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    black = Image.new("RGBA", (S, S), (0, 0, 0, 255))
    img.paste(black, (0, 0), halo.point(lambda v: int(v * 0.45)))    # soft shadow so it reads against a bright sky
    img.paste(Image.new("RGBA", (S, S), edge + (255,)), (0, 0), outline)
    img.paste(gradient(top, bottom).convert("RGBA"), (0, 0), mask)

    # a soft highlight down the left side
    shifted = ImageChops.offset(mask, 14, 10)
    light = ImageChops.subtract(mask, shifted).filter(ImageFilter.GaussianBlur(3))
    img.paste(Image.new("RGBA", (S, S), (255, 255, 255, 255)), (0, 0), light.point(lambda v: int(v * 0.55)))
    return img.resize((OUT, OUT), Image.LANCZOS)


def main():
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    render(bang_mask()).save(os.path.join(out, "bang.png"), optimize=True)
    render(question_mask()).save(os.path.join(out, "question.png"), optimize=True)
    render(diamond_mask()).save(os.path.join(out, "diamond.png"), optimize=True)
    render(bang_mask(), GREEN).save(os.path.join(out, "bang_green.png"), optimize=True)
    render(bang_mask(), GRAY).save(os.path.join(out, "bang_gray.png"), optimize=True)
    render(question_mask(), GREEN).save(os.path.join(out, "question_green.png"), optimize=True)
    render(question_mask(), GRAY).save(os.path.join(out, "question_gray.png"), optimize=True)
    render(diamond_mask(), GREEN).save(os.path.join(out, "diamond_green.png"), optimize=True)
    render(diamond_mask(), GRAY).save(os.path.join(out, "diamond_gray.png"), optimize=True)
    # a preview on sky, on sand and on dark, to judge contrast by eye
    sky, sand, dark = (204, 199, 215), (153, 113, 77), (40, 44, 36)
    tiles = [(n, bg) for bg in (sky, sand, dark) for n in ("bang", "bang_green", "bang_gray", "question", "question_green", "question_gray", "diamond", "diamond_green", "diamond_gray")]
    prev = Image.new("RGBA", (OUT * len(tiles), OUT), (0, 0, 0, 255))
    for i, (name, bg) in enumerate(tiles):
        tile = Image.new("RGBA", (OUT, OUT), bg + (255,))
        icon = Image.open(os.path.join(out, name + ".png"))
        tile.alpha_composite(icon)
        prev.paste(tile, (i * OUT, 0))
    prev.save(os.path.join(out, "_preview.png"))


if __name__ == "__main__":
    main()
