#!/usr/bin/env python3
"""Synthesise the chainsaw swing sound: a short two-stroke "brrrRRAP" rev.

  python3 mods/president/make_sound.py [PREVIEW.png]

A pulse-train engine (about 95 Hz rising to 150 Hz) with uneven firing,
muffler resonances and some band-passed chain noise, a quick rev-up envelope
and a fade to silence. Mono, 16-bit, 44.1 kHz, peak -3 dBFS, deterministic.
Writes content/chainsaw.wav; with an argument it also saves a waveform and
spectrogram preview.
"""
import math
import sys
import wave
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parent
RATE = 44100
SECONDS = 0.38
PEAK_DBFS = -3.0


def biquad(x, kind, freq, q):
    """RBJ cookbook biquad (low-pass, high-pass or band-pass)."""
    w = 2.0 * math.pi * freq / RATE
    alpha = math.sin(w) / (2.0 * q)
    c = math.cos(w)
    if kind == 'low':
        b = [(1 - c) / 2, 1 - c, (1 - c) / 2]
    elif kind == 'high':
        b = [(1 + c) / 2, -(1 + c), (1 + c) / 2]
    else:
        b = [alpha, 0.0, -alpha]
    a = [1 + alpha, -2 * c, 1 - alpha]
    b0, b1, b2, a1, a2 = b[0] / a[0], b[1] / a[0], b[2] / a[0], a[1] / a[0], a[2] / a[0]
    y = np.zeros_like(x)
    x1 = x2 = y1 = y2 = 0.0
    for i, xi in enumerate(x):
        yi = b0 * xi + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        x2, x1, y2, y1 = x1, xi, y1, yi
        y[i] = yi
    return y


def smooth(v, n):
    kernel = np.hanning(n)
    return np.convolve(v, kernel / kernel.sum(), mode='same')


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def main():
    rng = np.random.default_rng(2023)
    n = int(RATE * SECONDS)
    t = np.arange(n) / RATE
    # engine speed: idle chug, quick rev-up, slight sag as the throttle lets go
    f0 = 95.0 + 55.0 * smoothstep(0.02, 0.15, t) - 10.0 * smoothstep(0.26, 0.38, t)
    f0 *= 1.0 + 0.02 * smooth(rng.standard_normal(n), 441)
    phase = 2.0 * math.pi * np.cumsum(f0) / RATE
    cycle = np.floor(phase / (2.0 * math.pi)).astype(int)
    # one exhaust pulse per revolution, with uneven firing that settles as it revs
    gains = rng.uniform(0.72, 1.18, cycle.max() + 2)
    rough = 1.0 - smoothstep(0.03, 0.14, t)
    firing = 1.0 + (gains[cycle] - 1.0) * (0.5 + 0.5 * rough) + 0.22 * rough * np.where(cycle % 2, 1.0, -1.0)
    pulse = np.maximum(0.0, np.cos(phase)) ** 14 * firing
    pulse += 0.35 * np.maximum(0.0, np.cos(phase - 2.2)) ** 3 * firing
    pulse -= smooth(pulse, 881)
    # muffler and housing resonances
    engine = (0.6 * pulse + 0.7 * biquad(pulse, 'band', 620.0, 1.6) + 2.2 * biquad(pulse, 'band', 1700.0, 1.4)
              + 1.2 * biquad(pulse, 'band', 2900.0, 2.0))
    engine += 0.08 * np.sin(phase) * firing   # body: the firing fundamental
    # chain: band-passed noise riding on the engine cycle
    noise = biquad(biquad(rng.standard_normal(n), 'band', 2600.0, 0.9), 'low', 5200.0, 0.7)
    chain = noise * (0.55 + 0.45 * np.maximum(0.0, np.sin(2.0 * phase))) * (0.4 + 0.6 * smoothstep(0.02, 0.14, t))
    mix = engine / np.max(np.abs(engine)) + 0.3 * chain / np.max(np.abs(chain))
    mix = np.tanh(2.4 * mix) / math.tanh(2.4)
    mix = biquad(biquad(mix, 'high', 45.0, 0.7), 'low', 6500.0, 0.7)
    # brrr (moderate) -> RRAP (full) -> quick fade to exact silence
    attack = 0.5 - 0.5 * np.cos(math.pi * np.clip(t / 0.006, 0.0, 1.0))
    swell = 0.55 + 0.45 * smoothstep(0.01, 0.12, t)
    release = np.cos(0.5 * math.pi * smoothstep(0.25, SECONDS, t)) ** 2
    out = mix * attack * swell * release
    out[0] = out[-1] = 0.0
    out *= 10.0 ** (PEAK_DBFS / 20.0) / np.max(np.abs(out))
    pcm = np.round(out * 32767.0).astype('<i2')
    path = ROOT / 'content/chainsaw.wav'
    with wave.open(str(path), 'wb') as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(pcm.tobytes())
    peak = 20.0 * math.log10(np.max(np.abs(pcm)) / 32768.0)
    rms = 20.0 * math.log10(math.sqrt(np.mean((pcm / 32768.0) ** 2)))
    print(f'{path} {n / RATE:.3f} s peak {peak:.2f} dBFS rms {rms:.2f} dBFS first/last {pcm[0]} {pcm[-1]}')
    if len(sys.argv) > 1:
        preview(out, Path(sys.argv[1]))


def preview(x, path):
    from PIL import Image, ImageDraw
    width, height = 900, 420
    im = Image.new('RGB', (width, height), (20, 22, 26))
    d = ImageDraw.Draw(im)
    step = len(x) / width
    for px in range(width):
        seg = x[int(px * step):max(int((px + 1) * step), int(px * step) + 1)]
        lo, hi = seg.min(), seg.max()
        d.line([(px, 100 - hi * 95), (px, 100 - lo * 95)], fill=(120, 200, 255))
    win, hop = 1024, 128
    frames = [np.abs(np.fft.rfft(x[i:i + win] * np.hanning(win))) for i in range(0, len(x) - win, hop)]
    spec = 20.0 * np.log10(np.array(frames).T[:186] + 1e-6)   # up to ~8 kHz
    spec = np.clip((spec - spec.max() + 70.0) / 70.0, 0.0, 1.0)
    img = Image.fromarray((spec[::-1] * 255).astype(np.uint8)).resize((width, 210))
    im.paste(Image.merge('RGB', (img, img.point(lambda v: v * 0.6), img.point(lambda v: v * 0.3))), (0, 205))
    im.save(path)


if __name__ == '__main__':
    main()
