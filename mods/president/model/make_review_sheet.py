#!/usr/bin/env python3
"""Lay out the renders from render_review.py into one labelled contact sheet.

  python3 mods/president/model/make_review_sheet.py RENDER_DIR OUTPUT.png
"""
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

TILE, LABEL = 300, 22


def font():
    for path in ('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf',):
        if Path(path).is_file():
            return ImageFont.truetype(path, 15)
    try:
        return ImageFont.load_default(size=15)
    except TypeError:
        return ImageFont.load_default()


def main():
    src, out = Path(sys.argv[1]), Path(sys.argv[2])
    rows = [[p for p in (src / f'view-{n}.png' for n in ('front', 'three-quarter', 'side', 'back', 'game', 'game-angle', 'face'))]]
    for clip in ('idle', 'walk', 'run', 'jump', 'surf'):
        rows.append(sorted(src.glob(f'clip-{clip}-*-front.png')) + sorted(src.glob(f'clip-{clip}-*-game.png')))
    cols = max(len(r) for r in rows)
    sheet = Image.new('RGB', (cols * TILE, len(rows) * (TILE + LABEL)), (24, 26, 30))
    draw, f = ImageDraw.Draw(sheet), font()
    for r, row in enumerate(rows):
        for c, path in enumerate(row):
            if not path.is_file():
                continue
            im = Image.open(path).convert('RGB').resize((TILE, TILE), Image.Resampling.LANCZOS)
            x, y = c * TILE, r * (TILE + LABEL)
            sheet.paste(im, (x, y + LABEL))
            draw.text((x + 6, y + 3), path.stem.replace('clip-', '').replace('view-', ''), fill=(230, 230, 230), font=f)
    sheet.save(out)
    print(out, sheet.size)


if __name__ == '__main__':
    main()
