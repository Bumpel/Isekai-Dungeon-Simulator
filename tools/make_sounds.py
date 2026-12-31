"""Makes every sound of the game: quiet beds of noise for places, and a few single notes from which the game puts its music together.

Nothing here is recorded or copied, it is all arithmetic. Run "python tools/make_sounds.py" after a change; it writes data/sounds.
"--check" prints how loud everything is, "--sheet out.png" draws the spectrograms.
"""
import os, sys, wave
import numpy as np
from scipy import signal

RATE = 22050
OUT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "data", "sounds")
rng = np.random.default_rng(20261231)
SOUNDS = {}


def t(seconds): return np.arange(int(seconds * RATE)) / RATE
def noise(n): return rng.standard_normal(n)
def band(x, low, high, order=2): return signal.sosfiltfilt(signal.butter(order, [low, high], "bandpass", fs=RATE, output="sos"), x)
def below(x, f, order=2): return signal.sosfiltfilt(signal.butter(order, f, "lowpass", fs=RATE, output="sos"), x)
def above(x, f, order=2): return signal.sosfiltfilt(signal.butter(order, f, "highpass", fs=RATE, output="sos"), x)


def level(x, db):
    """Brings a sound to a loudness (root mean square, in decibels below full scale)."""
    return x * 10 ** (db / 20) / max(1e-9, np.sqrt(np.mean(x ** 2)))


def slow(n, periods, low=0.0, high=1.0):
    """A slow swell that fits into the loop a whole number of times, made of several waves."""
    at = np.arange(n) / n * 2 * np.pi
    x = sum(np.sin(at * p + rng.uniform(0, 6.28)) / (i + 1) for i, p in enumerate(periods))
    x = (x - x.min()) / (x.max() - x.min())
    return low + (high - low) * x


def loop(x, seam=2.0):
    """The end flows into the beginning, so that nobody hears where it starts again."""
    n = int(seam * RATE)
    fade = np.sqrt(np.linspace(0, 1, n))
    head = x[:n] * fade + x[-n:] * fade[::-1]
    return np.concatenate([head, x[n:-n]])


def place(x, sound, at, gain=1.0):
    """Lays a single sound into a bed; what runs over the end comes in again at the front."""
    i = int(at * RATE)
    idx = (i + np.arange(len(sound))) % len(x)
    np.add.at(x, idx, sound * gain)


def room(x, seconds=1.6, wet=0.35, dark=2500):
    """A cave around a sound: noise that dies away, folded into it."""
    n = int(seconds * RATE)
    tail = below(noise(n), dark) * np.exp(-np.arange(n) / n * 6.0)
    tail /= np.sqrt(np.sum(tail ** 2))
    return np.concatenate([x, np.zeros(n - 1)]) * (1 - wet) + signal.fftconvolve(x, tail) * wet


# ---- single things that happen in a bed ----

def drip():
    f, x = rng.uniform(700, 1500), t(0.16)
    return room(np.sin(2 * np.pi * (f * x + 900 * x ** 2)) * np.exp(-x * 45) * np.minimum(1, x * 900), 2.2, 0.55, 3000)


def bird():
    out, kind = [], rng.integers(3)
    base = rng.uniform(2300, 3800)
    for _ in range(rng.integers(2, 6)):
        x = t(rng.uniform(0.05, 0.14))
        u = x / x[-1]
        f = base * (1 + (0.18 * np.sin(np.pi * u) if kind == 0 else 0.25 * (1 - u) if kind == 1 else 0.12 * np.sin(2 * np.pi * 3 * u)))
        out += [np.sin(2 * np.pi * np.cumsum(f) / RATE) * np.sin(np.pi * u) ** 1.5, np.zeros(int(rng.uniform(0.03, 0.12) * RATE))]
        if rng.random() < 0.4: base *= rng.uniform(0.88, 1.13)
    return room(np.concatenate(out), 0.7, 0.22, 4500)


