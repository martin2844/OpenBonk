#!/usr/bin/env python3
"""Turn the Blender head render into the President's pixel-art portrait.

  python3 mods/president/make_portrait.py BUILD/portrait/portrait-render.png

The render comes from model/render_portrait.py. Like the Pikachu portrait it
is reduced to a 32x32 grid, given a saturation/contrast boost, a few pixels are
redrawn so the eyebrows, eyes, mouth and sideburns survive at that size, a
1-pixel dark outline is added, and it is scaled x12 (NEAREST) to 384x384.
Writes content/portrait.png and a preview next to the source render.
"""
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageEnhance, ImageFilter

ROOT = Path(__file__).resolve().parent

BROW, WHITE, PUPIL = (34, 20, 14), (246, 246, 240), (24, 18, 16)
MOUTH, TEETH, SHADE, BURN = (120, 22, 28), (250, 250, 244), (206, 136, 98), (58, 31, 18)
# Pixel fixes on the 32x32 grid for the camera in model/render_portrait.py
# (positions found by projecting the face features through that camera).
FIXES = {
    BROW: [(8, 15), (9, 15), (9, 16), (10, 16), (11, 16),
           (13, 16), (14, 16), (15, 16), (15, 15), (16, 15)],
    WHITE: [(9, 17), (9, 18), (15, 17), (15, 18)],
    PUPIL: [(10, 17), (10, 18), (14, 17), (14, 18)],
    SHADE: [(12, 20)],
    TEETH: [(11, 21), (12, 21), (13, 21)],
    MOUTH: [(11, 22), (12, 22), (13, 22), (12, 23)],
    BURN: [(8, 17), (8, 18), (8, 19), (8, 20), (9, 21),
           (19, 16), (20, 16), (19, 17), (20, 17), (19, 18), (19, 19), (18, 20), (19, 20), (18, 21), (18, 22)],
}


def main():
    source_path = Path(sys.argv[1]).resolve()
    source = Image.open(source_path).convert('RGBA')
    small = source.resize((32, 32), Image.Resampling.LANCZOS)
    alpha = small.getchannel('A')
    rgb = ImageEnhance.Color(small.convert('RGB')).enhance(1.35)
    rgb = ImageEnhance.Contrast(rgb).enhance(1.18)
    small = rgb.convert('RGBA')
    small.putalpha(alpha)
    draw = ImageDraw.Draw(small)
    for colour, cells in FIXES.items():
        for cell in cells:
            draw.point(cell, fill=colour + (255,))
    alpha = small.getchannel('A').point(lambda a: 255 if a >= 96 else 0)
    outline = alpha.filter(ImageFilter.MaxFilter(3))
    portrait = Image.new('RGBA', small.size, (20, 15, 23, 0))
    portrait.putalpha(outline)
    small.putalpha(alpha)
    portrait.alpha_composite(small)
    big = portrait.resize((384, 384), Image.Resampling.NEAREST)
    big.save(ROOT / 'content/portrait.png')
    big.save(source_path.with_name('portrait-pixel-preview.png'))
    print(ROOT / 'content/portrait.png', big.size)


if __name__ == '__main__':
    main()
