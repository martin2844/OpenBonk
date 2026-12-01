#!/usr/bin/env python3
"""Build the President Peluka content mod ZIP (API 3) from the files in this folder.

Needs OpenBonk 0.1.37 or newer, which adds the chainsaw weapon effect and the
economy passive. The ZIP is reproducible: fixed timestamps, sorted entries.
"""
import argparse, hashlib, json, pathlib, zipfile

root = pathlib.Path(__file__).resolve().parent
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--output', type=pathlib.Path, default=root / 'President-Peluka-mod.zip',
                    help='new ZIP path in an existing directory')
parser.add_argument('--bundle', type=pathlib.Path, default=root / 'bundle/president-model',
                    help='Android model bundle built by build_bundle.py')
# The model is 2.37 units tall; 1.6 matches the Fox's 3.85-unit collider.
parser.add_argument('--scale', type=float, default=1.6, help='model scale in game')
args = parser.parse_args()
output = args.output.expanduser().absolute()
bundle = args.bundle.expanduser().absolute()
if output.exists() or output.is_symlink() or not output.parent.is_dir():
    parser.error('output must be a new path in an existing directory')
if bundle.is_symlink() or not bundle.is_file():
    parser.error('bundle must be a regular file')
files = {
    'main.lua': root / 'content/main.lua',
    'assets/president-model': bundle,
    'assets/portrait.png': root / 'content/portrait.png',
    'assets/chainsaw-icon.png': root / 'content/chainsaw-icon.png',
}
manifest = {
    'api': 3, 'kind': 'content', 'id': 'president', 'version': '1.0.0',
    'files': [{'path': name, 'size': path.stat().st_size, 'sha256': hashlib.sha256(path.read_bytes()).hexdigest()}
              for name, path in files.items()],
    'character': {
        'id': 'president', 'name': 'President Peluka',
        'description': 'A president in a dark suit who cuts through everything in his way with a chainsaw.',
        'bundle': 'assets/president-model', 'model': 'president',
        'walk': 'Armature|OpenBonk walk', 'idle': 'Armature|OpenBonk idle', 'run': 'Armature|OpenBonk run',
        'jump': 'Armature|OpenBonk jump', 'surf': 'Armature|OpenBonk surf', 'surfboard': 'OpenBonkSurfboard',
        'portrait': 'assets/portrait.png', 'scale': args.scale,
        # Hats sit on top of the mane (0.89 model units above the Head bone); hat
        # models already float above their anchor, so the offset is lower than that.
        'hat': {'bone': 'Head', 'offsetX': 0, 'offsetY': round(.44 * args.scale, 3), 'offsetZ': 0, 'scale': 1.3},
    },
    'weapon': {
        'id': 'chainsaw', 'name': 'Chainsaw',
        'description': 'Saws through every enemy in front of you. Each hit adds Bloodmark and splashes blood; every third swing revs up for 1.5x damage.',
        'effect': 'chainsaw', 'icon': 'assets/chainsaw-icon.png', 'soundClip': 'chainsaw', 'swingColor': '#C8141E',
        'damage': 7, 'cooldown': 0.3, 'range': 9, 'chainRange': 0, 'chainProc': 0, 'bounces': 0,
        'bloodmarkStacks': 1, 'bloodmarkDuration': 4,
    },
    'passive': {
        'name': 'No Inflation',
        'description': 'Credit cards never raise prices. Chests, vendors, microwaves, rerolls, skips and banishes go up 20% less after each purchase.',
        'economy': {'priceIncreaseReduction': 0.2, 'ignoreCreditCardPrices': True},
    },
}
with zipfile.ZipFile(output, 'x', compression=zipfile.ZIP_DEFLATED, compresslevel=9) as package:
    for name, data in [('manifest.json', json.dumps(manifest, separators=(',', ':')).encode()),
                       *((name, path.read_bytes()) for name, path in files.items())]:
        info = zipfile.ZipInfo(name, (2020, 1, 1, 0, 0, 0))
        info.compress_type = zipfile.ZIP_DEFLATED
        package.writestr(info, data, compresslevel=9)
print(output, output.stat().st_size, hashlib.sha256(output.read_bytes()).hexdigest())