def cricket():
    x = t(rng.uniform(0.5, 1.4))
    f = rng.uniform(3600, 4300)
    pulses = np.maximum(0, np.sin(2 * np.pi * 17 * x)) ** 3 * (np.sin(2 * np.pi * 2.3 * x) > -0.2)
    return below(np.sin(2 * np.pi * f * x) * pulses * np.minimum(1, np.minimum(x, x[-1] - x) * 8), 6000)


def crackle():
    n = int(rng.uniform(0.004, 0.02) * RATE)
    return below(noise(n + 200), rng.uniform(1800, 5000))[:n] * np.exp(-np.arange(n) / n * 5)


def bubble():
    x = t(rng.uniform(0.06, 0.16))
    f = rng.uniform(260, 620)
    return np.sin(2 * np.pi * (f * x + 1400 * x ** 2)) * np.sin(np.pi * x / x[-1]) ** 2


# ---- beds ----

def bed(seconds, db, x, things=()):
    x = level(loop(x), db)
    for make, how_many, gain in things:
        for _ in range(how_many): place(x, make(), rng.uniform(0, len(x) / RATE), gain * rng.uniform(0.35, 1))
    return x


def beds():
    n = int(26 * RATE)
    SOUNDS["bed_cave"] = bed(26, -38, below(noise(n), 260) * slow(n, [2, 3, 5], 0.6, 1), [(drip, 9, 0.05)])
    x = np.arange(n) / RATE
    deep = sum(np.sin(2 * np.pi * f * x + rng.uniform(0, 6)) * slow(n, [1, 2, 3], 0.2, 1) / (i + 1) for i, f in enumerate((55, 82.5, 110.4, 164.6)))
    SOUNDS["bed_deep"] = bed(26, -35, deep + 6 * below(noise(n), 160) * slow(n, [2, 3], 0.4, 1), [(drip, 3, 0.03)])
    wind = band(noise(n), 180, 900) * slow(n, [2, 3, 5, 7], 0.15, 1) + 0.35 * band(noise(n), 900, 1900) * slow(n, [3, 4, 7], 0, 1) ** 2
    SOUNDS["bed_wind"] = bed(26, -37, wind)
    SOUNDS["bed_water"] = bed(26, -37, band(noise(n), 250, 1500) * slow(n, [3, 5, 8], 0.5, 1) + 0.5 * below(noise(n), 200), [(bubble, 34, 0.035), (drip, 5, 0.04)])
    SOUNDS["bed_ember"] = bed(26, -38, below(noise(n), 320) * slow(n, [4, 6, 9], 0.5, 1), [(crackle, 260, 0.07)])
    SOUNDS["bed_green"] = bed(26, -40, band(noise(n), 300, 2400) * slow(n, [2, 3, 5], 0.4, 1), [(cricket, 10, 0.012), (bird, 3, 0.012), (drip, 4, 0.03)])
    SOUNDS["bed_day"] = bed(26, -41, band(noise(n), 250, 1700) * slow(n, [2, 3, 5], 0.3, 1), [(bird, 13, 0.035)])
    SOUNDS["bed_night"] = bed(26, -42, band(noise(n), 200, 900) * slow(n, [2, 3], 0.4, 1), [(cricket, 26, 0.018)])


# ---- notes ----

def fade(x, seconds=0.05):
    n = int(seconds * RATE)
    x = x.copy()
    x[-n:] *= np.linspace(1, 0, n)
    return x


def tone(f, seconds, partials, attack=0.004):
    """partials: (how many times the ground tone, how loud, how fast it dies)."""
    x = t(seconds)
    y = sum(g * np.sin(2 * np.pi * f * k * x) * np.exp(-x * d) for k, g, d in partials)
    return y * np.minimum(1, x / attack)


