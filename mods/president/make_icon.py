#!/usr/bin/env python3
"""Draw the Chainsaw weapon icon as 32x32 pixel art, scaled x4 to 128x128.

  python3 mods/president/make_icon.py

Same layout as the Pikachu Thunderbolt icon: a round dark badge with an inner
ring and the weapon across it, here a chainsaw dripping a few blood-red drops.
Writes content/chainsaw-icon.png.
"""
import math
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parent
INK = (16, 10, 14, 255)
ORANGE, ORANGE_LIGHT, ORANGE_DARK = (238, 108, 22, 255), (255, 172, 70, 255), (168, 60, 14, 255)
HANDLE, HANDLE_LIGHT = (96, 98, 110, 255), (150, 152, 164, 255)
BAR, BAR_LIGHT = (84, 90, 102, 255), (132, 140, 154, 255)
TOOTH, TOOTH_DARK = (230, 234, 240, 255), (44, 46, 54, 255)
BLOOD, BLOOD_DARK, BLOOD_LIGHT = (200, 20, 30, 255), (120, 8, 18, 255), (255, 104, 104, 255)

# The saw runs from the engine (lower left) to the bar tip (upper right):
# u along the saw, v across it (positive toward the lower-right edge).
ORIGIN = (12.0, 19.5)
R2 = math.sqrt(0.5)


def at(u, v):
    return (ORIGIN[0] + (u + v) * R2, ORIGIN[1] + (v - u) * R2)


def quad(u0, u1, v0, v1):
    return [at(u0, v0), at(u1, v0), at(u1, v1), at(u0, v1)]


def saw_layer():
    layer = Image.new('RGBA', (32, 32))
    d = ImageDraw.Draw(layer)
    # guide bar with a rounded nose
    bar = quad(3.0, 15.8, -1.9, 1.9) + [at(16.9, 1.3), at(17.4, 0.0), at(16.9, -1.3)]
    d.polygon([bar[0], bar[1], bar[4], bar[5], bar[6], bar[2], bar[3]], fill=BAR)
    d.line([at(4.0, -0.8), at(15.0, -0.8)], fill=BAR_LIGHT)
    # rear handle loop and wrap-around top handle
    d.polygon(quad(-6.8, -3.0, -1.8, 2.4), fill=HANDLE)
    d.polygon(quad(-5.6, -3.8, -0.4, 1.0), fill=(0, 0, 0, 0))
    d.line([at(-2.6, -3.0), at(-2.6, -6.0), at(2.4, -6.0), at(2.4, -3.0)], fill=HANDLE, width=2)
    d.line([at(-2.0, -6.4), at(2.0, -6.4)], fill=HANDLE_LIGHT)
    # engine housing with a lit upper side and a shaded lower side
    d.polygon(quad(-3.8, 3.8, -3.3, 3.3), fill=ORANGE)
    d.polygon(quad(-3.2, 3.2, -3.3, -2.2), fill=ORANGE_LIGHT)
    d.polygon(quad(-3.8, 3.8, 2.2, 3.3), fill=ORANGE_DARK)
    return layer


def main():
    im = Image.new('RGBA', (32, 32))
    d = ImageDraw.Draw(im)
    d.ellipse((3, 3, 28, 28), fill=(38, 30, 38, 255), outline=(14, 10, 14, 255), width=2)
    d.ellipse((6, 6, 25, 25), outline=(132, 30, 38, 255), width=1)
    saw = saw_layer()
    mask = saw.getchannel('A').point(lambda a: 255 if a else 0)
    ink = ImageChops.subtract(mask.filter(ImageFilter.MaxFilter(3)), mask)
    im.paste(Image.new('RGBA', (32, 32), INK), (0, 0), ink)
    im.alpha_composite(saw)
    d = ImageDraw.Draw(im)
    # chain teeth: alternating light and dark pixels on both edges of the bar
    for edge in (-1, 1):
        for k in range(0, 13):
            x, y = at(3.6 + k, edge * 2.2)
            cell = (int(round(x)), int(round(y)))
            if mask.getpixel(cell) or ink.getpixel(cell):
                d.point(cell, fill=TOOTH if (cell[0] + cell[1]) % 4 < 2 else TOOTH_DARK)
    # blood on the teeth near the nose and drops falling from the bar
    for u, v in ((12.6, 2.2), (14.6, 2.2), (16.4, 1.6), (10.6, -2.2)):
        x, y = at(u, v)
        d.point((int(round(x)), int(round(y))), fill=BLOOD)
    for x, y, h in ((22, 14, 3), (19, 17, 3), (25, 15, 2)):
        d.point((x, y - 1), fill=BLOOD)
        d.rectangle((x - 1, y, x, y + h - 1), fill=BLOOD)
        d.point((x - 1, y), fill=BLOOD_LIGHT)
        d.point((x, y + h - 1), fill=BLOOD_DARK)
    im.resize((128, 128), Image.Resampling.NEAREST).save(ROOT / 'content/chainsaw-icon.png')
    print(ROOT / 'content/chainsaw-icon.png')


if __name__ == '__main__':
    main()
