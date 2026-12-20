"""Create an opt-in lower-resolution page; keep the original build untouched."""
import argparse
from pathlib import Path


def create_page(build):
    source = build / 'index.html'
    target = build / 'performance.html'
    if target.exists():
        raise FileExistsError(target)
    text = source.read_text(encoding='utf-8')
    marker = 'var config = {'
    if text.count(marker) != 1:
        raise ValueError('Expected the Unity 2023.2 Default template config exactly once')
    # Explicit, bounded choice; no telemetry, storage, or outgoing requests.
    replacement = '''const touchDevice = navigator.maxTouchPoints > 0 && matchMedia('(pointer: coarse)').matches;
      const requestedScale = Number(new URLSearchParams(location.search).get('scale') || (touchDevice ? '0.75' : '1'));
      const renderScale = [0.5, 0.75, 1].includes(requestedScale) ? requestedScale : 1;
      var config = {
        devicePixelRatio: Math.min(window.devicePixelRatio || 1, 1) * renderScale,'''
    text = text.replace(marker, replacement)
    text = text.replace('shrink-to-fit=yes', 'shrink-to-fit=yes, viewport-fit=cover')
    mobile_style = """<style>
      @media (pointer: coarse) {
        html, body { width:100%; height:100%; margin:0; overflow:hidden; background:#101514; }
        #unity-container { position:fixed !important; transform:none !important;
          left:env(safe-area-inset-left, 0px) !important; right:env(safe-area-inset-right, 0px) !important;
          top:env(safe-area-inset-top, 0px) !important; bottom:env(safe-area-inset-bottom, 0px) !important;
          width:auto !important; height:auto !important; }
        #unity-canvas { width:100% !important; height:100% !important; touch-action:none; }
        #unity-footer { display:none; }
      }
    </style>"""
    text = text.replace('</head>', mobile_style + '</head>')
    target.write_text(text, encoding='utf-8')
    return target


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('build', type=Path, help='Existing private WebGL output directory')
    args = parser.parse_args()
    print(create_page(args.build.resolve()))