def notes():
    def peak(x, db): return x * 10 ** (db / 20) / np.abs(x).max()
    # A small thing of wood and metal, C4.
    pluck = tone(261.63, 3.0, [(1, 1, 2.2), (2.01, 0.18, 5), (3.98, 0.12, 9), (6.8, 0.05, 22)])
    SOUNDS["note_pluck"] = peak(fade(room(pluck, 1.8, 0.28, 2600), 0.4), -11)
    # A long breath, C3.
    x = t(9)
    swell = np.sin(np.pi * np.minimum(1, x / 9)) ** 1.4
    pad = sum(np.sin(2 * np.pi * 130.81 * k * (1 + c) * x + p) * g for k, g, p in ((1, 1, 0), (2, 0.32, 1), (3, 0.12, 2), (4, 0.05, 3)) for c in (-0.0016, 0.0013))
    SOUNDS["note_pad"] = peak(below(pad, 1400) * swell, -17)
    # A bell that is a little out of tune, as all good ones are. C5.
    bell = tone(523.25, 4.5, [(0.5, 0.35, 0.9), (1, 1, 1.1), (1.19, 0.35, 1.6), (1.5, 0.22, 2), (2.0, 0.45, 2.4), (2.74, 0.2, 4), (4.1, 0.09, 7)])
    SOUNDS["note_bell"] = peak(fade(room(bell, 2.0, 0.25, 3500), 0.5), -14)
    # Something large, far away.
    gong = tone(98, 7, [(1, 1, 0.5), (1.48, 0.5, 0.7), (2.11, 0.4, 0.9), (2.93, 0.22, 1.5), (4.3, 0.1, 2.5)], 0.03) * (1 + 0.15 * np.sin(2 * np.pi * 1.7 * t(7)))
    SOUNDS["note_gong"] = peak(fade(room(gong, 2.5, 0.35, 1200), 0.6), -11)
    # Wood on wood, for things that are over.
    low = tone(174.61, 2.2, [(1, 1, 3.2), (2.4, 0.2, 7), (5.1, 0.08, 18)], 0.006)
    SOUNDS["note_low"] = peak(fade(room(low, 1.6, 0.35, 1500), 0.4), -13)


def write():
    os.makedirs(OUT, exist_ok=True)
    for name, x in SOUNDS.items():
        assert np.isfinite(x).all() and np.abs(x).max() < 0.99, name
        with wave.open(os.path.join(OUT, name + ".wav"), "wb") as f:
            f.setnchannels(1); f.setsampwidth(2); f.setframerate(RATE)
            f.writeframes((x * 32767).astype("<i2").tobytes())


def check():
    for name, x in SOUNDS.items():
        rms = 20 * np.log10(np.sqrt(np.mean(x ** 2)))
        seam = np.abs(x[0] - x[-1]) if name.startswith("bed") else 0
        jumps = np.abs(np.diff(x)).max()
        print(f"{name:12} {len(x) / RATE:5.1f} s  rms {rms:6.1f} dB  peak {20 * np.log10(np.abs(x).max()):6.1f} dB  seam {seam:.4f}  largest step {jumps:.3f}  mean {x.mean():+.4f}")


def sheet(path):
    from PIL import Image, ImageDraw
    w, h = 560, 120
    im = Image.new("RGB", (w * 2, (h + 16) * ((len(SOUNDS) + 1) // 2)), "#15131a")
    for i, (name, x) in enumerate(SOUNDS.items()):
        f, at, s = signal.spectrogram(x, RATE, nperseg=1024, noverlap=512)
        s = 10 * np.log10(s + 1e-12)
        s = np.clip((s - s.max() + 70) / 70, 0, 1)
        s = s[: int(6000 / (RATE / 2) * len(f))][::-1]
        pic = Image.fromarray((s * 255).astype(np.uint8)).resize((w - 8, h))
        im.paste(Image.merge("RGB", (pic, pic.point(lambda v: v * v // 255), pic.point(lambda v: 60 + v // 3))), (i % 2 * w, i // 2 * (h + 16) + 14))
        ImageDraw.Draw(im).text((i % 2 * w + 4, i // 2 * (h + 16)), name, fill="#d8cfc0")
    im.save(path)


beds()
notes()
if __name__ == "__main__":
    write()
    print(len(SOUNDS), "sounds")
    if "--check" in sys.argv: check()
    if "--sheet" in sys.argv: sheet(sys.argv[sys.argv.index("--sheet") + 1])
