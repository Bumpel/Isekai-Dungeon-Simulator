#!/usr/bin/env python3
"""Draws every sprite of the game and writes the PNG layers and the manifest to data/sprites/.

    python tools/make_sprites.py            draws everything
    python tools/make_sprites.py --sheet out.png     also writes a contact sheet of everything
    python tools/make_sprites.py --sheet2 out.png    the same for higher evolutions, dragons, undead and advanced classes
    python tools/make_sprites.py --sheet3 out.png    effects frame by frame, and all advanced classes
    python tools/make_sprites.py --sheet4 out.png    orcs, beasts, demons, angels, spirits, plants, constructs, mimics and more peoples
    python tools/make_sprites.py --sheet5 out.png    insects and everything for the town
    python tools/make_sprites.py --sheet6 out.png    trolls, crabs, whales, books and other strange guests
    python tools/make_sprites.py --sheet7 out.png    rabbits, boars, deer, foxes and bats
    python tools/make_sprites.py --sheet8 out.png    the last forms and the side roads, each beside the form it comes from

All art is original and made only by this script. Needs Python 3.10+, Pillow and numpy.

HOW A SPRITE IS DRAWN
  A sprite is a grid of characters, made from rows of text and simple shapes (class G). A legend says what each
  character means, for example  "F:fur b:fur+1 o:#17131f". Possible meanings:
      name        a ramp of five tones (0 darkest to 4 lightest). The tone is chosen automatically, as if the
                  connected area of that character were rounded and lit from the top left
      name+1      the same, one tone lighter (or -1 darker)
      name=3      always tone 3
      #rrggbb     exactly this colour
      ...@0.5     half transparent
      ...~        gets no outline (for glow and smoke)
  Names in RAMPS have fixed colours. Names in SLOTS are palette slots: these pixels go into their own greyscale
  layer, and the game multiplies them with a colour that differs from creature to creature.
"""
import json, math, os, re, sys, shutil
import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "data", "sprites")
LINE = "#17131f"


def rgb(h):
    h = h.lstrip("#")
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


# ---------------------------------------------------------------- colours

RAMPS = {k: [rgb(c) for c in v.split()] for k, v in {
    "bone":    "4a3f4a 94836f cbbd9e e8dec0 fdf8e4",
    "iron":    "2b2f42 535c75 8590a6 b9c3d0 f0f5f8",
    "steel":   "28344e 4a6488 7d9dbd b4d0e2 f4fbff",
    "dark":    "14131f 2a2a40 45465f 6b6f8e a6aec6",
    "wood":    "2e1c1c 563526 84552f b07c42 d6a964",
    "leather": "33201f 5c3a2b 8a5a38 b5824f d9ae76",
    "gold":    "5a3018 9a5f1e d49a2c f2c74e fff2a8",
    "red":     "3c1020 7a1d2c b53636 dc5c44 f59a70",
    "purple":  "241338 47246a 7440a0 a56cd0 dcb0f4",
    "green":   "16301f 2c5830 4d8440 80b050 bcd878",
    "blue":    "16204a 27407c 3c6cb0 66a0d8 b0dcf4",
    "stone":   "23222e 3f3e4e 5f5e6e 86868f b4b4ba",
    "visitor": "3a3a40 6a6a70 94949a bcbcc0 e4e4e6",
    "townstone": "3c3638 6e6860 928b81 b0a99d cfc8b9",
    "pink":    "54262f 8c4a4c bd7a70 dba090 f2c8b4",
    "linen":   "4a4450 877d7c bdb3a2 ddd5c0 f6f0de",
    "white":   "5a5a74 9a9cb4 cfd0da eceae8 fffef8",
    "venom":   "1e3818 3f7024 74a82c acd840 ecfa90",
    "flame":   "5c1420 b0302a ea6a2c fbb040 fff0a0",
    "ice":     "1c3a68 3474a8 5cb4d8 9ce4f0 f0ffff",
    "gore":    "2c1018 541c24 82302e a85444 cc8468",
    "earth":   "2a1c1a 48302a 6c4a38 906a4c b8926a",
    "tan":     "4a3226 7c5838 aa8252 d0ac74 ecd4a0",
}.items()}

# Greyscale ramp for palette slots. Slightly violet in the shadows and warm in the light, which looks livelier
# than pure grey after the multiplication.
GREY = [(78, 68, 96), (148, 136, 162), (210, 203, 214), (240, 237, 239), (255, 254, 248)]

PALETTES = {
    # "gradient": Shade picks the place between the first and the last colour of a row, Hue blends between the rows.
    # "attune": how strongly the element of an attuned creature colours this slot.
    "skin": {"kind": "gradient", "attune": 0.25, "rows": [
        ["#ffe8dc", "#f9d2ba", "#e8b090", "#cc8c68", "#a4684a", "#805038", "#643e30"],     # rosy
        ["#ffedd2", "#f7d6ac", "#e4b680", "#c8925e", "#a06e46", "#7c5236", "#62422f"],     # golden
        ["#faead0", "#ebcfa6", "#d2aa7a", "#b48a5c", "#8e6a46", "#705038", "#5a4032"]]},   # olive
    "fur": {"kind": "gradient", "attune": 0.55, "rows": [
        ["#ddd0bc", "#bca890", "#988474", "#76665e"],      # grey brown
        ["#ecc890", "#d0a05c", "#ac7a46", "#84583c"],      # ochre
        ["#eab088", "#cc8058", "#a85c42", "#824838"]]},    # russet
    "shade": {"kind": "gradient", "attune": 0.7, "rows": [
        ["#9490d4", "#6e6ab0", "#56528e"], ["#b48ed0", "#8666ae", "#644a88"]]},
    "slime": {"kind": "gradient", "attune": 0.8, "rows": [
        ["#7cf0b4", "#48cc90", "#2a9a78"],
        ["#80e4f4", "#48b4e8", "#3088c4"],
        ["#94b8ff", "#5c8cf4", "#4062cc"],
        ["#ccaaff", "#9c78f0", "#7050c8"],
        ["#ffb0dc", "#e87cb8", "#b8528e"]]},
    "acid": {"kind": "gradient", "attune": 0.5, "rows": [["#e4f870", "#b4dc3c", "#84b030"], ["#fcec6c", "#dcc438", "#ac942c"]]},
    "mana": {"kind": "gradient", "attune": 0.8, "rows": [["#a4fcf8", "#68dcf0", "#4cb0e0"], ["#d4c4ff", "#ac94fc", "#8470e4"]]},
    "goblin": {"kind": "gradient", "attune": 0.45, "rows": [
        ["#b8dc70", "#8cb850", "#64903f", "#547a3c"],      # leaf green
        ["#8cdca0", "#54b484", "#36886a", "#2e7460"],      # sea green
        ["#dcc878", "#b89c50", "#8c763e", "#655534"]]},    # ochre
    "chitin": {"kind": "gradient", "attune": 0.55, "rows": [
        ["#f8a060", "#dc7440", "#b04c30", "#8e3c32"],      # rust
        ["#e8785c", "#c04c40", "#943434", "#7c3038"],      # red
        ["#d8b484", "#b08a5c", "#927054", "#785c4c"]]},    # brown
    "bones": {"kind": "gradient", "attune": 0.35, "rows": [["#fffcec", "#ece0c4", "#ccba98"], ["#ecf4f0", "#ccd8d0", "#a8b4a8"]]},
    "rot": {"kind": "gradient", "attune": 0.4, "rows": [["#b8c8a0", "#8ca484", "#6c8070"], ["#acc8b8", "#84a498", "#648078"]]},
    # Dragons. Both have the same natural colours, but the higher ones take on the colour of their element completely.
    "scale": {"kind": "gradient", "attune": 0.55, "rows": [
        ["#f0a088", "#d06050", "#a83c3c", "#742c34"],      # red
        ["#f0d898", "#d0a050", "#a07038", "#6c4c34"],      # gold and bronze
        ["#c0d898", "#7ca860", "#4c7c50", "#345444"],      # green
        ["#b8d4e4", "#7098bc", "#4c6c98", "#384c70"],      # blue
        ["#dcd4e0", "#9c8cac", "#685c80", "#443e58"]]},
    "dragon": {"kind": "gradient", "attune": 0.92, "rows": [
        ["#f0a088", "#d06050", "#a83c3c", "#742c34"],      # red
        ["#f0d898", "#d0a050", "#a07038", "#6c4c34"],      # gold and bronze
        ["#c0d898", "#7ca860", "#4c7c50", "#345444"],      # green
        ["#b8d4e4", "#7098bc", "#4c6c98", "#384c70"],      # blue
        ["#dcd4e0", "#9c8cac", "#685c80", "#443e58"]]},
    # The second wave of races.
    "orc": {"kind": "gradient", "attune": 0.45, "rows": [
        ["#b4c484", "#8ca060", "#68804c", "#4c6440"],      # grey green
        ["#c8c880", "#a0a058", "#7a7c44", "#5a5e3a"],      # olive
        ["#b8b8a4", "#92948a", "#70746e", "#565a5a"],      # grey
        ["#d0a878", "#a88458", "#846444", "#644c3a"],      # brown
        ["#d89c80", "#b47460", "#90544a", "#6c4040"]]},    # reddish
    "dark_elf_skin": {"kind": "gradient", "attune": 0.25, "rows": [
        ["#a8b0cc", "#8088ac", "#5e668c", "#464c70"], ["#b8a4c8", "#9078a8", "#6e5688", "#524068"], ["#b89c8c", "#8c7064", "#6a5250", "#4e3e42"]]},
    "snow_skin": {"kind": "gradient", "attune": 0.25, "rows": [["#fff6f2", "#f4e4e0", "#e0ccd0"], ["#f0f8ff", "#dce8f4", "#c0d0e4"]]},
    "pelt": {"kind": "gradient", "attune": 0.5, "rows": [
        ["#f4f0ea", "#c8c4c4", "#9a98a0", "#6e6c7a"],      # white to slate
        ["#dcc8ac", "#b09478", "#866c58", "#62504a"],      # grey brown
        ["#d8a878", "#a87850", "#80583e", "#5e4236"]]},    # brown
    "catfur": {"kind": "gradient", "attune": 0.4, "rows": [
        ["#fff0dc", "#f4c890", "#dc9450", "#b06c3c"], ["#f0e4d8", "#c8b4a4", "#988478", "#6c5c5c"], ["#dcdce4", "#a4a4b4", "#747488", "#504e64"]]},
    "lizard": {"kind": "gradient", "attune": 0.45, "rows": [
        ["#c8dc90", "#90b460", "#648848", "#486440"], ["#98dcc8", "#5cac9c", "#407c78", "#305c60"], ["#e0c488", "#b89458", "#8c6c44", "#685040"]]},
    "demon": {"kind": "gradient", "attune": 0.45, "rows": [
        ["#f49078", "#d05048", "#a03440", "#702838"], ["#d090d8", "#a05cb0", "#74408c", "#503068"], ["#b0a8b8", "#847c94", "#605a74", "#464258"]]},
    "leaf": {"kind": "gradient", "attune": 0.45, "rows": [["#c4e070", "#8cb84c", "#5c8c40"], ["#8cd88c", "#54a868", "#3c7c58"], ["#f0c860", "#d89040", "#ac5c38"]]},
    "bark": {"kind": "gradient", "attune": 0.3, "rows": [["#c8a078", "#987050", "#6c4e3c"], ["#b8b0a0", "#8c8478", "#645e58"]]},
    "cap": {"kind": "gradient", "attune": 0.5, "rows": [["#f48c70", "#cc4c48", "#983444"], ["#e8b870", "#c08444", "#8c5c38"], ["#c8a0e8", "#9468c4", "#6c4898"], ["#90d0e0", "#5898b8", "#407090"]]},
    "rockkind": {"kind": "gradient", "attune": 0.45, "rows": [["#c8c4c8", "#9894a0", "#706c7c"], ["#d8c0a0", "#a88c70", "#7c6454"], ["#a8bcc0", "#788e98", "#586a78"]]},
    "clay": {"kind": "gradient", "attune": 0.45, "rows": [["#e8b890", "#c48860", "#986048"], ["#d8c4a8", "#b09c80", "#847460"], ["#c88c80", "#a0605c", "#784448"]]},
    "dead_orc": {"kind": "gradient", "attune": 0.35, "rows": [["#b8c0a0", "#949c80", "#747c68", "#5c6458"], ["#b8b4a8", "#94908a", "#74726e", "#5c5c5c"], ["#c4b098", "#a08c78", "#7c6c60", "#625450"], ["#c4a498", "#9c8078", "#7a6260", "#604e50"]]},
    # Strange guests: trolls, people of the deep and of the water, shells.
    "troll": {"kind": "gradient", "attune": 0.4, "rows": [["#c4c0b4", "#9a968c", "#74716c"], ["#b4bca4", "#88927c", "#667060"], ["#c8b49c", "#9c8874", "#766658"]]},
    "deep_skin": {"kind": "gradient", "attune": 0.25, "rows": [["#f0ece8", "#d8d4d4", "#b8b4bc"], ["#e4ecec", "#c4d0d4", "#a0b0b8"], ["#e8dcd4", "#c8b8b4", "#a49494"]]},
    "tide_skin": {"kind": "gradient", "attune": 0.45, "rows": [["#b8ecec", "#80c4d0", "#5494ac"], ["#c0d4f8", "#8ca4dc", "#6078b4"], ["#c8f0d4", "#8cccb0", "#5c9c8c"]]},
    "crab": {"kind": "gradient", "attune": 0.45, "rows": [["#f0a080", "#d06850", "#a04840"], ["#e8c490", "#c09460", "#906a48"], ["#a8b8d0", "#7488a8", "#546484"]]},
    # Animals of field and forest, in the colours they really have.
    "jade": {"kind": "gradient", "attune": 0.6, "rows": [["#d0f4dc", "#98dcb8", "#64b494", "#44907c"], ["#e4f4d0", "#b8dca0", "#88b87c", "#64946c"]]},
    "coney": {"kind": "gradient", "attune": 0.5, "rows": [["#f8f4ec", "#d8d0c8", "#a8a0a0", "#787078"], ["#e8d0a8", "#c4a078", "#98785c", "#705848"], ["#e4c4a0", "#b88860", "#8a6048", "#604438"]]},
    "swine": {"kind": "gradient", "attune": 0.5, "rows": [["#c0a894", "#947c6c", "#84706a", "#74645f"], ["#d0a47c", "#a47854", "#8e6850", "#7c5c4c"], ["#b4aca8", "#888080", "#7c767c", "#6e6a76"]]},
    "deerhide": {"kind": "gradient", "attune": 0.5, "rows": [["#e8c090", "#c8945c", "#a06c44", "#784c38"], ["#e0c8a8", "#b89878", "#8c705c", "#645048"], ["#e8a878", "#c87848", "#9c5438", "#743c30"]]},
    "foxfur": {"kind": "gradient", "attune": 0.5, "rows": [["#f8b070", "#e08040", "#b85c30", "#884028"], ["#f0c890", "#d0a060", "#a07848", "#745438"], ["#d8d8e0", "#a4a4b4", "#747488", "#504c60"]]},
    "batfur": {"kind": "gradient", "attune": 0.5, "rows": [["#c4a898", "#94786c", "#685450"], ["#b4acb8", "#847c90", "#5c5468"], ["#d0a07c", "#a07054", "#74503f"]]},
    # Insects.
    "wasp": {"kind": "gradient", "attune": 0.5, "rows": [["#ffe478", "#f0c040", "#cc9430"], ["#ffcc70", "#ec9838", "#bc6c2c"], ["#f8a070", "#d8643c", "#a44434"]]},
    "beetle": {"kind": "gradient", "attune": 0.5, "rows": [
        ["#a0d484", "#5c9c5c", "#3e7050"], ["#88c4e0", "#4c88b4", "#36608c"], ["#c8a0e0", "#8c64ac", "#644884"], ["#e0a880", "#ac7048", "#7c4e3a"]]},
    "centipede": {"kind": "gradient", "attune": 0.5, "rows": [["#f0a068", "#c86438", "#94442e"], ["#e0c078", "#b08c44", "#80633a"], ["#d08890", "#a05060", "#74384c"]]},
    "moth": {"kind": "gradient", "attune": 0.5, "rows": [["#fcf4e0", "#dcccb0", "#b0a088"], ["#ecc8a0", "#c09468", "#906a50"], ["#d8d8e8", "#a8a8c4", "#7c7c9c"]]},
    "mantis": {"kind": "gradient", "attune": 0.5, "rows": [["#c4e880", "#88bc50", "#5c8c40"], ["#e8d494", "#bc9c58", "#8c7040"], ["#f4c0c8", "#d08898", "#a06074"]]},
    # The same places as in "skin" and "goblin", so the dead still resemble who they were.
    "dead_skin": {"kind": "gradient", "attune": 0.3, "rows": [
        ["#d4dcc8", "#bcc8b0", "#a0ac94", "#84907c", "#6c7868", "#5a665a"],
        ["#dcdcc0", "#c4c6a4", "#a8aa88", "#8a8e70", "#70745c", "#5e6250"],
        ["#c8d8c8", "#acc0b0", "#90a698", "#748a80", "#5e7068", "#50605a"]]},
    "dead_goblin": {"kind": "gradient", "attune": 0.35, "rows": [
        ["#bcc498", "#98a47c", "#788664", "#5e6c50"],
        ["#a4c0b0", "#7c9c90", "#5e7e76", "#4a645e"],
        ["#c4bc98", "#a09878", "#80795e", "#66604c"]]},
    "dead_fur": {"kind": "gradient", "attune": 0.4, "rows": [["#c0c0b0", "#94988a", "#6e7468"], ["#c4b898", "#968c74", "#706a58"]]},
    "dead_scale": {"kind": "gradient", "attune": 0.45, "rows": [["#c4b4a8", "#98887e", "#6e625e"], ["#c0c4a4", "#90967c", "#686e5e"], ["#b0bcc4", "#828e98", "#5e6872"]]},
    # "choice": Variant picks one entry. Repeat an entry to make it more common.
    "hair": {"kind": "choice", "attune": 0.35, "colors": [
        "#5a484c", "#6e4c40", "#8a5a3c", "#a87044", "#4c4450", "#c89050", "#eccc80", "#c86038", "#6e4c40", "#b04c38", "#d0ccd0", "#6a6478"]},
    "coat": {"kind": "choice", "colors": ["#e8dcc8", "#c89058", "#8c6448", "#5c5058", "#f4f0e8", "#b0a49c", "#a85c38", "#d8b078"]},
    "pale_hair": {"kind": "choice", "attune": 0.35, "colors": ["#f0ecf4", "#d8dcec", "#c8d8f0", "#e8dcc8", "#c4b8d8", "#a8b0c4"]},
    "cloth": {"kind": "choice", "colors": [
        "#d05848", "#5c88d0", "#64a868", "#d8a848", "#a070c0", "#50a8a8", "#58a8cc", "#8890a8", "#b85880", "#a8a060", "#7078c8", "#d0c0a0"]},
    "trim": {"kind": "choice", "colors": ["#e8d8b0", "#a8b8d8", "#d8b060", "#c88868", "#98b890", "#b898b8", "#8c7c70"]},
    # The colour of the element itself. "default" is used by creatures that are not attuned.
    "element": {"kind": "element", "default": "#8cd8f8"},
    "soul": {"kind": "element", "default": "#70f0d0"},
    "ember": {"kind": "element", "default": "#ffb048"},
}
SLOTS = set(PALETTES)
ELEMENTS = {"fire": "#ff8438", "water": "#4c9cff", "earth": "#c8944c", "wind": "#a4f0c4", "light": "#fff0a8", "dark": "#9458f0"}


# ---------------------------------------------------------------- drawing

class G:
    """A grid of characters. '.' is empty, a space leaves what is already there."""

    def __init__(self, w, h=None):
        self.w, self.h = w, h or w
        self.a = [["."] * self.w for _ in range(self.h)]

    def px(self, x, y, c):
        x, y = int(x), int(y)
        if 0 <= x < self.w and 0 <= y < self.h and c != " ":
            self.a[y][x] = c
        return self

    def dots(self, c, *pts):
        for x, y in pts: self.px(x, y, c)
        return self

    def rows(self, x, y, text, keep=True):
        """Pastes rows of text. With keep, '.' does not erase."""
        for j, r in enumerate(l for l in text.strip("\n").split("\n")):
            for i, c in enumerate(r.rstrip()):
                if not (keep and c == "."): self.px(x + i, y + j, c)
        return self

    def ell(self, cx, cy, rx, ry, c, only=None):
        for y in range(self.h):
            for x in range(self.w):
                if ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 <= 1 and (only is None or self.a[y][x] in only): self.a[y][x] = c
        return self

    def poly(self, pts, c):
        n = len(pts)
        for y in range(self.h):
            for x in range(self.w):
                inside = False
                for i in range(n):
                    (x1, y1), (x2, y2) = pts[i], pts[i - 1]
                    if (y1 > y) != (y2 > y) and x < (x2 - x1) * (y - y1) / (y2 - y1) + x1: inside = not inside
                if inside: self.a[y][x] = c
        return self

    def line(self, x0, y0, x1, y1, c):
        n = max(abs(x1 - x0), abs(y1 - y0), 1)
        for i in range(n + 1): self.px(round(x0 + (x1 - x0) * i / n), round(y0 + (y1 - y0) * i / n), c)
        return self

    def path(self, c, *pts):
        for a, b in zip(pts, pts[1:]): self.line(*a, *b, c)
        return self

    def rect(self, x, y, w, h, c):
        for j in range(h):
            for i in range(w): self.px(x + i, y + j, c)
        return self

    def tube(self, c, pts, r0, r1=None):
        """A limb: a thick line through the points that may grow thinner."""
        r1 = r0 if r1 is None else r1
        steps = [(x0 + (x1 - x0) * i / 12, y0 + (y1 - y0) * i / 12) for (x0, y0), (x1, y1) in zip(pts, pts[1:]) for i in range(13)]
        for i, (x, y) in enumerate(steps):
            r = r0 + (r1 - r0) * i / (len(steps) - 1)
            self.ell(x, y, r, r, c)
        return self

    def twin(self, f):
        """Draws something and its mirror image."""
        t = G(self.w, self.h)
        f(t)
        for y in range(self.h):
            for x in range(self.w):
                if t.a[y][x] != ".": self.px(x, y, t.a[y][x]).px(self.w - 1 - x, y, t.a[y][x])
        return self

    def swap(self, a, b, where=lambda x, y: True):
        for y in range(self.h):
            for x in range(self.w):
                if self.a[y][x] == a and where(x, y): self.a[y][x] = b
        return self


def arc(g, cx, cy, rx, ry, c, a0=0.0, a1=2.0, thick=1, every=1):
    """Part of an ellipse; angles in half turns, 0 is right, clockwise."""
    n = round(max(rx, ry) * 7) + 8
    for i in range(n):
        if i % every: continue
        a = math.pi * (a0 + (a1 - a0) * i / n)
        for t in range(thick): g.px(round(cx + (rx - t * .7) * math.cos(a)), round(cy + (ry - t * .7) * math.sin(a)), c)
    return g


def fit(text, size=None, legend=None):
    """Rows of text, centred horizontally and standing near the bottom of a canvas that is large enough."""
    rows = [r.rstrip() for r in text.strip("\n").split("\n")]
    w, h = max(map(len, rows)), len(rows)
    if size is None: size = next(s for s in (16, 20, 24, 28, 32, 40) if w + 2 <= s and h + 2 <= s)
    g = G(size)
    spare = size - h
    return g.rows((size - w) // 2, spare - max(1, spare // 2 - 1) if spare > 2 else spare // 2, text)


SPEC = re.compile(r"^(#[0-9a-f]{6}|[a-z_]+)([+-]\d)?(?:=(\d))?(?:@([\d.]+))?(~)?$")
DEFAULT = "o:#17131f w:#f8f2e0 k:#1f1a29 r:#f0483c y:#ffd84a"


def legend(text):
    out = {}
    for part in (DEFAULT + " " + text).split():
        c, spec = part.split(":", 1)
        m = SPEC.match(spec)
        if not m: raise ValueError(part)
        name, off, tone, alpha, noline = m.groups()
        if name[0] != "#" and name not in RAMPS and name not in SLOTS: raise ValueError("unknown colour " + part)
        out[c] = (name, int(off or 0), None if tone is None else int(tone), float(alpha or 1), bool(noline))
    return out


def tones(g):
    """Automatic light: every connected area of one character is treated as something rounded, lit from the top left."""
    T = [[2] * g.w for _ in range(g.h)]
    seen = [[False] * g.w for _ in range(g.h)]
    for y in range(g.h):
        for x in range(g.w):
            c = g.a[y][x]
            if c == "." or seen[y][x]: continue
            area, todo = [], [(x, y)]
            seen[y][x] = True
            while todo:
                px, py = todo.pop()
                area.append((px, py))
                for dx in (-1, 0, 1):
                    for dy in (-1, 0, 1):
                        nx, ny = px + dx, py + dy
                        if 0 <= nx < g.w and 0 <= ny < g.h and not seen[ny][nx] and g.a[ny][nx] == c:
                            seen[ny][nx] = True
                            todo.append((nx, ny))
            inside = set(area)
            xs, ys = [p[0] for p in area], [p[1] for p in area]
            cx, cy = (min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2
            rx, ry = max((max(xs) - min(xs)) / 2, 1.5), max((max(ys) - min(ys)) / 2, 1.5)
            for (px, py) in area:
                v = -0.62 * (px - cx) / rx - 0.95 * (py - cy) / ry
                up, down = (px, py - 1) not in inside, (px, py + 1) not in inside
                left, right = (px - 1, py) not in inside, (px + 1, py) not in inside
                if up != down: v += 0.55 if up else -0.6
                if left != right: v += 0.3 if left else -0.4
                T[py][px] = max(1, min(4, round(2.1 + v)))
    return T


def render(g, leg, outline=LINE):
    """Turns a grid into layers: {None: fixed colours, slot: greyscale}, each an array of h x w x 4."""
    leg = legend(leg)
    T = tones(g)
    layers, order, lined = {}, [None], np.zeros((g.h, g.w), bool)
    owner = [[None] * g.w for _ in range(g.h)]
    layers[None] = np.zeros((g.h, g.w, 4), np.float32)
    for y in range(g.h):
        for x in range(g.w):
            c = g.a[y][x]
            if c == ".": continue
            if c not in leg: raise ValueError(f"'{c}' is not in the legend")
            name, off, tone, alpha, noline = leg[c]
            t = max(0, min(4, (T[y][x] if tone is None else tone) + off))
            if name[0] == "#": slot, col = None, rgb(name)
            elif name in RAMPS: slot, col = None, RAMPS[name][t]
            else: slot, col = name, GREY[t]
            if slot not in layers:
                layers[slot] = np.zeros((g.h, g.w, 4), np.float32)
                order.append(slot)
            layers[slot][y, x] = (*col, alpha * 255)
            owner[y][x] = slot
            lined[y, x] = not noline
    if outline:
        o = rgb(outline)
        for y in range(g.h):
            for x in range(g.w):
                if g.a[y][x] != ".": continue
                if any(0 <= x + dx < g.w and 0 <= y + dy < g.h and lined[y + dy, x + dx] for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))):
                    layers[None][y, x] = (*o, 255)
    # Lower layers reach a little under the layers above them, so that no gap shows when a sprite is scaled.
    solid = np.maximum.reduce([l[..., 3] for l in layers.values()]) == 255
    for i, slot in enumerate(order[:-1]):
        l = layers[slot]
        for _ in range(3):
            have = l[..., 3] > 0
            add = l.copy()
            for y, x in zip(*np.where(~have & solid)):
                near = [l[ny, nx, :3] for ny, nx in ((y - 1, x), (y + 1, x), (y, x - 1), (y, x + 1))
                        if 0 <= ny < g.h and 0 <= nx < g.w and l[ny, nx, 3] == 255]
                above = any(layers[s][y, x, 3] == 255 for s in order[i + 1:])
                if near and above: add[y, x] = (*np.mean(near, 0), 255)
            l = layers[slot] = add
    return [(s, layers[s]) for s in order if layers[s][..., 3].any()]


SPRITES = {}   # id: manifest entry
FILES = {}     # file name: array
SECTION = ["misc"]


def save(name, arr):
    FILES[f"{SECTION[0]}/{name}.png"] = np.clip(np.round(arr), 0, 255).astype(np.uint8)
    return f"{SECTION[0]}/{name}.png"


def layers_of(name, g, leg, outline=LINE):
    out = []
    for slot, arr in render(g, leg, outline):
        e = {"file": save(name if slot is None else f"{name}.{slot}", arr)}
        if slot: e["tint"] = slot
        out.append(e)
    return out


def add(id, g, leg="", outline=LINE, **extra):
    if isinstance(g, str): g = fit(g)
    SPRITES[id] = {"layers": layers_of(id, g, leg, outline), **extra}
    return g


def add_rgb(id, arr, **extra):
    """A finished picture of h x w x 3 or 4 values."""
    if arr.shape[2] == 3: arr = np.dstack([arr, np.full(arr.shape[:2], 255.0)])
    SPRITES[id] = {"layers": [{"file": save(id, arr)}], **extra}



# ================================================================ preview
# Puts layers together the same way as scripts/SpriteBook.cs does.

def mixed(variant, slot):
    """The entry a Variant picks depends on the slot too, so hair and clothes vary independently."""
    h = 2166136261
    for c in slot: h = ((h ^ ord(c)) * 16777619) & 0xFFFFFFFF
    h ^= (variant * 2654435761) & 0xFFFFFFFF
    h ^= h >> 15
    h = (h * 0x2C1B3C6D) & 0xFFFFFFFF
    return h ^ (h >> 12)


def tint(slot, look):
    p = PALETTES[slot]
    shade, hue, variant, element, strength = look
    el = np.array(rgb(element), float)
    if p["kind"] == "element": return np.array(rgb(p["default"])) * (1 - strength) + el * strength
    if p["kind"] == "choice": c = np.array(rgb(p["colors"][mixed(variant, slot) % len(p["colors"])]), float)
    else:
        def along(items, t, get):
            f = min(max(t, 0), 1) * (len(items) - 1)
            i = min(int(f), max(len(items) - 2, 0))
            return get(items[i]) + (get(items[min(i + 1, len(items) - 1)]) - get(items[i])) * (f - i)
        c = along(p["rows"], hue, lambda row: along(row, shade, lambda h: np.array(rgb(h), float)))
    k = p.get("attune", 0) * strength
    return c * (1 - k) + el * k


PLAIN = (0.4, 0.4, 0, "#ffffff", 0.0)


def compose(id, look=PLAIN):
    out = None
    for l in SPRITES[id]["layers"]:
        f = l["file"] if "file" in l else l["files"][mixed(look[2], l.get("pick", "")) % len(l["files"])]
        a = FILES[f].astype(float)
        if "tint" in l: a = a * np.array([*(tint(l["tint"], look) / 255), 1])
        if out is None: out = np.zeros_like(a)
        k = a[..., 3:] / 255
        both = k + out[..., 3:] / 255 * (1 - k)
        out = np.dstack([np.where(both > 0, (a[..., :3] * k + out[..., :3] * out[..., 3:] / 255 * (1 - k)) / np.maximum(both, 1e-6), 0), both * 255])
    return Image.fromarray(np.clip(out, 0, 255).astype(np.uint8), "RGBA")


def picture(ids, look=PLAIN, scale=1, flip=False):
    """Several sprites on top of each other: a body, its outfit and what it holds."""
    im, at, ox, oy = Image.new("RGBA", (40, 40)), None, 0, 0
    fits = ""
    for id in ids:
        s = SPRITES[id]
        if "body" in s or "hand" in s: fits, at = s.get("body", ""), s.get("hand")
        elif fits and f"{id}.{fits}" in SPRITES: id = f"{id}.{fits}"
        p = compose(id, look)
        x, y = 20 - p.width // 2, 20 - p.height // 2
        if "grip" in s and at:
            b = compose(ids[0], look)
            x, y = 20 - b.width // 2 + at[0] - s["grip"][0], 20 - b.height // 2 + at[1] - s["grip"][1]
        elif "grip" in s: x, y = 20 - p.width // 2, 20 - p.height // 2
        im.alpha_composite(p, (max(x, 0), max(y, 0)))
    if flip: im = im.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
    return im.resize((40 * scale, 40 * scale), Image.NEAREST) if scale != 1 else im

# ================================================================ creatures
# Everything looks to the right. "hand" is the pixel where a held item is gripped.
SECTION[0] = "creatures"

# ---- rats
FUR = "F:fur G:fur l:fur+1 L:fur=4 d:fur=1 s:fur=0 e:pink E:pink=1 n:pink=3 t:pink=2 T:pink=1 c:pink=3 "
add("rat", """
t..........ee...
.t........eEEe..
.t..FFFF..dFFF..
t.FFFFFFFdFFFFF.
t.FFFFFFFFFFoFFF
.tGGFFFFFFFFFFFn
..GGGFFFFFdLLw..
..GGGLLLLFF.....
..cc.c...c.cc...
""", FUR)

add("dire_rat", """
.......s..s..s.........
......ss.ss.ss..ee.....
.....sddsddsddseEEe....
....sddddddddddFeEF....
...dFFFFFFFFFFFFFFFF...
...FFFFFFFFFFdFFFrFFFF.
..FFFFFFFFFFdFFFFFFFFFn
T.FGGGGFFFFFdFFFFFFww..
t.GGGGGFFFFFFdFFFw..w..
t.GGGGGFFFFFFFdd.......
t.GGGGGLLLLFFFF........
.tGGGGLLLLFFFFF........
..tFFF.....FFFF........
...FFF.....FF.FF.......
...ccw.....ccwccw......
""", FUR)

add("shade_rat", """
...........S..S.
u...........SS..
.u...SSSSS.SSSS.
.uu.SSSSSSSSSySS
u.uSSSSSSSSSSSSS
.uuSSSSSSSSSSS..
u.vSSSvSSSvSS...
..v.vS..vS.vS...
.u...v...v..v...
""", "S:shade u:shade=2@0.45~ v:shade=2@0.75~ y:ember=4", outline="#0d0a16")

add("plague_rat", """
.......bbb.............
......bBBBb....e.......
.....FFbbbFFF.eEe......
...FFFFFFFFFFFFeEFF....
..FFFFFFFFFFFFFFFFFFF..
.FFFbbFFFFFFdFFFFyFFFF.
.FFbBBbFFdFdFFFFFFFFFFn
.FGGbbGFFdFdFFFFFFFww..
TFGGGGGFFdFdFbbFFw.gw..
t.GGGGGFFFFFdbBbF..g...
t.GGGGGFFFFFFFbFF......
tt.GGGG.FF.FFFF....g...
.t.FFF......FF.FF......
..tFF.......FF..FF.....
...ccw......ccw.ccw....
""", FUR.replace("F:fur ", "F:rot-1 ").replace("G:fur ", "G:rot-1 ").replace("d:fur=1", "d:rot=0") + "b:venom=2 B:venom=4 g:venom=3 y:venom=4")

# ---- slimes
SLIME = "S:slime N:slime=1 M:slime=0 g:slime=4 h:#ffffff@0.9 "
add("slime", """
......SSSS......
....SSSSSSSS....
...ShhSSSSSSS...
..ShhSSSSSSSSS..
..ShSSSNNNSSSS..
.SSSSSNNMNNSSSS.
.SSSSSNMwMNSSgS.
.SSSSSNNMNNSggS.
.SSSSSSNNNSSggS.
..SSSSSSSSSggS..
""", SLIME)

add("acid_slime", """
.....b......b...
........SS......
..b...SSSSS..b..
.....SShSSSS....
....SShSSSSSS...
....SSSSNNSSS...
...SSBSNNMNSSS..
...SSSSNMMNSBS..
..SSSSSSNNSSSSS.
..SBSSSSSSBSSgS.
.SSSSSBSSSSSSggS
.SS.SSSS.SSS.SSS
.S...SS...S...S.
pppppppppppppppp
""", SLIME.replace("slime", "acid") + "b:acid=4 B:acid=4 p:acid=1@0.7~")

add("mana_slime", """
.......S.......
.......SS......
..m....SS...m..
......SSSS.....
.....SSSSSS....
m...SShSSSSS..m
...SShSWWSSSS..
...SSSWwwWSSS..
..SSSSWwwWSSSS.
..SSSSSWWSSSSS.
..SSSSSSSSSggS.
m..SSSSSSSggS.m
....SSSSSSSS...
""", "S:mana g:mana=4 h:#ffffff@0.9 W:mana=4 w:#ffffff m:mana=4")


def crystal(g, x, y, h, w, lean, a="A", b="B", c="C"):
    """A crystal standing on x,y: light left face, dark right face."""
    tx, ty = x + lean, y - h
    g.poly([(x - w, y), (x - w + lean * .7, y - h * .65), (tx, ty), (x + w + lean * .7, y - h * .65), (x + w, y)], b)
    g.poly([(x - w, y), (x - w + lean * .7, y - h * .65), (tx, ty), (x + .4 + lean * .7, y - h * .55), (x + .4, y)], a)
    g.line(round(x - w + lean * .7 + .5), round(y - h * .6), round(tx), round(ty) + 1, c)


g = G(24)
crystal(g, 6, 14, 10, 2.2, -3)
crystal(g, 17.5, 14, 11, 2.3, 3)
crystal(g, 12, 13, 12.4, 2.8, 0)
g.ell(11.5, 16.5, 10, 5.8, "S").rect(0, 22, 24, 2, ".")
crystal(g, 3.5, 21, 5, 1.6, -1.4)
crystal(g, 20, 21, 6, 1.7, 1.5)
g.rows(9, 14, ".NN.\nNwwN\nNwwN\n.NN.").dots("h", (5, 14), (6, 13), (4, 15), (5, 13))
add("crystal_slime", g, "S:mana N:mana=1 w:#ffffff h:#ffffff A:mana=3 B:mana=1 C:#f4ffff@0.85")

g = G(24)
g.ell(11.5, 14.5, 10.3, 7.4, "S").rect(0, 22, 24, 2, ".")
g.rows(3, 4, """
..ee.........
.eEEe........
.eEEE........
.eEE.........
""")                                                               # a rat's ear
g.rows(14, 4, "....G.\n..GGG.\n.GGGG.\nGGgG..\nGGG...")           # a goblin's ear
g.path("a", (21, 12), (23, 9)).path("a", (20, 16), (23, 15), (23, 19)).path("a", (2, 13), (0, 10)).path("a", (2, 17), (0, 17), (0, 20))
g.rows(10, 3, "b.b\nbbb\n.b.\n.b.\n.b.\n.b.")                      # a bone
g.rows(12, 13, ".bbbb.\nbbbbbb\nbkbbkb\nbbkkbb\n.bbbb.\n.bkbk.")   # a skull floating inside
g.rows(5, 10, ".www.\nwwyyw\nwwkyw\n.www.").rows(4, 17, ".ww\nwrk\n.w.").rows(15, 9, "yy\nyk")
g.dots("h", (4, 11), (3, 12), (4, 12))
add("chimera_slime", g, "S:slime h:#ffffff@0.9 e:pink E:pink=1 G:goblin g:goblin=1 a:chitin b:bone")

g = G(20)
g.ell(9.5, 13, 7.6, 5.4, "S").rect(0, 18, 20, 2, ".")
g.poly([(3, 11), (2.5, 4), (6, 8), (7, 2), (9.5, 6), (12, 0), (13, 6), (17, 3), (16, 11)], "S")
g.poly([(5, 13), (6, 9), (8, 10), (9.5, 6), (11, 10), (13.5, 7), (14, 13), (10, 16)], "L")
g.rows(8, 11, ".ww.\nwwww\nwwww\n.ww.").dots("m", (1, 1), (4, 1), (17, 0), (18, 6), (1, 8), (9, 1))
g.dots("h", (4, 11), (3, 12))
add("elemental_slime", g, "S:element L:element=4 w:#ffffff m:element=4 h:#ffffff@0.8")

# ---- goblins
GOB = "G:goblin A:goblin H:goblin e:goblin=1 d:goblin=1 y:#ffe060 L:leather b:wood=1 B:gold w:bone=4 "
add("goblin", """
......GGGG......
.....GGGGGG.....
G...GGGGGGGG...G
GGG.GGGGGGGG.GGG
.GeGGGyoGGyoGeG.
..GGGGGGGGGGGG..
.....GGdddGG....
......GwGGw.....
....ALLLLLLA....
....ALLLLLLA....
....AbbbBbbA....
....H.LLLL.H....
.....GG..GG.....
.....GGG.GGG....
""", GOB, hand=[12, 11])

add("hobgoblin", """
........tt........
.......ttt........
......ttGGG.......
.....GGGGGGG......
.G..GGGGGGGGG..G..
.GGeGGGyoGGyoeGG..
..GGGGGGGGGGGGG...
....GGGdddddG.....
..PPPGGwGGGwGPPP..
.PPPPPLGGGGLPPPPP.
.PPPLLLLLLLLLLPPP.
.AAALLLLLLLLLLAAA.
.AAA.LLLLLLLL.AAA.
.AAA.bbbBBbbb.AAA.
.HHH.LLLLLLLL.HHH.
.....LLLLLLLL.....
.....GGG..GGG.....
.....GGG..GGG.....
....bbbb..bbbb....
""", GOB + "t:dark P:iron", hand=[16, 15])

add("goblin_shaman", """
..f....f....f.....
..Ff..fF...fF.....
...Ff.fFf.fFf.....
....bbbbbbbb......
....WWWWWWWWW.....
G..GWWWWWWWWWG...G
GGGGWWkkWWkkWGGGG.
.GeGWWkEWWkEWGeG..
...GWWWWkWWWW.....
....WWkWkWkWW.....
.....GWWWWWG......
...ARRBRRBRRA.....
...ARRRBBRRRA.....
...AARRRRRRAA.....
...H.RRRRRR.H.....
....RRRRRRRR......
....rRrRrRrR......
.....GG..GG.......
""", GOB + "f:red F:white W:bone R:purple r:purple=1 E:element=4", hand=[12, 14])

add("goblin_scout", """
.......CCCC.....
.....CCCCCCC....
....CCCCCCCCC...
G...CCcccccCC...
GGG.CcGGGGGGC.GG
.GeGCcGyoGyoCGG.
...CCcGGGGGGC...
...CCCcGGddC....
..CCCCCccCCC....
..CCCALLLLA.....
.CCC.ALLbLA.....
.CCC.AbbBbA.....
.CC..HLLLLH.....
.C....GG.GG.....
......GG..GG....
""", GOB + "C:green c:green=0", hand=[11, 12])

add("ogre", """
........GGGGG.........
.......GGGGGGG........
.....eGGGGGGGGGe......
.....GGGyoGGyoGG......
......GGGGGGGGG.......
...AAAGwdddddwGAAA....
..AAAAAwGGGGGwAAAAAA..
.AAAAAAGGGGGGGAAAAAAA.
.AAAAAGGGGGGGGGAAAAAA.
AAAAAGGGGGGGGGGGAAAAA.
AAAA.GGGGGGGGGGGG.AAAA
AAAA.GGGGGGGGGGGG.AAAA
AAAA.GGGGGGdGGGGG.AAAA
AAAA.GGGGGGGGGGGG.AAAA
.HHH.bbbbbbBBbbbb.HHH.
.HHH.LLLLLLLLLLLL.HHH.
.....LLLLLLLLLLLL.....
.....LGGGG.LGGGG......
......GGGG..GGGG......
.....GGGGG..GGGGG.....
.....wGwGw..wGwGw.....
""", GOB, hand=[20, 16])

add("goblin_warlord", """
...w...........w.....
...ww....r....ww.....
...www..rrr..www.....
....wwIIIIIIIww......
.....IIIIIIIII.......
.GG.IIIBBBBBIII.GG...
..GGGGGyoGGyoGGGG....
...GeGGGGGGGGGeG.....
.....GGwdddwGG.......
..IIIIIGGGGGIIIII....
.IIIIIIIIIIIIIIIII...
CIIIIIDDDDDDDIIIIIC..
CCAAADDDBBBDDDAAACC..
CCAAADDDDBDDDDAAACC..
CCAAA.DDDDDDD.AAACC..
CCHHH.bbbBbbb.HHHCC..
CCCHHLLLLLLLLLHHCCC..
CCCC.LLLLLLLLL.CCCC..
CCCC.GGG...GGG.CCCC..
.CCC.III...III.CCC...
.....IIII..IIII......
""", GOB + "I:iron D:dark C:red r:red=3 w:bone", hand=[18, 17])

add("goblin_necromancer", """
.........VV.........
........VVVV........
.......VVVVVV.......
......VVVVVVVV......
G.....VVvvvvvVV....G
GGG..VVvvvvvvvV..GGG
.GeGGVVvEEvvEEVGGeG.
...GGVVvvEvvEvVGG...
.....VVVvGGGvVV.....
....VVVVVvvvVVVV....
...VVWWVVVVVVWWVV...
...VWkkWVVVVWkkWV...
..VVVWWVVGGVVWWVVV..
..VVV.VVVEEVVV.VVV..
..VVV.VVVEEVVV.VVV..
...H..VVVVVVVV..H...
.....VVVVVVVVVV.....
.....VVVVVVVVVV.....
....VVVVVVVVVVVV....
....V.VV.VVV.VV.V...
""", GOB + "V:purple-1 v:#120c1c W:bone E:soul=4 G:goblin", hand=[18, 17])

add("goblin_delver", """
.................m..
.......IIII...m.mm..
.....IIIIIIII.mm.m..
....IIIIIIIyyI......
....IIIIIIIyyI..n...
.G.bbbbbbbbbbbbGnn..
.GGGGggGGggGGGGG....
..GeGgwGGgwGGeG.....
...GGGGGGGGGGG......
.....GGGdddGG.......
.CCCAALLLLLLAA......
CCCCAALLLLLLLAA.....
CMCCAALLLLLLLAA.....
CCMCAAbbbbBbbAA.....
CMMCHH.LLLLL.HH.....
CCCC..LLLLLLL.......
.CC...GGG.GGG.......
......LLL.LLL.......
......LLLLLLLL......
""", GOB + "I:gold m:element=4 n:element=3 M:element=3 C:leather-1 g:steel=1 w:steel=4", hand=[16, 15])

# ---- ants: three clearly separate body parts, legs with knees, feelers
ANT = "A:chitin H:chitin+1 T:chitin s:chitin=0 d:chitin=0 g:chitin=4 l:chitin=2 a:chitin=3 m:bone=3 M:bone=1 o:#0f0a14 "


def bands(g, cx, cy, every, bend, area="A", c="s", first=0):
    """Curved stripes over an abdomen."""
    for y in range(g.h):
        for x in range(g.w):
            if g.a[y][x] == area and round(x + bend * (y - cy) ** 2 - cx - first) % every == 0: g.a[y][x] = c


add("ant_worker", """
...............a
.............aa.
............a...
...AA.....HHH...
.AAgAA...HgHHH..
AAgAAAA..HHHoHH.
AAAAAAA.dTHHHHmm
AssssAAdTTdHH..m
AAAAAAA.TTTd....
.AssA..ll.l.ll..
......l.l.l...l.
.....l..l..l..l.
.....l..l..l..ll
""", ANT)

add("ant_soldier", """
..............aa...
.............a..aa.
...........HHHHH...
...AA.....HgHHHHH..
.AAgAA...HgHHHHHHH.
AAgAAAA..HHHHHHoHH.
AAAAAAA.dHHHHHHHmmm
AssssAAdTTHHHHHm..m
AAAAAAA.TTdHHHH.m..
AssssA..TTTdd.mmmmm
.AAAA..ll.l.ll.....
......l.l.l...l....
.....l..l..l...l...
.....l..l..l...l...
.....ll.ll.ll..ll..
""", ANT)

add("ant_carver", """
.............aa....
............a..aa..
...AA.....HHHH.....
.AAgAA...HgHHHHH...
AAgAAAA..HHHHHoH...
AAAAAAA.dHHHHHHHm..
AssssAAdTTdHHHHm.pp
AAAAAAA.TTTTddPPPPp
AssssA..TTTTTPPPPPP
.AAAA..ll.l.dPPPPp.
......l.l.l..PpPPpp
.....l..l..l.P.P.P.
.....l..l..l.p.P.P.
.....ll.ll.ll..p.p.
""", ANT + "P:stone p:iron=4")

g = G(24)
g.ell(5.8, 11, 5.6, 5.4, "A")
bands(g, 6, 11, 3, 0.05)
g.dots("g", (3, 7), (4, 7), (3, 8)).ell(12.2, 11.4, 2.7, 3.2, "T").ell(17.6, 9.2, 4.7, 4.8, "H")
g.rows(10, 6, "..p..\n.IIII\nIIIII\nIIIII\n.III.").rows(13, 2, "..pIIII..\n.IIIIIII.\nIIIIIIIII\nII.....II")
g.dots("s", (11, 11)).dots("p", (2, 5), (5, 4), (8, 5), (13, 3), (15, 1))
g.path("a", (19, 3), (20, 1), (22, 0)).path("a", (20, 4), (22, 3), (23, 3))
g.dots("y", (19, 8), (20, 8)).path("m", (21, 11), (23, 11), (23, 13)).path("m", (20, 13), (21, 15), (23, 15)).dots("M", (20, 12), (21, 12), (21, 14))
for x, k, f in ((10, -3, -5), (12, 0, 0), (14, 3, 4)): g.path("l", (x, 14), (x + k, 16), (x + f, 21), (x + f + 1, 21)).path("l", (x + 1, 14), (x + k + 1, 16))
g.path("l", (12, 14), (8, 17), (5, 21)).path("l", (14, 14), (17, 17), (20, 21), (21, 21))
g.swap("p", "P")
add("ant_vanguard", g, ANT + "I:iron P:bone=3 y:#ffd84a")

g = G(24)
g.ell(7, 12, 6.9, 7.3, "A")
bands(g, 7, 12, 4, 0.04, first=1)
g.dots("g", (4, 7), (5, 7), (3, 8), (4, 8), (8, 6)).ell(15.3, 12.3, 2.3, 2.6, "T").ell(19.2, 9.4, 3.3, 3.2, "H")
g.dots("d", (17, 11), (17, 12), (13, 11), (13, 12), (13, 13))
g.path("a", (20, 5), (21, 3), (23, 2)).path("a", (18, 5), (18, 3), (20, 1))
g.dots("o", (20, 9), (20, 8)).dots("m", (22, 11), (22, 12), (21, 13)).dots("Y", (16, 5), (17, 6), (18, 6), (19, 6), (18, 5), (20, 6), (21, 6), (20, 5), (22, 5), (22, 6))
for x, k, f in ((14, -2, -3), (15, 0, 0), (16, 2, 4)): g.path("l", (x, 15), (x + k, 17), (x + f, 21), (x + f + 1, 21))
QUEEN = ANT + "Y:gold=3 "
add("ant_queen", g, QUEEN)

g = G(28)
g.ell(8.5, 14.5, 8.3, 8.8, "A")
bands(g, 8, 14.5, 5, 0.035, first=2)
g.ell(8.5, 15, 4.4, 4.7, "e").ell(8.5, 15, 2.8, 3, "E").ell(8.2, 14.4, 1.3, 1.4, "W").dots("g", (4, 8), (5, 8), (3, 9), (4, 9), (3, 10))
g.poly([(16, 13), (3, 5), (0, 0), (7, 0.5), (18, 9)], "V").poly([(16.5, 13), (9, 5), (9, -1), (14, 1), (19, 9)], "v")
g.path("n", (16, 11), (8, 5), (3, 1)).path("n", (17, 10), (13, 5), (11, 1))
g.ell(18, 14.2, 2.9, 3.2, "T").ell(22.8, 11.4, 3.7, 3.5, "H").dots("d", (20, 13), (20, 14), (16, 14), (16, 15))
g.path("a", (24, 7), (24, 4), (26, 2), (27, 2)).path("a", (22, 7), (21, 3), (22, 1))
g.dots("E", (23, 11), (24, 11), (24, 10)).dots("m", (26, 13), (26, 14), (26, 15), (25, 16), (24, 15))
g.rows(19, 5, "Y..Y..Y\nYY.Y.YY\nYYYYYYY\n.YyYyY.")
for x, k, f in ((16, -3, -4), (18, 0, 0), (20, 3, 4)): g.path("l", (x, 17), (x + k, 20), (x + f, 25), (x + f + 1, 25))
add("ant_matriarch", g, QUEEN + "e:element=2 E:element=4 W:#ffffff v:white=3@0.7 V:white=2@0.7 n:white=4@0.8 y:red=3")

# A head like a door: this ant closes tunnels with it.
g = G(28)
for x, k, f in ((9, -3, -5), (12, 0, 0), (15, 2, 2)):
    for t in (0, 1): g.path("l", (x + t, 15), (x + k + t, 18), (x + f + t, 24))
    g.rect(x + f - 1, 24, 4, 1, "l")
g.ell(6.5, 12, 6.4, 6.3, "A")
bands(g, 6.5, 12, 4, 0.04)
g.dots("g", (4, 7), (3, 8), (4, 8)).ell(12.5, 11.5, 3.6, 5, "T").dots("P", (11, 5), (12, 4), (13, 5), (14, 4), (2, 5), (5, 4), (8, 5))
g.ell(20, 11.5, 7.4, 10.3, "d").ell(20.4, 11.5, 7, 10, "H")
for r in (0.78, 0.5):                                      # rings of growth on the shield
    for t in range(40): g.px(round(20.8 + 7 * r * math.cos(t / 40 * math.tau)), round(10.3 + 9.4 * r * math.sin(t / 40 * math.tau)), "D")
g.ell(20.8, 10.3, 1.6, 2.2, "B")
g.dots("P", (17, 3), (14, 9), (15, 16), (21, 1), (25, 3), (27, 9), (26, 16))
g.dots("o", (17, 17), (17, 18), (24, 17), (24, 18)).dots("P", (17, 17), (24, 17))
g.path("m", (18, 21), (16, 23), (17, 25), (19, 26)).path("m", (23, 21), (25, 23), (24, 25), (22, 26)).path("M", (19, 21), (17, 23), (18, 25)).path("M", (22, 21), (24, 23), (23, 25))
g.path("a", (22, 2), (23, 0), (25, 0)).path("a", (18, 2), (17, 0))
add("ant_colossus", g, ANT + "P:bone=3 y:#ffd84a D:chitin=1 B:chitin=4")

# ---- undead
DEAD = "B:bones b:bones=1 k:#17131f E:soul=4 "
add("skeleton", """
.....BBBBB....
....BBBBBBB...
....BkkBBkkB..
....BkEBBkEB..
.....BBBkBB...
......BkBkB...
...BB..bb..BB.
...B.BBBBBB.B.
...B.kkBkk..B.
...B.BBBBBB.B.
...B...B....B.
...B.BBBBB..B.
.....B...B....
.....BB..BB...
""", DEAD, hand=[13, 12])

add("zombie", """
.....hhhhh......
....hhRRRRR.....
....hRRRRRRR....
....RRRwoRwo....
....RRRRRRRR....
.....RRkkkR.....
...CCCRRRR......
..CCCCCCCCRRRRRR
..CCCgCCCCRRRRdR
..RRCCCCCC......
..RRCCGCCC......
..RR.CCCCC......
..dR.LLLLL......
.....RR..RR.....
.....RRR.RRR....
""", "R:rot d:rot=1 h:dark C:cloth-1 G:gore=2 g:gore=3 L:earth", hand=[14, 9])

add("skeleton_knight", """
.....p............
....ppp...........
...pp.IIIIII......
...p.IIIIIIII.....
..pp.IIIIIIIII....
.....IkkkkkkkI....
.....IkEEkEEkI....
.....IIkBkBkII....
......IBkBkB......
...IIIIIbbIIIII...
..IIIIIIIIIIIIII..
..CIIIIIIIIIIIII..
..CB.IIIIIIII..B..
..CB.kBBkBBk...B..
..CB.CCCCCCCC..B..
..CC.CC.CC.CC.....
..C...BB..BB......
.....III..III.....
""", DEAD + "I:iron-1 p:red C:red-1", hand=[17, 15])

add("wraith", """
......VVVVV.....
.....VVVVVVV....
....VVVVVVVVV...
....VVkkkkkkV...
....VkEEkEEkV...
....VkkkkkkkV...
...VVVkkkkkVV...
..VVVVVVVVVVVV..
.VVVVVVVVVVVVVBB
.VVV.VVVVVV.VVBB
.VBB.VVVVVV..B.B
..B.BVVVVVV.....
....vVVVVVVv....
.....vVvVVv.....
....v.v.vv.v....
......v...v.....
""", "V:shade v:shade=2@0.5~ k:#0e0a18 E:soul=4 B:bones", hand=[14, 10])

add("death_knight", """
...I............I...
..II............II..
..II..IIIIIIII..II..
...III.IIIIIII.II...
....IIIIIIIIIIII....
.....IIIIIIIIII.....
.....IkkkkkkkkI.....
.....IkEEEkEEEI.....
.....IIkkkkkkII.....
......IIkIkIII......
..JJJJ.IIIIII.JJJJ..
.JJJJJJIIIIIIJJJJJJ.
CJJJJJIIIEEIIIJJJJJC
CJJJIIIIEEEEIIIIJJJC
CCKKKIIIIEEIIIIKKKCC
CCKKKIIIIIIIIIIKKKCC
CCKKK.GGGGGGGG.KKKCC
CCKKK.IIIIIIII.KKKCC
CCCHH.CCIIIICC.HHCCC
CCCC..III..III..CCCC
.CCC..KKK..KKK..CCC.
..C..KKKK..KKKK..C..
""", DEAD + "I:dark+1 J:dark+1 K:dark+1 H:iron G:gold-1 C:purple-1", hand=[19, 18])

add("lich", """
....Y...Y...Y.......
....Y..YYY..Y.......
....YYYYrYYYY.......
....YYYYYYYYY.......
....BBBBBBBBBB......
....BkkkBBkkkB......
....BkEkBBkEkB......
.....BBBkkBBB.......
......BkBkBk........
..PPP..BBBB..PPP....
.PPPPPPYbbYPPPPPP...
.PPPPPPPYYPPPPPPP...
PPPPQQQPEEPQQQPPPP..
PPPPQQQPEEPQQQPPPP..
PPP.QQQPPPPQQQ.PPP..
PBB.QQQPYYPQQQ.BBP..
.B.BQQQPPPPQQQ.B.B..
....QQQPPPPQQQ......
...PQQQPPPPQQQP.....
...PPQPPPPPPQPP.....
..pPPpPPpPPPpPPp....
...p.p..p.pp.p.p....
""", DEAD + "Y:gold r:red=3 P:purple Q:purple-1 p:purple=1@0.6~", hand=[18, 18])

# ---- others
g = G(20)
for s in (-1, 1):
    cx = 9 if s < 0 else 10
    for pts in (((3, 6), (6, 2), (8, 4)), ((3, 8), (7, 6), (9, 8)), ((3, 9), (7, 11), (8, 14)), ((3, 10), (5, 14), (6, 18))):
        g.path("L", *[(cx + s * x, y) for x, y in pts])
g.ell(9.5, 12.5, 4.6, 5, "A").ell(9.5, 6, 3.1, 2.9, "H")
g.rows(7, 9, "R....R\n.RRRR.\n..RR..\n..RR..\n.RRRR.\nR....R").dots("r", (8, 4), (11, 4), (9, 3), (10, 3)).dots("w", (8, 2), (11, 2))
add("cave_spider", g, "A:shade H:shade L:shade=2 R:red=3")

add("unknown", """
...F......F.....
...FF....FF.....
...FFFFFFFFF....
..FFFFFFFFFFF...
..FFFFwwFFwwF...
..FFFFwoFFwoFF..
.FFFFFFFFFFFFF..
.FFFFFFFFddFFF..
.FFFFFFFFFFFFF..
.FFFFLLLLLLFFF..
.FFFFLLLLLLFFF..
..FFFFLLLLFFFF..
..FFFF.FFFFFF...
..cccc..cccc....
""", FUR)

# ================================================================ people
# Canvas 20x20. The rows below start at column 2, so the body stands on columns 6 to 13 and has room for hats.
SECTION[0] = "people"

HUMAN = """
.....SSSSSS.....
.....SSSSSS.....
....SSSSSSSS....
....SSSoSSoS....
....SSSSSSSS....
.....SSssSS.....
......NNNN......
....AUUUUUUA....
....AUUUUUUA....
....AUUUUUUA....
....AUUUUUUA....
....HPPPPPPH....
.....PP..PP.....
.....BB..BB.....
"""
ELF = """
.....SSSSSS.....
..e..SSSSSS..e..
..ee.SSSSSS.ee..
...eSSSoSSoSe...
....eSSSSSSe....
.....SSssSS.....
......NNNN......
....AUUUUUUA....
....A.UUUU.A....
....A.UUUU.A....
....AUUUUUUA....
....HPPPPPPH....
.....PP..PP.....
.....BB..BB.....
"""
DWARF = """
.....SSSSSS.....
....SSSSSSSS....
....SSSSSSSS....
....SSoSSoSS....
....SSSnnSSS....
....SSSssSSS....
...UUNNNNNNUU...
..AAUUUUUUUUAA..
..AAUUUUUUUUAA..
..AAUUUUUUUUAA..
..HHPPPPPPPPHH..
....PPP..PPP....
...BBBB..BBBB...
"""
BODY = "S:skin=3 A:skin+1 H:skin e:skin N:skin=1 s:skin=2 n:skin=4 U:linen P:earth B:leather=1 o:#1a1420 "

HAIR = {   # rows start above the head: row 0 is two rows above the hair line of a human
    "short": """
................
.....HHHHHH.....
....HHHHHHHH....
....HHHHHHHH....
....HHd..dHH....
....H...........
""", "long": """
................
.....HHHHHH.....
....HHHHHHHH....
...HHHHHHHHHH...
...HHd.....HH...
...HH......HH...
...HH......HH...
...HHd.....HH...
...HHH....HHH...
...HHH....HHH...
....HH.....H....
""", "ponytail": """
................
.....HHHHHH.....
....HHHHHHHH....
.HHdHHHHHHHH....
HHHdHHd....H....
HHd.H...........
HHd.............
.HHd............
..Hd............
""", "bun": """
......HHHH......
.....HHHHHH.....
.....dddddd.....
....HHHHHHHH....
....HHd...HH....
....H......H....
""", "curls": """
.....HH.HH......
...HHHHHHHHH....
..HHHHHHHHHHH...
..HHHHHHHHHHHH..
..HHHd..d.dHHH..
..HHd......HHH..
..HH.......HH...
...H.......H....
""", "braid": """
................
.....HHHHHH.....
....HHHHHHHH....
...HHHHHHHHH....
...HHHd....H....
...HH...........
...Hd...........
...HH...........
...dH...........
...HH...........
...dH...........
....h...........
""", "bob": """
................
.....HHHHHH.....
...HHHHHHHHHH...
...HHHHHHHHHH...
...HHdHd..HHH...
...HH......HH...
...HH......HH...
...HH......HH...
""", "beard": """
................
.....HHHHHH.....
....HHHHHHHH....
....HHHHHHHH....
....HHd..dHH....
....H......H....
....H......H....
....HHHddHHH....
.....HHHHHH.....
......HHHH......
""", "bald_beard": """
................
................
................
................
................
....H......H....
....H......H....
....HHHddHHH....
.....HHHHHH.....
......HHHH......
""", "crest": """
......HHHH......
.....HHHHHH.....
.....HHHHHHH....
....dHHHHHH.....
....d.HH........
................
"""}
DWARF_HAIR = {
    "short_beard": """
................
.....HHHHHH.....
....HHHHHHHH....
...HHHHHHHHHH...
...HHd....dHH...
...HH......HH...
...HH......HH...
...HHHHHHHHHH...
....HHHddHHH....
.....HHHHHH.....
......HHHH......
""", "bald_beard": """
................
................
................
................
................
...HH......HH...
...HH......HH...
...HHHHHHHHHH...
...HHHHddHHHH...
....HHHHHHHH....
....HHhHHhHH....
.....HH..HH.....
""", "braids": """
................
.....HHHHHH.....
....HHHHHHHH....
...HHHHHHHHHH...
..HHHd....dHHH..
..HHd......dHH..
..HH........HH..
..dH........Hd..
..HH........HH..
..dH........Hd..
..hh........hh..
""", "bun": """
.....HHHHHH.....
....HHHHHHHH....
.....dddddd.....
....HHHHHHHH....
...HHHHHHHHHH...
...HHd.....HH...
...Hd.......H...
""", "wild_beard": """
....H..HH..H....
...HHHHHHHHHH...
..HHHHHHHHHHHH..
..HHHHHHHHHHHH..
..HHd......dHH..
..HH........HH..
..HH........HH..
..HHHHHHHHHHHH..
...HHHHddHHHH...
....HHHHHHHH....
.....HHHHHH.....
""", "long": """
................
.....HHHHHH.....
....HHHHHHHH....
...HHHHHHHHHH...
..HHHHHd..HHHH..
..HHd......HHH..
..HHd......HHH..
..HHHd....HHHH..
...HHH....HHH...
...HH......HH...
"""}


def person(id, rows, y, hairs, hair_y, legend=BODY, **extra):
    g = G(20).rows(2, y, rows)
    layers = layers_of(id, g, legend)
    files, lines = [], []
    for name, text in hairs.items():
        h = G(20).rows(2, hair_y, text)
        # Only the part of the hair outline that lies outside the body is drawn, so faces stay clean.
        drawn = dict(render(h, "H:hair d:hair=1 h:gold=3"))
        line, tinted = drawn.get(None, np.zeros((20, 20, 4))), drawn.get("hair", np.zeros((20, 20, 4)))      # empty for bald heads
        body = np.array([[c != "." for c in r] for r in g.a])
        line[body & np.array([[c == "." for c in r] for r in h.a])] = 0
        lines.append(save(f"{id}_hair_{name}", line))
        files.append(save(f"{id}_hair_{name}.hair", tinted))
    if list(hairs) == ["none"]: lines = files = []
    SPRITES[id] = {"layers": layers + ([{"files": lines, "pick": "style"}, {"files": files, "tint": "hair", "pick": "style"}] if lines else []), **extra}


person("human", HUMAN, 4, HAIR, 2, body="human", hand=[13, 14])
person("elf", ELF, 4, {k: v for k, v in HAIR.items() if "beard" not in k}, 2, body="elf", hand=[13, 14])
person("dwarf", DWARF, 5, DWARF_HAIR, 3, body="dwarf", hand=[15, 15])


def outfit(id, rows, leg, y=2):
    """An outfit is drawn for humans and elves. The broader and shorter version for dwarves is made from it."""
    g = G(20).rows(2, y, rows)
    SPRITES[id] = {"layers": layers_of(id, g, leg)}
    d = G(20)
    across = {**{x: x - 2 for x in range(0, 6)}, 6: 5, 7: 6, 8: 7, 9: 8, 10: 9, 11: 10, 12: 11, 13: 12, 14: 13, 15: 14}
    down = {**{r: r - 1 for r in range(1, 11)}, 11: 11, 12: 12, 13: 13, 14: 15, 15: 16, 16: 16, 17: 17}
    for r in range(20):
        for x in range(20):
            # Shoulders and arms move outwards by one or two pixels, hats keep their width.
            if r <= 10: c = g.a[min(19, r - 1)][x] if r else "."
            else:
                src = {11: 11, 12: 12, 13: 13, 14: 14, 15: 15, 16: 16, 17: 17, 18: 18, 19: 19}[r]
                sx = {**{i: i + 2 for i in range(0, 5)}, 5: 6, 6: 7, 7: 8, 8: 8, 9: 9, 10: 10, 11: 11, 12: 11, 13: 12, 14: 13, **{i: i - 2 for i in range(15, 20)}}[x]
                c = g.a[src][sx]
            d.a[r][x] = c
    for x, r in ((9, 11), (10, 11), (9, 12), (10, 12)):          # room for the beard
        if g.a[10][x] == ".": d.a[r][x] = "."
    SPRITES[id + ".dwarf"] = {"layers": layers_of(id + ".dwarf", d, leg)}


WEAR = "C:cloth D:cloth-1 c:cloth=1 T:trim t:trim=1 I:iron i:iron=1 L:leather l:leather=1 B:leather=1 b:gold=3 W:white V:white-1 "
outfit("class_warrior", """
................
................
................
................
................
................
................
................
...IIi....iII...
..IIIIIIIIIIII..
..IIiIIIIIIiII..
....iIICCIIi....
....lIICCIIl....
.....bbCCbb.....
.....DCCCCD.....
.....II..II.....
.....II..II.....
""", WEAR, y=1)

outfit("class_ranger", """
...........r....
.....CCCCCrr....
...CCCCCCCCC....
..ccccccccccccc.
................
................
................
................
.ffTT......TT...
.fTTTTT..TTTTT..
.QLTTTTTTTTTTT..
.QQLLTTTTTTTT...
.QQ.LLLTTTTT....
....lllbblll....
....TTTTTTTT....
.....LL..LL.....
.....LL..LL.....
""".replace("T", "C").replace("c", "D"), WEAR + "r:red=3 f:white=4 Q:wood", y=1)

outfit("class_mage", """
........CCCC....
.......CCC.C....
.....CbCCCC.....
....bbbbbbbbb...
.DCCCCCCCCCCCCD.
................
................
................
................
................
....CCC..CCC....
...CCCCbbCCCC...
...DCCCCbCCCD...
...DDCCCbCCDD...
...DDCCCbCCDD...
....CCCCbCCC....
....CCCCbCCCC...
...CCCCCbCCCC...
...bbbbbbbbbb...
""", WEAR, y=0)

outfit("class_priest", """
................
................
......bb.bb.....
....bbbbbbbbb...
................
................
................
................
....WWWbbWWW....
...WWCWWWWCWW...
...WWCWWWWCWW...
...VWCWbbWCWV...
...VWCWWWWCWV...
...VWCWWWWCWV...
....WCWWWWCW....
....WbWWWWbW....
....WWWWWWWW....
...bbbbbbbbbb...
""", WEAR, y=1)

outfit("class_rogue", """
................
.....KKKKKK.....
...KKKKKKKKKK...
...KKKKKKKKKK...
...KKk.....KK...
...KKk.....KK...
...KKCCCCCCCK...
...KKKCCCCCKK...
...KKKKKKKKKK...
...KKKKLKKKKK...
...kKKLLKKKkK...
....KLLKKKKk....
....lllbbLLl....
....KKKKKKKL....
.....kK..Kk.....
.....LL..LL.....
.....LL..LL.....
""", WEAR + "K:dark k:dark=1", y=1)

outfit("job_smith", """
................
................
................
................
....CCCCCCCC....
....D...........
................
................
................
....TTL..LTT....
...TTTLLLLTTT...
.....LLLLLL.....
.....LLLiLL.....
....KlllllliK...
....KLLLLLLKK...
.....LLLLLL.....
.....LL..LL.....
.....BB..BB.....
""", WEAR + "K:dark ", y=0)

outfit("job_innkeeper", """
................
.....WWWWWW.....
....WWWWWWWW....
....VVVVVVVV....
................
................
................
................
....CC....CC....
...CCCWWWWCCC...
...DCCWWWWCCD...
.....CWWWWC.....
.....WWWWWW.....
....WWWWWWWW....
....WWWWWWWW....
....WWVWWVWW....
....CWWWWWWC....
....CCCCCCCC....
""", WEAR, y=1)

outfit("job_merchant", """
......CCCCC.b...
....CCCCCCCCC...
...CCCCCCCCCCC..
....bbbbbbbbb...
................
................
................
................
.PP.CCC..CCC....
PPPPCCCWWCCCC...
PPPPDCCWWCCCD...
PQQPDCCWbCCCD...
PPPPDCbbbbCCD...
PPPP.CCWbCCC....
.PP..CCWWCCC....
....CCC..CCC....
.....LL..LL.....
.....LL..LL.....
""", WEAR + "P:tan Q:tan=1", y=1)

outfit("job_guildmaster", """
................
................
................
................
................
................
................
................
...bbb....bbb...
..bbbbCWWCbbbb..
...CCCCWWCCCC...
...DCCbCCbCCD...
...DCCRRCCCCD...
...DbbbRRbbbD...
....CCCCRRCC....
....CCC..CCC....
....CCC..CCC....
....bLL..LLb....
""", WEAR + "R:red", y=1)

outfit("job_enchanter", """
................
................
................
................
................
.....iggigg.....
................
................
................
.E..CCC..CCC..E.
EE.CCCCbbCCCC.EE
...CCECCCCECC...
...DCCCCECCCD...
...DCECCCCCCD...
....CCCECCEC....
....CCCCCCCC....
...CECCCECCCC...
...CCCCCCCCEC...
...bbbbbbbbbb...
""", WEAR + "E:element=4 g:steel=4", y=0)

outfit("job_villager", """
................
................
................
................
................
................
................
................
....CCC..CCC....
...CCCCttCCCC...
...DCCCCCCCCD...
.....CCCCCC.....
.....LLLbLL.....
.....CCCCCC.....
.....DD..DD.....
.....TT..TT.....
.....LL..LL.....
""", WEAR, y=1)


# ---- things held in the hand. "grip" is the pixel that lies in the hand.
SECTION[0] = "held"
HELD = "a:iron=4 b:iron=2 c:iron=1 w:wood W:wood=1 g:gold=3 h:leather=2 B:bone s:stone f:white=3 e:element=4 E:element=3 "


def held(id, rows, grip, size=None):
    rows = rows.strip("\n").split("\n")
    size = size or max(16, len(rows) + 2, max(map(len, rows)) + 2)
    size += size % 4 and 4 - size % 4
    add(id, G(size).rows(1, 1, "\n".join(rows)), HELD, grip=[grip[0] + 1, grip[1] + 1])


held("held_sword", """
......a
.....ab
.....ab
....ab.
....ab.
...ab..
...ab..
.ggab..
..ggg..
..h.g..
.h.....
""", (2, 9))
held("held_dagger", """
....a
...ab
...ab
..ab.
.ggg.
..h..
.h...
""", (2, 5))
held("held_axe", """
...w.aa..
...wabbb.
..wwbbbba
.cwwbbbba
...wcbbba
...w.cba.
...w.....
..w......
..w......
..w......
..w......
.w.......
""", (2, 8))
held("held_spear", """
........a
.......ab
......abb
......bb.
......w..
.....rw..
.....rr..
....w....
....w....
...w.....
...w.....
...w.....
..w......
..w......
.w.......
.w.......
""", (3, 10))
held("held_bow", """
.ww....
..www..
...fww.
...f.w.
...f.ww
...f..w
...f..h
...f..h
...f..w
...f.ww
...f.w.
...fww.
..www..
.ww....
""", (6, 7))
held("held_staff", """
...eE..
..eEEw.
..wEEw.
..wwww.
...ww..
...w...
...w...
...w...
...h...
...h...
...w...
...w...
...w...
...w...
...w...
""", (3, 9))
held("held_club", """
....WWW
...WwwW
..WwwwW
..wwwW.
..wwW..
..wwW..
..ww...
.ww....
.w.....
.h.....
h......
""", (1, 9))
held("held_pickaxe", """
..aaaaa....
.a..bbbbb..
a.....wbbb.
......w..bb
.....w....b
.....w.....
....w......
....w......
...w.......
...w.......
..w........
""", (3, 9))

# ================================================================ items
SECTION[0] = "items"
ITEM = ("a:iron=4 b:iron=3 c:iron=1 A:steel=4 B:steel=3 C:steel=1 w:wood=2 W:wood=3 v:wood=1 g:gold=3 G:gold=2 h:leather=2 H:leather=1 "
        "L:leather l:leather=1 q:bone=4 Q:bone=2 f:flame=4 F:flame=3 e:flame=2 E:flame=1 n:venom=3 N:venom=4 m:venom=1 p:purple=3 P:purple=1 "
        "s:stone S:stone=1 x:#ffffff i:iron I:iron=1 R:red t:red=3 T:red=1 z:white=3 ")


def blade(id, n, light, mid, dark, guard, grip, wide=2, size=16, extra="", also=None):
    """A sword or dagger from the lower left to the upper right."""
    g = G(size)
    x, y = 4, size - 5
    if n < 7: x, y = 5, size - 6
    g.px(x - 3, y + 3, guard).line(x - 2, y + 2, x, y, grip)
    for i in range(1, n + 1):
        g.px(x + i, y - i, mid)
        if i < n: g.px(x + i, y - i - 1, light)
        if i < n and wide > 1: g.px(x + i + 1, y - i, dark)
        if i < n - 1 and wide > 2: g.px(x + i, y - i - 2, light).px(x + i + 2, y - i, dark)
    g.px(x + n, y - n, light)
    for i in (-2, -1, 1, 2): g.px(x + 1 + i, y - 1 + i, guard)
    g.px(x + 1, y - 1, guard)
    if also: also(g)
    add(id, g, ITEM + extra)


blade("item_iron_dagger", 5, "a", "b", "c", "c", "h")
blade("item_steel_dagger", 6, "A", "B", "C", "g", "H")
blade("item_iron_sword", 9, "a", "b", "c", "c", "h")
blade("item_steel_sword", 9, "A", "B", "C", "g", "H", wide=3)
blade("item_flame_blade", 9, "f", "F", "e", "G", "H", wide=2, also=lambda g: g.dots("e", (8, 3), (6, 5), (12, 6), (10, 9)).dots("F", (10, 1), (14, 4)).dots("E", (5, 7), (8, 10), (7, 2)))
blade("item_soul_reaver", 9, "p", "P", "k", "p", "k", wide=3, extra="k:#0e0a16 ", also=lambda g: g.dots("r", (6, 9), (8, 7), (10, 5), (5, 10)).dots("p", (2, 7), (1, 8), (8, 14)))
blade("item_kingsbane", 9, "x", "g", "G", "t", "T", wide=3, also=lambda g: g.dots("g", (2, 7), (3, 6), (8, 12), (9, 13)).dots("t", (1, 14), (5, 10)))
blade("item_weapon", 8, "b", "b", "c", "h", "l")

add("item_stone_club", """
.......sss..
......sssss.
......sssss.
.....Wsssss.
.....wwsss..
....Wwv.....
...Wwv......
..Wwv.......
..hv........
.hl.........
hl..........
""", ITEM)
add("item_bone_spear", """
.........qqq
........qqqq
........qqQq
.......tqQq.
.......ttt..
......ww....
.....ww.....
....ww......
...ww.......
..ww........
.ww.........
ww..........
""", ITEM)
add("item_venom_fang", """
..........q.
........nqq.
.......nqqQ.
......nqqQ..
.....nqqqQ..
....nqqqQ...
...gqqqQ..N.
...ggqQ.....
..hhgg...N..
.hl..g......
hl..........
""", ITEM)
add("item_dragonfang", """
...........qq
.........qqqQ
........qqqQ.
.......qqqQ..
......qqqqQ..
.....qqqqQ...
....qqqqQ....
.t.qqqqQ.....
.gtqqqQ......
..ggqQ.......
..Hgg........
.hH.gt.......
hH...........
""", ITEM)
add("item_short_bow", """
wWWWWw.....
z....WWw...
.z.....Ww..
..z.....Ww.
...z.....W.
....z....hh
.....z...hh
......z..WW
.......z.Ww
........zW.
.........W.
.........w.
""", ITEM)
add("item_long_bow", """
wWWWw.........
z...WWW.......
.z....WWw.....
..z.....Ww....
...z.....Ww...
....z.....W...
.....z....gh..
......z...hg..
.......z...WW.
........z..wW.
.........z..W.
..........z.W.
...........zW.
............w.
""", ITEM)
add("item_oak_staff", """
........wWW.
.......wW.WW
.......W...W
.......Ww.wW
........WWW.
.......Wwv..
......Wwv...
.....Wwv....
....Wwv.....
...hhv......
..hhv.......
.Wwv........
.wv.........
""", ITEM)
add("item_ember_staff", """
.........F..
.......e.fF.
......v.fxfe
......vFfffF
......vveFe.
.......vvv..
......gvv...
.....vvg....
....vv......
...vv.......
..gv........
.vvg........
.v..........
""", ITEM)
add("item_iron_axe", """
.....bb.....
....abbbb.ww
...abbbbbww.
...abbbbww..
...abbbwwbb.
....abww.bb.
.....ww..c..
....ww......
...ww.......
..hh........
.hh.........
hh..........
""", ITEM)

VEST = """
..VV....VV..
.VVVV..VVVV.
VVVVVVVVVVVV
.VVVVVVVVVV.
..VVVVVVVV..
..VVVVVVVV..
..VVVVVVVV..
..VVVVVVVV..
..VVVVVVVV..
..VVVVVVVV..
"""
SHIRT = """
...VV..VV...
.VVVVVVVVVV.
VVVVVVVVVVVV
VVVVVVVVVVVV
VVVVVVVVVVVV
VV.VVVVVV.VV
...VVVVVV...
...VVVVVV...
...VVVVVV...
...VVVVVV...
..VVVVVVVV..
"""
ROBE = """
....VVVV....
..VVVVVVVV..
.VVVVVVVVVV.
VVVVVVVVVVVV
VVV.VVVV.VVV
VV..VVVV..VV
VV..VVVV..VV
...VVVVVV...
...VVVVVV...
..VVVVVVVV..
..VVVVVVVV..
.VVVVVVVVVV.
.VVVVVVVVVV.
"""
CLOAK = """
.....VVV....
...VVVVVVV..
...VVkkkVV..
...VVkkkVV..
...VVVkVVV..
..VVVVVVVVV.
..VVVVVVVVV.
.VVVVVVVVVVV
.VVVVVVVVVVV
.VVVVVVVVVVV
VVVVVVVVVVVV
VVVVVVVVVVVV
V.VV.VVV.VV.
"""


def armor(id, form, mat, detail=None):
    g = fit(form)
    if detail: detail(g)
    add(id, g, ITEM + "V:" + mat + " ")


def pattern(c, test): return lambda g: g.swap("V", c, test)


def all_of(*fs):
    def run(g):
        for f in fs: f(g)
    return run


armor("item_rat_leather", VEST, "tan", all_of(pattern("l", lambda x, y: (x == 7 and y > 4) or y == 9), lambda g: g.dots("z", (6, 5), (8, 7), (6, 11), (4, 9), (10, 9))))
armor("item_leather_vest", VEST, "leather", all_of(pattern("H", lambda x, y: x in (7,) and y > 4), lambda g: g.dots("g", (8, 6), (8, 8), (8, 10)).line(4, 11, 11, 11, "H").px(7, 11, "g")))
armor("item_chain_shirt", SHIRT, "iron", pattern("c", lambda x, y: (x + y) % 2 == 0 and y > 3))
armor("item_shadow_cloak", CLOAK, "dark", lambda g: g.dots("p", (6, 5), (8, 5)).dots("g", (7, 7)))
armor("item_scale_mail", SHIRT, "red", all_of(pattern("T", lambda x, y: y % 2 == 0 and (x + y // 2 * 2 // 2) % 2 == 0), lambda g: g.line(5, 11, 10, 11, "g")))
armor("item_chitin_armor", VEST, "red-1", all_of(lambda g: g.line(4, 7, 11, 7, "k").line(4, 10, 11, 10, "k").line(7, 4, 7, 12, "k"), lambda g: g.dots("q", (1, 3), (14, 3)).dots("t", (4, 5), (5, 5), (9, 5), (4, 8), (9, 8))))
armor("item_plate_armor", SHIRT, "steel", all_of(lambda g: g.line(7, 4, 7, 8, "C").line(5, 9, 10, 9, "g").line(5, 11, 10, 11, "C").line(3, 4, 3, 6, "C").line(12, 4, 12, 6, "C"), lambda g: g.dots("g", (2, 6), (13, 6), (7, 3), (8, 3))))
armor("item_cloth_robe", ROBE, "linen", lambda g: g.line(6, 8, 9, 8, "h").dots("h", (8, 9), (8, 10)))
armor("item_mage_robe", ROBE, "blue", lambda g: g.line(7, 3, 7, 14, "g").line(3, 14, 12, 14, "g").line(6, 8, 9, 8, "g").dots("x", (5, 11), (10, 12), (4, 5), (11, 4)))
armor("item_slime_cloak", CLOAK, "blue+1", lambda g: g.dots("x", (4, 8), (5, 7), (3, 11)).dots("B", (7, 10), (10, 12), (9, 9)).dots("V", (2, 15), (6, 15)))
armor("item_dragonscale_mail", SHIRT, "green", all_of(pattern("m", lambda x, y: y % 2 == 1 and (x + y) % 4 == 2), lambda g: g.line(5, 11, 10, 11, "g").dots("q", (1, 3), (2, 2), (14, 3), (13, 2)).dots("g", (7, 5), (8, 5), (7, 6), (8, 6)).px(7, 5, "f")))
armor("item_armor", VEST, "stone")

add("item_lucky_coin", """
...GGGG...
..GggggG..
.GgxxggGG.
GgxgGGggGv
GgggGgggGv
GgggGGggGv
GggggGggGv
.GgGGGgGv.
..GggggGv.
...GGGvv..
""", ITEM + "v:gold=1")
add("item_pathfinder_charm", """
...hhhhh....
..h.....h...
..h.....h...
...h...h....
....hGh.....
...GGGGG....
..GzztzzG...
.GzzztzzzG..
.GzzzTzzzG..
.GzzzBzzzG..
..GzzBzzG...
...GGGGG....
""", ITEM)
add("item_mana_ring", """
....AAAA....
...AxBBBC...
...ABBBBC...
....BBBC....
...gGGGGg...
..gg....Gg..
.gg......Gg.
.gg......Gg.
.Gg......GG.
..Gg....gG..
...GGggGG...
.....GG.....
""", ITEM + "A:ice=4 B:ice=2 C:ice=1")
add("item_heart_amulet", """
.g........g.
.g........g.
..g......g..
...gg..gg...
.....gg.....
..ttt..ttR..
.txxttttttR.
.txttttttRR.
.tttttttRRR.
..tttttRRR..
...tttRRR...
....tRRT....
.....RT.....
""", ITEM + "R:red=2")
add("item_sage_eye", """
.....gg.....
...ggGGgg...
..gzzzzzzg..
.gzzBBBBzzg.
gzzBBkkBBzzg
gzzBkkxkBzzg
gzzBBkkBBzzg
.gzzBBBBzzg.
..gzzzzzzg..
...ggGGgg...
....g..g....
.....tt.....
.....tR.....
""", ITEM + "B:purple=2")
add("item_trinket", """
...ggggg....
..g.....g...
..g.....g...
...g...g....
....ggg.....
...sssss....
..ssssssS...
..sssssSS...
...sssSS....
....SSS.....
""", ITEM)
add("item_potion", """
....hhhh....
....HHHH....
....zccz....
....z..z....
...zz..zz...
..z......z..
.zttttttttz.
.ztxtttttRz.
.zxxttttRRz.
.zttttttRRz.
..zttttRRz..
...zzzzzz...
""", ITEM + "R:red=2")

SECTION[0] = "materials"
add("mat_rat_hide", """
.LL......LL.
.LLL.LL.LLL.
..LLLLLLLL..
..LLLLLLLL..
...LLddLL...
...LLddLL...
..LLLddLLL..
.LLLLLLLLLL.
.LLLLLLLLLL.
.LL.LLLL.LL.
.....LL.....
.....L......
""", ITEM + "L:tan d:tan=1")
add("mat_bone", """
.......qq...
.......qqqq.
.......qqqqq
......qqqqq.
.....qqq.q..
....qqQ.....
.q.qqQ......
qqqqQ.......
qqqqq.......
.qqqQ.......
...Q........
""", ITEM + "q:bone")
add("mat_slime_gel", """
.....SS.....
....SSSS....
...SSSSSS...
..SxSSSSSS..
.SxxSSSSSSS.
.SxSSSSSSSS.
SSSSSSSSSASS
SSSSSSSSAASS
.SSSSSSSSSS.
..ss..ss....
""", ITEM + "S:blue A:blue=4 s:blue=1@0.7~")
add("mat_chitin", """
....RRRR....
..RRRRRRRR..
.RRtRRRRRRR.
.RtRRRRRRRR.
TTTTTTTTTTTT
RRtRRRRRRRRR
RRRRRRRRRRRR
.TTTTTTTTTT.
.RRtRRRRRRR.
..RRRRRRRR..
....RRRR....
""", ITEM)
add("mat_iron_ore", """
....sss.....
..sssssss...
.sssbbssss..
.ssbaessses.
sssebssssssS
ssssssebssSS
sessssbabsSS
sssebsssssSS
.sssessssSS.
..sssssSSS..
""", ITEM + "e:#c87848")
g = G(16)
crystal(g, 4.5, 13, 7, 1.7, -1.6)
crystal(g, 11.5, 13, 8, 1.8, 1.8)
crystal(g, 8, 14, 12, 2.2, 0)
add("mat_mana_crystal", g, "A:ice=3 B:ice=1 C:ice=4")
add("mat_grave_dust", """
.....x......
...x....z...
......S.....
.....SSS.x..
....SSSSS...
...SSSSSSS..
..SSSSSSSSS.
.SSSSqSSSSSS
SSSSSSSSqSSS
""", ITEM + "S:stone+1 x:white=3@0.6~ z:white=2@0.6~")
add("mat_venom_gland", """
...m.........
...mm..m.....
....mmmm.....
...NNNNN.....
..NxNNNNN....
.NxNNNNNNN...
.NNNNnNNNN...
.NNNNNNnNN...
..NNnNNNN....
...NNNNN.....
.....N....N..
......N......
""", ITEM + "N:venom m:gore")
add("mat_goblin_ear", """
.........GG
......GGGG.
...GGGGGG..
.GGGgggGG..
GGGgggGG...
GGgggGG....
GGGgGG.....
.tGGG......
.Rtt.......
""", ITEM + "G:green+1 g:green=1")
add("mat_ogre_tusk", """
.........q.
........qq.
.......qqq.
......qqqQ.
.....qqqqQ.
....qqqqQ..
..tqqqqQ...
.RtqqqQ....
.RRtqQ.....
..RRt......
""", ITEM + "q:bone")

add("mat_dragon_scale", """
......VV......
....VVVVVV....
...VVvVVVVV...
..VVvVVVVVVV..
..VvVVVVVVVV..
..VVVVVVVVVV..
..VVVVVccVVV..
...VVVVccVV...
...VVVVcVVV...
....VVVcVV....
.....VVVV.....
......VV......
""", "V:scale v:scale=4 c:scale=1")
add("mat_dragon_heart", """
.....TT..RR...
.....TT.RR....
...tttTTtttR..
..tttttttttRR.
.ttFttttttRRR.
.tFffttftRRRR.
.ttfffFfttRRR.
.tttfFftRRRR..
..ttttfRRRR...
...tttRRRR....
....tRRRR.....
.....RRT......
......T.......
""", ITEM + "R:red=2 ")
g = G(16)
g.ell(7.5, 8, 7, 7.4, "0")
g.poly([(9.6, 0.6), (13.4, 7), (8, 15.6), (6, 12), (3, 9)], "B").poly([(9.6, 0.6), (3, 9), (6, 12), (8.6, 8)], "A").poly([(9.6, 3), (6, 8.6), (8, 9.4)], "x").path("C", (10, 2), (8, 8), (8, 14))
g.dots("C", (2, 3), (13, 12), (1, 12), (13, 2)).dots("A", (3, 14))
SECTION[0] = "items"
add("item_core_shard", g, "A:element=3 B:element=1 C:element=4 x:#ffffff 0:element=3@0.22~")
SECTION[0] = "materials"

# ================================================================ dungeon
SECTION[0] = "dungeon"
DUN = "W:wood w:wood=1 i:iron I:iron=1 g:gold=3 G:gold=2 x:#ffffff s:stone S:stone=1 z:stone=4 k:#0c0a12 "
add("chest_closed", """
..WWWWWWWWWW..
.WWWWWWWWWWWW.
.iWWWWWWWWWWi.
.iWWWWWWWWWWi.
iiiiiiggiiiiii
.wwwwwgkwwwww.
.iVVVVggVVVVi.
.iVVVVVVVVVVi.
.iVVVVVVVVVVi.
.iiiiiiiiiiii.
""", DUN + "V:wood-1")
add("chest_open", """
..wwwwwwwwww..
.iwkkkkkkkkwi.
.iwkkkkkkkkwi.
.iwwwwwwwwwwi.
.ikkkkkkkkkki.
.kkgkkkkGkkkk.
iiiiiiIIiiiiii
.iVVVVVVVVVVi.
.iVVVVVVVVVVi.
.iVVVVVVVVVVi.
.iiiiiiiiiiii.
""", DUN + "V:wood-1")

g = G(24)
g.rect(2, 2, 20, 20, "s").rect(4, 4, 16, 17, "k")
for i in range(5): g.rect(4, 17 - i * 3, 16, 2, "abcde"[i]).rect(4, 19 - i * 3, 16, 1, "k")
g.rect(4, 4, 2, 17, "S").rect(18, 4, 2, 17, "S")
for y in range(3, 22, 5): g.dots("S", (2, y), (3, y), (20, y), (21, y))
for x in range(5, 20, 5): g.dots("S", (x, 2), (x, 3), (x, 21))
add("stairs_down", g, DUN + "a:stone=4 b:stone=3 c:stone=2 d:stone=1 e:stone=0")
g = G(24)
g.rect(2, 1, 20, 6, "u")
for i in range(5): g.rect(2 + (4 - i) // 2, 19 - i * 4, 20 - (4 - i) // 2 * 2, 2, "abcde"[i]).rect(2 + (4 - i) // 2, 21 - i * 4 if i else 21, 20 - (4 - i) // 2 * 2, 2 if i else 1, "S")
g.rect(1, 1, 2, 21, "s").rect(21, 1, 2, 21, "s").rect(6, 1, 12, 3, "x")
add("stairs_up", g, DUN + "a:stone=2 b:stone=2 c:stone=3 d:stone=3 e:stone=4 u:steel=2 x:#e8f4ff")

g = G(32)
for r, c in ((15.4, "1"), (12.6, "2")): g.ell(15.5, 15.5, r, r, c)
g.poly([(8, 25), (5, 28), (27, 28), (24, 25), (20, 23), (11, 23)], "s")
g.poly([(15.5, 2), (23.5, 13), (15.5, 26), (7.5, 13)], "B")
g.poly([(15.5, 2), (7.5, 13), (15.5, 26), (15.5, 13)], "A")
g.poly([(15.5, 2), (19.5, 13), (15.5, 17), (11.5, 13)], "C").poly([(15.5, 6), (17.5, 12), (15.5, 15), (13.5, 12)], "x")
g.line(8, 13, 23, 13, "D").line(15, 17, 15, 25, "D")
for x, y in ((3, 9), (27, 8), (4, 20), (28, 19)): g.rows(x - 1, y - 1, ".C.\nCBC\n.B.\n.B.")
add("dungeon_core", g, DUN + "1:element=3@0.12~ 2:element=3@0.2~ A:element=3 B:element=1 C:element=4 D:element=4 x:#ffffff")

g = G(32)                                                   # nothing is left but a stump, splinters and a last glimmer
g.poly([(8, 25), (5, 28), (27, 28), (24, 25), (20, 23), (11, 23)], "s")
g.poly([(7.5, 15), (10, 12.6), (12, 16), (14, 13), (16, 18), (19, 15), (21, 18), (22.6, 15), (15.5, 26)], "B").poly([(7.5, 15), (10, 12.6), (12, 16), (14, 13), (15.5, 18), (15.5, 26)], "A")
for pts in (((3, 20), (6, 16), (7, 21)), ((24, 21), (27, 13), (29, 20)), ((4, 10), (7, 6), (7.4, 10.6)), ((18, 9), (22, 3), (22.6, 9)), ((26, 8), (28.4, 5.6), (28.6, 9.4)), ((12, 7), (13, 3), (14.6, 7.4)), ((9, 29), (12, 26.4), (13.4, 29.6)), ((20, 30), (22, 26.6), (24.4, 29.8))): g.poly(pts, "A").line(round(pts[1][0]), round(pts[1][1]) + 1, round(pts[2][0]), round(pts[2][1]) - 1, "B")
g.path("k", (13, 16), (14, 20), (13, 23)).path("k", (18, 18), (17, 21), (18, 23)).ell(15.5, 20.6, 3.4, 3.4, "1", only="AB").dots("E", (15, 20), (16, 20), (15, 21), (16, 21), (15, 19), (16, 22)).dots("e", (14, 20), (17, 21), (14, 22), (17, 19), (20, 12), (10, 9))
add("dungeon_core_broken", g, DUN + "A:dark+1 B:dark-1 1:element=0 E:element=4 e:element=2")

CORE = [("8a8894", 5), ("6ec48c", 6), ("58a8e8", 8), ("a878f0", 9), ("f0a040", 10), ("f8e078", 12)]
for i, (c, size) in enumerate(CORE):
    g = G(16)
    m, r = 7.5, size / 2
    if i >= 2: g.ell(m, m, r + 1.9, r + 1.9, "0")
    pts = [(m + (r + .3) * math.cos(a) * (1 if j % 2 == 0 or i < 3 else .8), m + (r + .3) * math.sin(a) * (1 if j % 2 == 0 or i < 3 else .8))
           for j, a in ((j, math.tau * j / (4 + 2 * min(i, 2)) - math.pi / 2) for j in range(4 + 2 * min(i, 2)))]
    if i < 2: g.ell(m, m, r, r, "B")
    else: g.poly(pts, "B")
    if i < 2: g.ell(m - .6, m - .8, r * .6, r * .6, "A").dots("C", (6, 6), (7, 6), (6, 7))
    else:                                                    # facets: lit left side, bright table in the middle
        for y in range(16):
            for x in range(16):
                if g.a[y][x] == "B" and x + y * .6 < m * 1.6 + .3: g.a[y][x] = "A"
        g.poly([(m + (px - m) * .5, m + (py - m) * .5) for px, py in pts], "C")
    if i >= 3: g.dots("x", (7, 6), (6, 7), (7, 7))
    if i == 4: g.dots("C", (7, 1), (13, 7), (2, 8), (8, 14))
    if i == 5: g.rows(3, 0, "g...gg...g\ngg.gggg.gg").dots("C", (0, 7), (15, 7), (1, 3), (14, 3), (1, 12), (14, 12)).dots("x", (8, 6), (7, 7))
    lo = [v * .55 for v in rgb(c)]
    hi = [v + (255 - v) * .6 for v in rgb(c)]
    hexa = lambda v: "#%02x%02x%02x" % tuple(int(k) for k in v)
    add(f"core_{i + 1}", g, f"A:#{c} B:{hexa(lo)} C:{hexa(hi)} x:#ffffff 0:#{c}@0.22~ g:gold=3")

g = G(16)
g.ell(7.5, 8.5, 7, 5.6, "s").ell(7.5, 9.2, 5.1, 3.9, "k").rows(1, 4, "..ss..\n.ssS..").dots("z", (4, 4), (10, 3), (2, 7), (12, 5))
add("burrow", g, "s:earth z:earth=4 S:earth=1 k:#08060c")
g = G(24)
for r, c in ((11.4, "1"),): g.ell(11.5, 11.5, r, r, c)
g.ell(11.5, 12, 6.8, 9.6, "A")
for y in range(24):
    for x in range(24):
        if g.a[y][x] == "A":
            t = (y + round(.12 * (x - 11.5) ** 2 * .6)) % 5
            if t == 0: g.a[y][x] = "d"
            elif (x * 2 - y) % 9 == 0: g.a[y][x] = "l"
g.ell(11.5, 12, 2, 3.4, "E").ell(11.5, 11.6, 1, 1.8, "x").path("l", (8, 3), (4, 0)).path("l", (15, 3), (19, 0)).path("l", (7, 19), (3, 22)).path("l", (16, 19), (20, 22))
add("cocoon", g, "1:element=3@0.16~ A:linen+1 d:linen=2 l:white=4 E:element=3 x:#ffffff")

DEADC = "G:gore g:gore=3 h:gore=1 q:bone=3 Q:bone=2 o:#17131f p:gore=0@0.75~ "
add("corpse_small", """
......QqQ.....
..GGGGqGqGG...
.GGhGGGqGqGGG.
tGGGhGGGGGGoGG
.t.GGGGGGGGGG.
pppGp.pGppppp.
..pppppppppp..
""", DEADC + "t:pink=1")
add("corpse_medium", """
.....pppppp......
..pGGGGqGqGGpp...
.pGGhGqGqGqGGGG..
QGGGhGqGqGqGGoGGp
.GGGGGGGGGGhGGGGp
qGGppGGGhGGGGhGpp
.ppGGGpppGGGpppp.
...pqqppppQqppp..
.....ppppppp.....
""", DEADC)
add("corpse_large", """
.........qq..q........
......qq.qq.qq.qq.....
....GGqGGqGGqGGqGG....
..GGGGqGGqGGqGGqGGGG..
.GGGhGqGhqGGqGGqGGGGG.
GGGGhGGGGGGGGGGGGhoGGG
GGGGhGGGhhGGGGGGhGGGGG
GGGGGGGGGhGGGGGGhGGGwG
.GGGGhGGGGGGGGGGGwGw..
.pGGGhGGGpppGGGGppppp.
ppGGGGpppppppGGGGppppp
..QqQqpppppppqQqQppp..
....pppppppppppppp....
""", DEADC)
add("corpse_bones", """
......qqqq.....
.....qqqqqq....
..q..qkqkqq..q.
.qqQ.qqqqq..qqq
...qQ.qkq.qQ...
....qQ...qQ....
..QqqqQqqqqqQ..
....qQ...Qq....
.qqQ..QqQ..Qqq.
..q..q...q...q.
""", DEADC + "q:bone+1 k:#17131f")
g = G(20)
g.ell(9.5, 12, 8.6, 4.6, "S").ell(8, 9.6, 4.2, 3, "S").ell(9, 12, 3, 1.8, "N").dots("h", (5, 10), (6, 9), (5, 11), (13, 11)).dots("S", (1, 7), (17, 7), (16, 17), (3, 17), (4, 17)).dots("b", (12, 12), (13, 13), (4, 13))
add("corpse_slime", g, "S:slime@0.85 N:slime=0 h:#ffffff@0.7 b:slime=4")

g = G(16)
g.rect(1, 1, 14, 14, "s").rect(3, 3, 11, 11, "k").dots("S", (1, 5), (2, 5), (1, 10), (2, 10), (6, 1), (6, 2), (11, 1), (5, 14), (10, 14), (14, 4), (14, 9))
for x in (5, 8, 11):
    for y in (6, 10, 13): g.px(x, y, "b").px(x, y - 1, "b").px(x, y - 2, "a")
add("trap_spike_pit", g, "s:stone S:stone=1 k:#0a0810 a:iron=4 b:iron=2")
add("trap_snare", """
......rrrr....
...rrr....rr..
..r.........r.
.r..........r.
.r..........R.
.R.........R..
..RR.....RR...
....RRRRR.....
........R.....
.........RR...
...........ww.
...........wW.
...........w..
""", "r:tan=3 R:tan=2 w:wood=3 W:wood=1")
g = G(16)
g.rect(2, 2, 12, 12, "s").rect(4, 4, 8, 8, "S")
for x, y in ((5, 5), (9, 5), (5, 9), (9, 9)): g.rect(x, y, 2, 2, "k").px(x, y, "n")
g.rows(7, 6, "..N\n.n.").dots("n", (7, 7), (8, 8), (7, 8), (8, 7)).dots("N", (7, 7))
add("trap_poison_darts", g, "s:stone S:stone=1 k:#0a0810 n:venom=3 N:venom=4")
add("trap_fire_rune", """
.....eeee.....
...eeGGGGee...
..eGG.ff.GGe..
.eG...ff...Ge.
.eG..fxxf..Ge.
eG..fx..xf..Ge
eG.fx.ff.xf.Ge
eG.f..xx..f.Ge
eG.ffffffff.Ge
.eG...ff...Ge.
.eG..f..f..Ge.
..eGG....GGe..
...eeGGGGee...
.....eeee.....
""", "e:flame=1~ G:flame=2~ f:flame=3~ x:flame=4~")

# ---- town signs
SECTION[0] = "town"


def sign(id, art, leg=""):
    g = G(16)
    g.rows(0, 0, """
................
.WWWWWWWWWWWWWW.
...i........i...
.BBBBBBBBBBBBBB.
.B............B.
.B............B.
.B............B.
.B............B.
.B............B.
.B............B.
.B............B.
.B............B.
.B............B.
.BBBBBBBBBBBBBB.
""")
    g.rect(2, 4, 12, 9, "P").rows(3, 4, art)
    add(id, g, "W:wood=1 B:wood i:iron=2 P:tan=1 b:iron=4 c:iron=2 g:gold=3 G:gold=2 h:leather=3 z:white=4 Z:white=2 d:#241a22 " + leg)


sign("sign_guild", """
bb......bb
.bb....bb.
..bb..bb..
...bbbb...
....bb....
g..bbbb..g
.ggb..bgg.
.hg....gh.
h.g....g.h
""")
sign("sign_smithy", """
..........
.bbbbbb...
.bbbbbbbb.
bbbbbbbb..
..ccccc...
...ccc....
...ccc....
.ccccccc..
""")
sign("sign_inn", """
.zzzzzz...
zzzzzzzz..
.ggggggZZ.
.gGgGgg.Z.
.gGgGgg.Z.
.gGgGgg.Z.
.gGgGggZZ.
.GGGGGG...
""")
sign("sign_market", """
...hh.....
....hh....
...gggg...
..gggggg..
.ggGddGgg.
.ggGggggg.
.gggGdGgg.
.ggGddggg.
..gggggg..
""", "h:red=3 ")
sign("sign_temple", """
....zz....
.z..zz..z.
..z.zz.z..
...gggg...
zzzgggGzzz
...ggGG...
..z.zz.z..
.z..zz..z.
....zz....
""")
sign("sign_enchanter", """
....p.....
....p...x.
...pxp....
ppppxpppp.
..ppxppQ..
...pppQ...
..ppQpQQ..
..pQ..QQ..
.x.....Q..
""", "p:purple=4 Q:purple=2 x:#ffffff ")

# ---- status icons
SECTION[0] = "icons"


def icon(id, art, leg):
    g = G(12)
    rows = [r for r in art.strip("\n").split("\n")]
    g.rows((12 - max(map(len, rows))) // 2, (12 - len(rows)) // 2, art)
    add(id, g, leg)


icon("icon_flee", "..yyy..\n..yyy..\n..yyy..\n..yyy..\n...y...\n.......\n..yyy..\n..yyy..", "y:#ffe25a")
icon("icon_fight", "a......a\naa....aa\n.aa..aa.\n..aaaa..\n...aa...\ng.aaaa.g\n.gg..gg.\ngg....gg", "a:iron=4 g:red=3")
icon("icon_love", ".rr..rr.\nrxxrrrrr\nrxrrrrrR\nrrrrrrrR\n.rrrrrR.\n..rrrR..\n...rR...", "r:#f0607c R:#b83458 x:#ffd8e0")
icon("icon_sleep", "zzzzz...\n...zz...\n..zz....\n.zz.....\nzzzzz...\n.....zzz\n......z.\n.....zzz", "z:#b8d4ff")
icon("icon_dig", "..aaaa..\n.a..bbb.\n.....wbb\n....w..b\n...w...b\n..w.....\n.w......\nw.......", "a:iron=4 b:iron=3 w:wood=4")
icon("icon_poison", "...g....\n...gg...\n..gGgg..\n.gGgggg.\n.gGggdg.\n.gggddg.\n..gggg..", "g:#8ede3c G:#e4ffa0 d:#4c9420")
icon("icon_snare", "..rrrr..\n.r....r.\nr......r\nr......r\n.r....r.\n..rrrr..\n....r...\n.....rr.", "r:#ecc488")
icon("icon_carry", "...hh...\n..h..h..\n.LLLLLL.\nLLLLLLLL\nLLLggLLL\nLLLLLLLL\n.LLLLLL.", "h:leather=3 L:leather+1 g:gold=4")
icon("icon_heal", "..xggg..\n..ggGG..\nxggggggg\ngggggggG\ngggggGGG\n..gggG..\n..gGGG..", "g:#66e08c G:#34a860 x:#e0ffe8")
icon("icon_loot", "..gggg..\n.gxxggG.\ngxgGGggG\ngxgGgggG\ngggGGggG\ngggggggG\n.gggGGG.\n..GGGG..", "g:gold=3 G:gold=2 x:gold=4")

# ---- mana decoration: thin overlays without outlines
SECTION[0] = "mana"


def mana(id, a, b, leg):
    for i, art in enumerate((a, b)): add(f"{id}_{i}", G(16).rows(0, 0, art), leg, outline=None)


mana("mana_fire", """
................
............b...
...b............
...a............
..aba...........
..bcb......b....
.dbcbd....aba...
..ddd.....bcb...
.........dbcbd..
..........ddd...
....b...........
...bcb..........
..dbcbd.....b...
...ddd..........
""", """
................
....b...........
.........a......
........aba.....
..b.....bcb.....
.bcb...dbccbd...
.dcbd...dddd....
..dd............
.............b..
.....b......bcb.
....aba....dbcbd
....bcb.....ddd.
...dbcbd........
....ddd...b.....
""", "a:flame=1@0.8~ b:flame=2@0.9~ c:flame=4~ d:flame=1@0.35~")
mana("mana_water", """
................
....aaaa........
..aabbbbaa......
.abbcbbbbba.....
.abbbbbbccba....
..aabbbbbaa.....
....aaaaa.......
................
..........aaa...
.........abcba..
...aa.....aaa...
..abca..........
...aa...........
""", """
................
.......aaaa.....
......abccba....
.......aaaa.....
..aa............
.abca....aaaaa..
..aa...aabbbbba.
......abbcbbbbba
......abbbbbccba
.......aabbbbaa.
.........aaaa...
...aaa..........
..abcba.........
...aaa..........
""", "a:blue=1@0.7~ b:blue=2@0.75~ c:blue=4@0.95~")
mana("mana_earth", """
................
...ab...........
..aabb..........
..aabbc.........
..acbbc....a....
.dddddd...abb...
..........abbc..
.........dddd...
....ab..........
...aabc.........
...abbcc........
..ddddd...ab....
.........abbc...
.........dddd...
""", """
................
..........ab....
...a.....aabb...
..abb....aabbc..
..abbc...acbbc..
.dddd...dddddd..
................
......ab........
.....aabc.......
.....abbcc...a..
....dddddd..abb.
..ab.......dddd.
.abbc...........
.dddd...........
""", "a:gold=4 b:gold=2 c:gold=1 d:#0c0a0c@0.4~")
mana("mana_wind", """
................
.......aaaa.....
......a....a....
...........a....
..bbaaaaaaa.....
................
...........bb...
.aaaaaaaabb..a..
.............a..
............a...
....bbaaaaaa....
................
""", """
................
..bb............
.a..aaaaaabb....
.a..............
..aaaaaaabb.....
................
......bbaaaaaaa.
...............a
....bb.....a...a
.bbaaaaaaa..aaa.
..........a.....
.......a..a.....
........aa......
""", "a:#c8ffe0@0.7~ b:#c8ffe0@0.35~")
mana("mana_light", """
................
...b............
...a............
.bacab.....b....
...a.......a....
...b.....bacab..
...........a....
.......b...b....
................
..b....b........
..a....a........
bacabbacab......
..a....a.....b..
..b....b........
""", """
................
..........b.....
..........a.....
..b.....bacab...
..........a.....
..........b.....
....b...........
....a........b..
..bacab.........
....a......b....
....b......a....
.........bacab..
..b........a....
...........b....
""", "a:#fff2b0@0.9~ b:#fff2b0@0.45~ c:#ffffff~")
mana("mana_dark", """
................
....aaa.........
..aabbba........
.abbccbba.......
..abbcbbba......
...aabbba...a...
.....aaa...aba..
............a...
...a............
..aba...aaaa....
...a..aabbbba...
.....abbccbba...
......aabbaa....
........aa......
""", """
................
..........aaa...
...a....aabbba..
..aba..abbccba..
...a....abbbba..
.........aaaa...
................
...aaaa.........
.aabbbba........
abbccbbba...a...
.abbbcbba..aba..
..aabbaa....a...
....aa..........
""", "a:purple=2@0.45~ b:purple=1@0.8~ c:purple=4~")

# ================================================================ ground
# Full tiles. Everything that differs between the variants keeps away from the edges, or wraps around them in the same
# way in every variant, so that any variant fits beside any other.
SECTION[0] = "ground"
N = 16


def grain(seed, tones, weights):
    """Single pixels in slightly different tones."""
    r = np.random.default_rng(seed)
    pick = r.choice(len(tones), (N, N), p=np.array(weights) / sum(weights))
    return np.array([rgb(t) for t in tones], float)[pick]


def stones(seed, colors, count=5, gap=4.0):
    """Broken rock: areas around random points, light at their upper left edge and dark in the cracks."""
    fixed = [(1, 1), (7.5, 0.5), (0.5, 8), (13.5, 13.8), (5, 14)]   # the same in every variant
    r = np.random.default_rng(seed)
    inner = []
    for _ in range(200):
        if len(inner) == count: break
        p = r.uniform(5, 12, 2)
        if all(math.hypot(p[0] - q[0], p[1] - q[1]) > gap for q in inner): inner.append(tuple(p))
    pts = fixed + inner
    who = np.zeros((N, N), int)
    for y in range(N):
        for x in range(N):
            who[y, x] = min(range(len(pts)), key=lambda i: min((x - pts[i][0] + a) ** 2 + 1.35 * (y - pts[i][1] + b) ** 2 for a in (-16, 0, 16) for b in (-16, 0, 16)))
    c = [np.array(rgb(k), float) for k in colors]                      # crack, shadow, body, body 2, light
    out = np.zeros((N, N, 3))
    for y in range(N):
        for x in range(N):
            me = who[y, x]
            if who[(y + 1) % N, x] != me or who[y, (x + 1) % N] != me: out[y, x] = c[0]
            elif who[(y - 1) % N, x] != me: out[y, x] = c[4]
            elif who[y, (x - 1) % N] != me: out[y, x] = c[3]
            elif who[(y + 2) % N, x] != me: out[y, x] = c[1]
            else: out[y, x] = c[2 if me % 3 else 3]
    return out


def put(arr, x, y, art, colors):
    for j, r in enumerate(art.split("/")):
        for i, ch in enumerate(r):
            if ch != ".": arr[(y + j) % N, (x + i) % N] = rgb(colors[ch])
    return arr


FLOOR = {"l": "#5e545a", "m": "#4c434a", "d": "#2a242b"}
for v in range(3):
    a = grain(10 + v, ["#3d363c", "#413a40", "#39323a", "#463e44"], [6, 5, 2, 1.2])
    if v == 0: put(put(a, 4, 4, "ll./mmd/.dd", FLOOR), 10, 10, "l/d", FLOOR)
    if v == 1: put(put(put(a, 3, 9, ".d...../..dd.../....dd./......d", FLOOR), 10, 4, "lm/dd", FLOOR), 5, 12, "l/d", FLOOR)
    if v == 2: put(put(put(a, 9, 9, ".lm./lmmd/.ddd", FLOOR), 4, 5, "l/d", FLOOR), 11, 3, "m/d", FLOOR)
    add_rgb(f"cave_floor_{v}", a, ground=True)
    add_rgb(f"cave_wall_{v}", stones(20 + v, ["#3a3848", "#4e4c5e", "#585668", "#605e71", "#777488"], 2), ground=True)
    add_rgb(f"cave_rock_{v}", stones(30 + v, ["#14131b", "#191822", "#1b1a25", "#1e1d28", "#232230"], 2), ground=True)
    a = grain(40 + v, ["#453028", "#4b342b", "#3f2b25", "#523a2f"], [6, 5, 2.5, 1.5])
    EARTH = {"l": "#6f5140", "m": "#5b4235", "d": "#2d1e1b"}
    for x, y, art in [[(3, 4, "lm/dd"), (10, 9, ".lm/lmd/.dd"), (6, 12, "l/d")], [(9, 3, "lm./mmd/.dd"), (4, 10, "lm/dd"), (11, 12, "l/d")],
                      [(5, 7, ".dddd./d....d/l....l/.llll."), (11, 3, "l/d")]][v]: put(a, x, y, art, EARTH)
    add_rgb(f"nest_floor_{v}", a, ground=True)


def grass(v):
    a = grain(50 + v, ["#4c6b3c", "#507040", "#476539", "#567744"], [6, 5, 3, 1.5])
    C = {"l": "#86a656", "m": "#6a8c4a", "d": "#36502f", "w": "#efe6cc", "y": "#e8c04c", "r": "#c86a78"}
    tuft = "l.l/mlm/.d."
    for x, y, art in [[(3, 3, tuft), (10, 9, tuft), (6, 12, "l/m")], [(9, 4, tuft), (4, 10, tuft), (12, 12, "l/m"), (3, 4, "l/m")],
                      [(4, 9, tuft), (10, 3, ".w./wyw/.w."), (6, 4, "r/m"), (11, 11, "w/m")]][v]: put(a, x, y, art, C)
    return a


for v in range(3):
    add_rgb(f"grass_{v}", grass(v), ground=True)
    a = grain(60 + v, ["#7d664c", "#836c50", "#755e46", "#8c7558"], [6, 5, 3, 1.5])
    C = {"l": "#aa9676", "m": "#94805f", "d": "#574432"}
    for x, y, art in [[(3, 5, "lm/dd"), (9, 10, "llm/mmd/.dd")], [(10, 4, "lm./mmd/.dd"), (4, 11, "lm/dd"), (6, 5, "l/d")], [(4, 4, ".ll/lmd/.d."), (11, 9, "lm/dd"), (7, 12, "l/d")]][v]: put(a, x, y, art, C)
    add_rgb(f"path_{v}", a, ground=True)

    # Planks: the joints between rows are the same everywhere, the ends of the planks differ.
    a = np.zeros((N, N, 3))
    r = np.random.default_rng(70 + v)
    for row in range(4):
        cols = [rgb(c) for c in (["#8a5e3c", "#83583a", "#8f633f", "#7f5437"][row], "#a0744c", "#583822", "#795034")]
        a[row * 4:row * 4 + 4] = cols[0]
        a[row * 4] = cols[1]
        a[row * 4 + 3] = cols[2]
        for _ in range(3):
            x, n = r.integers(1, 9), r.integers(3, 6)
            a[row * 4 + r.integers(1, 3), x:x + n] = cols[3]
        end = [(5, 11, 3, 9), (10, 4, 12, 6), (3, 8, 13, 10)][v][row]
        a[row * 4:row * 4 + 4, end] = cols[2]
        a[row * 4 + 1, end - 1] = a[row * 4 + 1, end + 1] = rgb("#a67c54")
    add_rgb(f"wood_floor_{v}", a, ground=True)

    a = np.zeros((N, N, 3))
    r = np.random.default_rng(80 + v)
    for y in range(N):
        for x in range(N):
            row, k = y // 4, (x + (y // 4 % 2) * 4) % 8
            brick = ((x + (row % 2) * 4) // 8) % 2 + row * 2
            base = [np.array(rgb(c), float) for c in ("#94877c", "#8b7e76", "#9d9084", "#85796f")][(brick * 5 + (v * 3 if 0 < row < 3 else 0)) % 4]
            a[y, x] = rgb("#5a5054") if y % 4 == 3 or k == 7 else base * (1.2 if y % 4 == 0 else 1.1 if k == 0 else 0.86 if y % 4 == 2 else 1)
    if v == 1: put(a, 5, 5, "m/mm/.m", {"m": "#6f8a52"})
    if v == 2: put(a, 9, 8, ".d/d./.d", {"d": "#5a5054"})
    add_rgb(f"house_wall_{v}", a, ground=True)

    a = grain(90, ["#2f5c86", "#2f5c86"], [1, 1])
    C = {"l": "#7cb4d4", "m": "#4a82ac", "d": "#264c74"}
    for x, y, art in [[(2, 3, ".mmm./m...lm"), (8, 9, ".mllm./m....m"), (3, 13, "ddd"), (10, 5, "ddd")], [(7, 2, ".mlm./m...m"), (2, 8, ".mmm./m...lm"), (9, 12, "mlm"), (3, 5, "dddd")],
                      [(3, 5, ".mllm./m....m"), (9, 10, ".mm./m..m"), (10, 3, "ddd"), (3, 12, "dddd")]][v]: put(a, x, y, art, C)
    add_rgb(f"water_{v}", a, ground=True)

    # Two furrows per tile with plants on their ridges: young, ripe grain, leafy.
    a = np.zeros((N, N, 3))
    for y in range(N): a[y] = rgb(["#6e5039", "#775840", "#775840", "#6e5039", "#5f4533", "#513a2c", "#4a3428", "#5a4030"][y % 8])
    a += np.random.default_rng(95 + v).integers(-4, 5, (N, N, 1))
    C = {"g": "#7f9c4c", "G": "#567238", "y": "#d8b45c", "Y": "#a4823e", "d": "#3c2c22"}
    crop = ["..../..../g.g./.G../.d..", ".y../yyY./.Y../.G../.d..", ".g../ggG./gGG./.G../.d.."][v]
    for row in range(2):
        for x in range(0, 16, 4): put(a, x + row * 2, row * 8 - 2, crop, C)
    add_rgb(f"field_{v}", a, ground=True)

# Trees stand on grass and stay inside their tile.
LEAF = "V:green U:green+1 u:green=1 v:green=4 w:wood W:wood=1 k:#22361f@0.8~ b:white=3 B:white=1 a:red=3 "
for v, art in enumerate(("""
.....VVVV.......
...VVVVVVVV.....
..VVUUUVVVVVV...
.VVUUUUUVVVVVV..
.VUUvUUUVVuVVV..
.VUUUUUVVVVVVVV.
.VVUUUVVuVVVVVV.
.VVVVVVVVVVVuVV.
..VuVVVVuVVVVV..
..VVVVuVVVVVVV..
...uuVVVVVVuu...
.....uuwwuu.....
....kkwwWkkk....
...kkkwwWkkkk...
""", """
.......VV.......
......VVVV......
......VUVV......
.....VUUVVV.....
....VVUVVVV.....
....uVVVVVVu....
.....VUUVVV.....
....VUUVVVVV....
...VVUVVVVVVV...
...uuVVVVVVuu...
....VUUUVVVV....
...VUUVVVVVVV...
..VVVVVVVVVVVV..
..uuuuuwWuuuuu..
....kkkwWkkkk...
""", """
......VVVV......
....VVVVVVVV....
...VUUUVVVVVV...
..VUUvUUVVaVV...
..VUaUUVVVVVVV..
..VVUUVVVuVVVV..
..VVVVVVVVVaVV..
...VuVVaVVVVV...
...VVVVVVVuVV...
....uuVVVuuu....
......ubbu......
.......bB.......
....kkkBbkkk....
...kkkkbBkkkk...
""")):
    layers = render(G(16).rows(0, 1, art), LEAF)
    a, t = grass(v % 2), layers[0][1]
    k = t[..., 3:] / 255
    add_rgb(f"tree_{v}", a * (1 - k) + t[..., :3] * k, ground=True)

# Moss lies over the floor. It never forms straight edges, so it also looks right beside bare floor.
MOSS = "a:#2f4c3a b:#3b5e40 c:#54784a d:#243a30 "
add("moss_1", G(16).rows(0, 1, """
................
...bc...........
..abbc....c.....
...da....abb....
..........d.....
................
.....c..........
....abb.....bc..
.....d.....abb..
............d...
..c.............
.abb....bc......
..d....abbb.....
.......dad......
"""), MOSS, outline=None)
add("moss_2", G(16).rows(0, 0, """
....b.......bb..
..bcbb.....bcbba
.abbbba.....aba.
..abab...c...d..
...dd...bbbb....
b......abbcba..b
ba......abba..ab
a...bc...dd...bb
...bbbb........d
..abbcbba...c...
...abbba...bbb..
.b..dad...abcbba
bbb........abba.
bcba..bb....dd..
.ad..bcbba......
.....abba....b..
"""), MOSS, outline=None)
add("moss_3", G(16).rows(0, 0, """
abbab.abbcbbabbb
bbcbbbabbbbabbcb
abbbabbab.abbbba
.abbab.abbbbabab
bbab.dabbccbba.b
bcbba.abbbbbabbb
bbbabbbabbabbbcb
abbbccbbaabbabba
bbabbbbabb.abbab
bb.abbabbbbbab.b
abbbab.abbccbbbb
bbcbbabbabbbbabb
abbbabbbbabbabcb
bbabbccbbbab.abb
babbabbbabbbabba
bbbab.abbabbcbbb
""").dots(".", (0, 2), (0, 3), (0, 7), (0, 12), (1, 3), (15, 5), (15, 6), (14, 6), (15, 11), (3, 0), (4, 0), (4, 1), (9, 0), (13, 0), (2, 15), (6, 15), (7, 15), (7, 14), (12, 15), (0, 0), (15, 0), (0, 15), (15, 15), (15, 14)), MOSS, outline=None)

# ================================================================ dragons
SECTION[0] = "dragons"
DRAGON = "S:scale B:scale T:scale W:scale-1 w:scale=1 b:scale+1 F:scale=1 f:scale=0 l:tan+1 L:tan h:bone H:bone=2 t:bone=4 k:#17131f y:#ffd84a E:element=4 e:element=3 D:element=2 x:#ffffff q:element=3@0.45~ d:scale=0 0:#17131f m:gore=0 M:gore=2 "


def dragon(g, k=1.0, dx=0, dy=0, wings=True, horns=1, spikes=9, near=((12.5, 14), (8.5, 3), (1, 3), (0, 11), (4.5, 13.5), (8.5, 16.5)), far=((15, 14), (14, 3), (20, -1), (21, 6), (18, 10))):
    """A four-legged dragon looking to the right, made for a canvas of 32 pixels (k makes it larger)."""
    P = lambda *ps: [(dx + x * k, dy + y * k) for x, y in ps]
    R = lambda *ps: [(round(dx + x * k), round(dy + y * k)) for x, y in ps]
    E = lambda x, y, rx, ry, c, **o: g.ell(dx + x * k, dy + y * k, rx * k, ry * k, c, **o)
    if wings:
        g.poly(P(*far), "w").path("F", *R(far[0], far[1], far[2]))
        for tip in far[3:]: g.path("F", *R(far[1], tip))
    g.tube("F", P((13, 22), (13.6, 25), (12.6, 29)), 1.7 * k, 1.1 * k).tube("F", P((20.6, 20), (22.6, 24), (22.4, 28)), 1.6 * k, k)
    g.tube("T", P((9, 20), (4, 22), (1.6, 26), (5, 29.4)), 2.7 * k, .7 * k).poly(P((4, 28), (8.6, 27.4), (7, 31)), "b")
    E(12.6, 19, 6.8, 5, "S"); E(18, 17.6, 4.6, 5.2, "S")
    g.tube("S", P((19, 15), (22.4, 11.4), (22, 7)), 3 * k, 2.2 * k)
    g.tube("l", P((21.6, 20), (23, 16), (24.6, 12)), 1.5 * k, 1.1 * k)                                   # the pale throat and chest
    for i in range(round(6 * k)):
        y = 21 - i * 10 / (6 * k)
        g.path("L", *R((20.6 + (21 - y) * .3, y), (24 + (21 - y) * .25, y)))
    E(9.6, 21.4, 3.8, 4.2, "B")
    g.tube("B", P((9.4, 24), (7.2, 26), (8.4, 29)), 1.9 * k, 1.3 * k).tube("B", P((18, 20), (19.4, 24.6), (18.4, 29)), 2.1 * k, 1.2 * k)
    for fx, fy, c in ((7.4, 29.4, "B"), (17.4, 29.4, "B"), (12, 29, "F"), (21.6, 28.4, "F")):
        x, y = R((fx, fy))[0]
        n = round(4 * k)
        g.rect(x, y, n, round(1.5 * k), c)
        for i in (n - 2, n): g.px(x + i, y + round(1.5 * k) - 1, "t")
    g.poly(P((19.6, 4), (24.4, 2.6), (31, 6.6), (31.2, 9), (25, 10.4), (20, 10)), "S").poly(P((22, 10.4), (30, 10.4), (28.4, 12.6), (22, 12.4)), "B")
    for i in range(spikes):                                 # along the neck and the back
        u = i / max(1, spikes - 1)
        x, y = [(19.4, 6), (19, 9), (17.6, 11.6), (15, 13.6), (12, 14), (9, 15.4), (6, 18), (3.4, 20.2), (1.4, 23)][round(u * 8)]
        g.poly(P((x - .4, y + 1.8), (x - 2, y - 1.4), (x + 1.6, y + .8)), "h")
    for i in range(horns):
        g.tube("h", P((21.4 - i * .6, 3.8 + i * 2), (18.6 - i, 1.8 + i * 1.8), (15.4 - i * 1.4, 1 + i * 2.2)), 1.05 * k, .4 * k)
    x, y = R((25.4, 6))[0]
    g.rows(x - 1, y - 1, "dd..\n.yk.") if k < 1.2 else g.rows(x - 2, y - 1, "ddd..\n.yyk.\n..yy.")
    for i in range(round(3.4 * k)): g.px(*R((25.6 + i * 1.7 / k ** .2, 10.2))[0], "t")
    g.px(*R((30, 6.6))[0], "k")
    if wings:
        g.poly(P(*near), "W")
        for tip in near[2:]: g.path("b", *R(near[1], tip))
        g.tube("b", P(near[0], near[1]), .9 * k, .6 * k).px(*R((near[1][0] + .5, near[1][1] - 1.4))[0], "t")
    return P, R


DEATH_D = "B:bones b:bones=4 K:bones-1 k:#17131f E:soul=4 D:soul=2 v:purple=1 "

# Dog-sized, with a head, feet and eyes it has yet to grow into.
add("wyrmling", """
............h.h.....
...........hhhh.....
...........SSSSS....
...bb.....SSSSSSSS..
..bWWb...SSSyyySSSS.
.bWWWWb..SSSykySSkS.
.bWbWWWb.SSSyyySSSSS
.b.bWbWWbSSSSSSSSSS.
..b..b.WWSSStStStS..
h.......SSSSSBBBB...
hh..h.hSSSSSll......
.TTSSSSSSSSSll......
..TSBBSSSSBBSl......
...SBBBSSSBBBl......
....BB.FF.BBFF......
....BBBFF.BBBFF.....
....tBtFt.tBtFt.....
""".replace("....................", ""), DRAGON)

g = G(28)                                                   # no wings, all weight
g.tube("T", [(8, 17), (3, 19), (0.6, 23)], 3.2, .9)
g.tube("F", [(11, 19), (12, 24)], 2.2, 1.7).tube("F", [(20, 18), (21.6, 23)], 2, 1.6)
g.ell(11, 15.4, 8, 5.8, "S").ell(17.6, 14.6, 5, 5.4, "S").tube("S", [(19, 13), (22, 11.6)], 3.8, 3.2)
g.poly([(19, 7), (23, 6.4), (27.6, 11), (27.4, 14), (21, 15)], "S").poly([(20, 15), (27, 14.6), (26, 17.4), (20, 17.6)], "B").tube("l", [(18, 20), (20, 18.6)], 1.2)
g.ell(7.6, 18, 3.8, 4, "B").rect(5, 20, 5, 5, "B").ell(16.8, 18, 3, 3.6, "B").rect(15, 20, 5, 5, "B")
for x, c in ((5, "B"), (15, "B"), (11, "F"), (20, "F")): g.rect(x, 24, 5, 2, c).dots("t", (x + 3, 25), (x + 5, 25))
for x, y in ((3, 17), (6, 12), (9, 9), (12, 8), (15, 8), (18, 7)): g.rows(x, y, ".h.\nhhh\nhHh") if x > 3 else g.rows(x, y, "h.\nhh")
g.path("w", (5, 14), (8, 13), (12, 13), (16, 12)).path("w", (6, 16), (10, 16), (13, 15)).tube("h", [(20.4, 7), (17.6, 5)], .9, .5)
g.rows(22, 9, "dd.\nyk.").dots("t", (22, 15), (24, 15), (26, 15), (25, 14)).dots("k", (27, 11))
add("drake", g, DRAGON)

g = G(28)
g.poly([(13, 13), (15, 3), (24, 0), (21, 5), (19, 9)], "w").path("F", (13, 12), (15, 3), (24, 0)).path("F", (15, 3), (20, 6))
g.tube("T", [(10, 16), (5, 19), (2, 24), (6, 26.4)], 2, .5).poly([(6, 24), (10, 25), (6, 27.6)], "b")
g.tube("F", [(13, 18), (15.6, 22), (14, 25)], 1.4, .8).rect(14, 25, 4, 1, "F")
g.ell(12.6, 15.6, 4.8, 3.6, "S").tube("S", [(15, 14), (19, 12), (20, 8)], 2.3, 1.5).tube("l", [(15, 17), (19.4, 14.4), (21.4, 11)], .9, .7)
g.poly([(18, 5.6), (22, 4.6), (27.6, 8), (27, 9.4), (19, 10.4)], "S").poly([(21, 10.2), (26, 9.8), (24, 11.6)], "B").tube("h", [(19, 5.4), (15.6, 4)], .8, .4).rows(22, 6, "yk").dots("t", (23, 9), (25, 9), (26, 8))
g.tube("B", [(10.6, 17), (8, 21), (10, 25)], 2, .9).rect(9, 25, 5, 1, "B").dots("t", (12, 25), (14, 25), (18, 25))
g.poly([(12.6, 13), (7, 2), (0, 3), (1, 7), (0, 12), (4, 12), (5, 16), (9, 14.6)], "W").path("b", (7, 2), (0, 3)).path("b", (7, 2), (0, 11)).path("b", (7, 2), (5, 15)).tube("b", [(12.6, 13), (7, 2)], .9, .6).dots("t", (7, 0), (7, 1))
for x, y in ((18, 8), (17, 11), (14, 12)): g.px(x, y, "h").px(x - 1, y - 1, "h")
add("wyvern", g, DRAGON)

DR = DRAGON.replace(":scale", ":dragon")
g = G(32)
P, R = dragon(g, dy=.4, horns=2)
g.dots("E", (29, 12), (30, 12)).dots("e", (31, 13), (30, 14)).dots("q", (31, 15), (29, 15))
add("true_dragon", g, DR)

g = G(32)
g.poly([(15, 15), (18, 3), (30, 0), (26, 5), (27, 8), (21, 9), (21, 13)], "w").path("F", (15, 14), (18, 3), (30, 0)).path("F", (18, 3), (27, 8))
g.tube("T", [(12, 19), (6, 22), (2, 27), (7, 30)], 2.3, .6).poly([(6, 28), (11, 28), (8, 31.6)], "e")
g.tube("F", [(15, 21), (18, 25), (16, 29)], 1.6, .9).rect(16, 29, 5, 1, "F")
g.ell(14.6, 18.6, 5.6, 4.2, "S").tube("S", [(17, 17), (22, 15), (23, 11)], 2.7, 1.8).tube("l", [(17.4, 20.6), (22.6, 17.6), (25, 14)], 1, .8)
g.poly([(21, 8.4), (25, 7), (31.6, 11), (31, 13), (22, 13.6)], "S").poly([(24, 13.4), (30, 13), (27.6, 15.4)], "B").tube("h", [(22, 8), (18, 5.6)], .9, .5).tube("h", [(21.4, 10), (17.4, 8.6)], .8, .4).rows(25, 9, "Ex").dots("t", (26, 12), (28, 12), (30, 12))
g.tube("B", [(12, 20), (9, 24.6), (11.4, 29)], 2.4, 1).rect(10, 29, 6, 1, "B").dots("t", (13, 29), (15, 29), (20, 29))
g.poly([(14.4, 16), (8, 2.4), (0, 1), (2.6, 6), (0, 9), (3, 11), (0.6, 16), (5, 15), (6, 20), (10, 17)], "W").path("b", (8, 2), (0, 1)).path("b", (8, 2), (0, 9)).path("b", (8, 2), (1, 16)).path("b", (8, 2), (6, 19)).tube("b", [(14.4, 16), (8, 2.4)], 1.1, .7)
g.path("E", (3, 4), (5, 7), (3, 8), (5, 12)).path("E", (9, 8), (8, 11), (10, 12), (8, 15)).path("e", (13, 17), (15, 19), (14, 20), (17, 21)).path("E", (21, 3), (22, 5), (24, 5)).dots("E", (1, 20), (2, 22), (1, 23), (3, 24), (26, 19), (27, 21), (26, 22), (28, 24), (12, 1), (13, 3), (12, 4)).dots("q", (0, 19), (25, 18), (11, 0))
add("storm_wyvern", g, DRAGON)

g = G(40)
P, R = dragon(g, 1.25, dy=.3, horns=0, spikes=9, near=((12.5, 14), (8.5, 2.4), (.4, 1.6), (0, 7), (1.6, 11), (4.4, 14.4), (8.5, 17)))
g.dots(".", (4, 6), (5, 6), (4, 7), (7, 12), (3, 13), (4, 13)).path("d", (13, 22), (18, 25)).path("d", (15, 21), (20, 24)).path("M", (30, 5), (33, 9)).path("d", (24, 15), (27, 17))       # torn wings and old scars
g.tube("0", [(26, 5), (21, 3.4), (15, 6)], 1.9, 1).tube("h", [(27.4, 3.8), (22, 1.4), (16, 1.6), (13, 4.4)], 1.2, .5).tube("h", [(26, 7.4), (21, 6.6), (17, 9.4)], 1.1, .5).tube("h", [(27, 11), (23, 12), (21.4, 14.6)], .9, .5)
g.dots("E", (36, 15), (37, 15), (38, 16)).dots("e", (38, 14), (39, 17), (37, 17)).dots("q", (39, 18), (36, 18), (38, 19)).path("h", (28, 16), (28, 18)).path("h", (31, 16), (31, 18)).path("e", (28, 21), (30, 23), (28, 25)).dots("E", (29, 22), (29, 23), (29, 24))
add("elder_dragon", g, DR)

# The last form: seated like a monument, wings open, the ring of its own mana behind it.
g = G(48)
for i in range(16):
    a = i / 16 * math.tau
    x, y = 23.5 + 21 * math.cos(a), 19 + 18 * math.sin(a)
    if i % 2: g.dots("e", (round(x), round(y)), (round(x), round(y) + 1))
    else: crystal(g, x, y + 2.4, 5, 1.3, 0, "e", "D", "E")
g.twin(lambda t: t.poly([(19, 25), (10, 5), (3, -1), (0, 7), (2, 13), (0, 19), (4, 22), (3, 30), (8, 29), (10, 35), (15, 31), (19, 33)], "W")
       .path("b", (10, 5), (3, 0)).path("b", (10, 5), (0, 19)).path("b", (10, 5), (3, 29)).path("b", (10, 5), (10, 34)).path("b", (12, 11), (16, 31)).tube("b", [(19, 25), (10, 5)], 1.5, 1).tube("h", [(10, 4), (10, 1)], .9, .5).path("e", (8, 10), (5, 13)).path("e", (9, 14), (6, 21)).path("e", (12, 18), (11, 27)))
g.tube("T", [(30, 41), (38, 44), (44, 42), (44.6, 36), (40, 34)], 3, .9).poly([(41, 36.4), (36, 32), (41, 30)], "e")
g.twin(lambda t: t.ell(15.4, 37.6, 5.4, 6, "B").rect(10, 43, 8, 3, "B").dots("t", (10, 45), (12, 45), (14, 45), (16, 45)))
g.ell(23.5, 30, 8, 11.4, "S").ell(23.5, 31, 4.8, 11, "l")
for y in range(22, 43, 3): g.path("L", (19, y), (23, y + 1), (24, y + 1), (28, y))
g.twin(lambda t: t.ell(17.6, 27, 4, 4.4, "B").tube("B", [(17, 28), (16.4, 36), (18.4, 43)], 2.9, 2).rect(15, 43, 7, 3, "B").dots("t", (16, 45), (18, 45), (20, 45)))
g.tube("0", [(23.5, 25), (20.6, 17), (24, 9)], 4.8, 3.8).tube("S", [(23.5, 25), (20.6, 17), (24, 9)], 4.2, 3.2).tube("l", [(25, 25), (23.4, 18), (26, 12)], 1.7, 1.2)
for y, x in ((14, 23), (17, 22), (20, 23), (23, 24)): g.path("L", (x, y), (x + 2, y))
for x, y in ((19, 9), (17, 12), (16, 16), (17, 20)): g.poly([(x + 2, y + 2), (x - 2, y - 1.4), (x + 2, y - .6)], "h")
g.poly([(20, 4), (27, 1.4), (38, 7), (38.4, 12), (35, 17.6), (24, 17), (19, 14)], "0")
g.poly([(21, 5), (27, 2.6), (36.6, 8), (37, 11), (30, 13), (21, 13)], "S").poly([(24, 13), (35.4, 13), (33, 16.4), (25, 15.6)], "B")
for pts, r0 in ((((26, 3.4), (21, .6), (14, 1), (10.4, 4)), 1.3), (((24, 5.4), (19, 4), (14, 6)), 1.1), (((23, 9), (18.6, 9), (16, 11)), 1), (((28, 3), (28, .6), (24, -1)), .9)): g.tube("h", pts, r0, .5)
g.rows(27, 6, "dddd.\n.EExk\n..EE.").dots("k", (35, 8), (36, 9)).dots("t", (27, 13), (29, 13), (31, 13), (33, 13), (35, 12), (36, 12), (30, 14), (33, 14)).path("h", (26, 16), (25, 19)).path("h", (29, 16), (29, 18)).path("H", (31, 5), (34, 6))
g.rows(20, 26, "...EE...\n..EeeE..\n.EexxeE.\nEexxxxeE\nEexxxxeE\n.EexxeE.\n..EeeE..\n...EE...")
g.dots("E", (38, 14), (39, 15), (39, 13), (40, 16)).dots("q", (41, 14), (40, 12), (41, 17), (38, 17))
add("dragon_sovereign", g, DR.replace("W:dragon-1", "W:dragon=1").replace("e:element=3", "e:element=4").replace("b:dragon+1", "b:dragon=3"))

g = G(40)                                                   # what is left of an elder dragon
g.poly([(12, 18), (8, 9), (1, 16), (4, 20), (2, 23), (8, 21)], "v").poly([(20, 14), (20, 6), (26, 9), (24, 14)], "v").dots(".", (4, 17), (5, 18), (7, 15), (22, 10), (5, 21))
g.path("K", (19, 18), (18, 5), (27, 0)).path("K", (18, 5), (28, 8)).path("K", (18, 5), (24, 13))
g.tube("B", [(12, 24), (6, 27), (2, 32), (6, 37)], 1.6, .6)
for x, y in ((10, 23), (7, 25), (4, 28), (2, 31), (3, 34)): g.poly([(x, y + 1), (x - 2.4, y - 2), (x + 1.4, y - .4)], "b")
g.ell(17, 24, 7.6, 6, "k").ell(17.6, 24, 2.8, 2.8, "D").ell(17.6, 24, 1.6, 1.6, "E").path("B", (9, 23), (14, 18), (20, 17), (24, 19))
for i, x in enumerate((11, 14, 17, 20, 23)): g.path("B", (x + 1, 18 + abs(i - 3) // 2), (x - 1, 23), (x, 29 - i // 2)).path("K", (x + 2, 19), (x, 23), (x + 1, 28 - i // 2)).poly([(x, 18), (x - 1, 14.6), (x + 2, 18)], "b")
for i in range(8):
    x, y = [(24, 19), (26, 18), (28, 16), (29, 14), (29, 12), (28, 10), (28, 8), (28, 7)][i]
    g.rect(x - 1, y - 1, 3, 2, "BK"[i % 2]).px(x - 2, y - 1, "b")
g.poly([(25, 4), (31, 2.6), (38.6, 7.6), (39, 10.6), (32, 11.6), (26, 11)], "B").poly([(28, 13), (37, 12.6), (35, 15.4), (28, 15)], "K").rows(29, 5, ".kkk.\nkkEEk\n.kkk.").dots("k", (37, 8), (38, 9)).dots("b", (31, 12), (33, 12), (35, 12), (37, 11), (32, 13), (34, 13))
g.tube("B", [(27, 4), (22, 1.6), (16, 2), (13, 4.6)], 1.2, .5).tube("K", [(26, 8), (21, 7), (17, 9.6)], 1, .5)
g.tube("B", [(12, 27), (9, 32), (11, 37)], 2, 1.2).tube("K", [(17, 28), (17.6, 32), (16, 37)], 1.4, 1).tube("B", [(23, 25), (25, 31), (23.4, 37)], 1.9, 1.2).tube("K", [(26, 24), (28.6, 30), (28, 36)], 1.4, 1)
for x, c in ((9, "B"), (22, "B"), (15, "K"), (27, "K")): g.rect(x, 37, 5, 2, c).dots("k", (x + 1, 38), (x + 3, 38))
g.path("B", (10, 3), (1, 2)).path("B", (10, 3), (0, 14)).path("B", (10, 3), (5, 20)).path("K", (10, 3), (0, 8)).path("K", (10, 3), (10, 21)).tube("B", [(16, 19), (10, 3)], 1.3, .9).px(10, 1, "b")
add("bone_dragon", g, DEATH_D)

add("wyrmling_zombie", """
............h.h.....
...........hhhh.....
...........SSSmM....
...bb.....SSSSMmMS..
..bW.b...SSSwwwSSS..
.bW..Wb..SSSwkwSSkS.
.b.b.WWb.SSSwwwSSSSS
.b.b..WWbSSSSSSSSSS.
..b..b.W.SSMtMtMtS..
h.......SSSSmBBBB...
hh..h.hSSMMSSl......
.TTSSSSSStMtMl......
..TSBBSSSMtMmSl.....
...SBBBSSBMBBl......
....BB.FF.BbFF......
....BBBFF.BbbFF.....
....tBtFt.tBtFt.....
""", DRAGON.replace("l:tan+1", "l:bone=1").replace(":scale", ":dead_scale") + "w:bone=4 M:gore=1 m:gore=2 b:dead_scale+1 ")

add("wyrmling_skeleton", """
............b.b.....
...........bbbb.....
...........BBBBB....
...BB.....BBBBBBBB..
..B..B...BBkkkkBBB..
.B.B..B..BBkEEkBBkB.
.B..B.B..BBkEEkBBBBB
.B..B..B.BBBkkBBBBB.
..B..B..BBBkbkbkbB..
B........KBkKKKK....
BB..b.b.bBB.........
.BKB.b.bBKBBB.......
...KBBKBKBKkB.......
....BkBkBkBkB.......
....BB.KK.BB.KK.....
....B...K.B...K.....
....BBB.KKBBB.KK....
""", DEATH_D)

# ================================================================ higher evolutions
SECTION[0] = "evolved"
SKULL5 = ".bbb.\nbkbkb\nbbbbb\n.bkb."
SKULL7 = ".bbbbb.\nbbbbbbb\nbkkbkkb\nbkkbkkb\n.bbkbb.\n..bkb.."
GOBHEAD = """
.......GGGGGG.......
.....GGGGGGGGGG.....
G...GGGGGGGGGGGG...G
GGG.GGGGGGGGGGGG.GGG
.GGGGkkkGGGGkkkGGGG.
.GeeGkyyGGGGyykGeeG.
..GeGGyoGGGGoyGGeG..
...GGGGGGeeGGGGGG...
....GGwdddddddwG....
....GGwwdddddwwG....
.....GGGGGGGGGG.....
"""
EGOB = GOB + "0:#1d1a24 b:bone B:bone=2 K:dark k:#17131f g:gold G:goblin E:element=4 D:element=2 R:red=2 r:red=3 i:iron I:iron-1 "


def brute(g, dx=0, dy=0, k=1.0, body="G", arm="A", hand="H", leg="g"):
    """The build of ogres and their giant relatives, for a canvas of 32 pixels (k makes it larger)."""
    e = lambda t, x, y, rx, ry, c: t.ell(dx + x * k, dy + y * k, rx * k, ry * k, c)
    g.rect(round(dx + 8 * k), round(dy + 23 * k), round(6 * k), round(7 * k), leg).rect(round(dx + 18 * k), round(dy + 23 * k), round(6 * k), round(7 * k), leg)
    e(g, 5.6, 13.6, 4.8, 4.6, arm); e(g, 25.4, 13.6, 4.8, 4.6, arm)
    e(g, 4.4, 19.4, 3.4, 5.4, arm); e(g, 26.6, 19.4, 3.4, 5.4, arm)
    e(g, 4.2, 24.6, 3.5, 2.8, hand); e(g, 26.8, 24.6, 3.5, 2.8, hand)
    e(g, 15.5, 20, 8.4, 7.2, "0"); e(g, 15.5, 14.6, 9.2, 6.6, "0")       # a dark line between the arms and the body
    e(g, 15.5, 20, 7.4, 6.4, body); e(g, 15.5, 14.6, 8.2, 5.8, body)


# ---- goblins
g = G(32)
brute(g, leg="G")
g.ell(15.5, 7.5, 5.6, 5, "h")
g.rows(9, 5, """
e.hhhhhhhhhh.e
eehhhhhhhhhhee
.ehkkkhhkkkhe.
..hhyohhoyhh..
..hrrhhhhrrh..
..hwdddddwwh..
.wwwdddddwww..
.ww.hhhhh.ww..
""").rows(12, 2, "..rr.rr.\n.rr..rr.")
g.twin(lambda t: t.ell(5, 11, 4.8, 3.2, "b").rows(2, 10, "kk.kk\nkk.kk\n..k..\nk.k.k").poly([(1, 9), (0, 3), (3.4, 8)], "w").poly([(5, 8), (6.5, 3), (8.5, 8.5)], "w"))
g.path("r", (11, 14), (13, 16), (11, 18)).path("r", (20, 14), (18, 16), (20, 18)).path("r", (13, 20), (15, 21), (16, 21), (18, 20))
g.rect(9, 22, 14, 2, "L").rows(12, 21, SKULL7).rect(9, 24, 3, 2, "L").rect(20, 24, 3, 2, "L")
g.twin(lambda t: t.rect(1, 20, 6, 1, "b").rect(1, 22, 6, 1, "B").dots("w", (8, 29), (10, 29), (12, 29)))
add("ogre_lord", g, EGOB + "h:goblin", hand=[27, 25])

# Half ogre, half mountain: peaks grow from its back, pines on its shoulders.
g = G(40)
g.poly([(3, 22), (11, 3), (15, 8), (20, 0), (27, 8), (31, 4), (38, 22)], "m")
g.poly([(8.5, 9), (11, 3), (14.5, 8), (12.5, 8), (11.5, 10), (10, 8.5)], "S").poly([(16.6, 5), (20, 0), (24, 5), (22, 5), (21, 7.5), (19, 5.5)], "S").poly([(29, 6.5), (31, 4), (33, 9), (31, 8)], "S")
brute(g, 0.4, 2.6, 1.235, body="G", arm="s", hand="s", leg="s")
for x, y, rx, ry in ((9, 17, 4, 3), (29, 18, 4.5, 3), (12, 30, 4, 3), (27, 31, 4, 3), (20, 33, 5, 2.4)): g.ell(x, y, rx, ry, "s", only="G")
g.ell(19.6, 13, 6.2, 5.4, "h")
g.rows(13, 10, """
.ssshhhhhhsss.
sshkkkhhkkkhss
..hhyyhhyyhh..
..hhhhhhhhhh..
.shwdddddwwhs.
.wwwdddddwww..
.ww.hhhhh.ww..
""")
g.twin(lambda t: t.rows(2, 9, "..p..\n..p..\n.ppp.\n.ppp.\nppppp\n..W..").ell(5, 16, 4.6, 1.6, "M"))
g.rows(7, 12, ".p.\n.p.\nppp\nppp\n.W.")
g.path("c", (3, 21), (6, 24), (4, 27)).path("c", (35, 20), (33, 24), (36, 27)).path("c", (12, 34), (14, 37)).path("c", (27, 33), (25, 37)).path("c", (15, 21), (18, 24), (16, 27))
g.dots("E", (6, 24), (33, 24), (17, 23), (18, 24), (17, 25), (4, 26), (35, 26)).rect(9, 37, 9, 2, "s").rect(22, 37, 9, 2, "s")
add("mountain_titan", g, EGOB + "h:goblin m:stone-1 s:stone S:white=4 p:green-1 M:green W:wood=1 c:#201c28", hand=[34, 33])

g = G(32)
g.poly([(9, 13), (2, 20), (0, 30), (31, 30), (29, 20), (22, 13)], "C")
g.rect(0, 29, 32, 2, "W").twin(lambda t: t.dots("k", (2, 29), (6, 30), (10, 29)))
g.ell(15.5, 19, 7.4, 6, "i").rect(10, 22, 12, 5, "L").twin(lambda t: t.ell(6.5, 17, 3.4, 3.4, "i").tube("G", [(6, 20), (6, 25)], 2, 1.8).rect(5, 21, 3, 2, "g").rect(11, 26, 4, 4, "i"))
g.rows(6, 6, GOBHEAD)
g.ell(15.5, 16.5, 8.6, 1.9, "W").twin(lambda t: t.dots("k", (9, 16), (12, 17), (14, 16)).dots("g", (7, 10), (8, 12)))
g.rows(10, 1, """
.....rr.....
y....gg....y
gy..ygyy..yg
ggy.gggg.ygg
gggggggggggg
gRggEggEggRg
gggggggggggg
""").rows(13, 19, ".gggg.\ngRRRRg\ngRrRRg\n.gRRg.\n..gg..").rect(10, 23, 12, 1, "g")
add("goblin_king", g, EGOB + "C:red-1 W:white g:gold y:gold=4", hand=[25, 26])

g = G(40)
for i in range(13):                                         # a halo of blades behind the crown
    a = math.pi * (1.06 + i / 12 * .88)
    g.poly([(19.5 + 7 * math.cos(a - .13), 13 + 7 * math.sin(a - .13)), (19.5 + (13.4 if i % 2 else 10.4) * math.cos(a), 13.6 + (13.4 if i % 2 else 10.4) * math.sin(a)), (19.5 + 7 * math.cos(a + .13), 13 + 7 * math.sin(a + .13))], "g")
g.poly([(12, 16), (3, 21), (0, 38), (39, 38), (36, 21), (27, 16)], "C").poly([(12, 17), (8, 24), (6, 39), (33, 39), (31, 24), (27, 17)], "v")
g.poly([(14, 18), (12, 28), (10, 39), (29, 39), (27, 28), (25, 18)], "K").rect(18, 21, 4, 18, "R").rect(17, 21, 1, 18, "g").rect(22, 21, 1, 18, "g")
g.twin(lambda t: t.poly([(4, 24), (1, 15), (7, 18), (8, 13), (13, 18), (14, 23)], "i").rows(5, 19, SKULL5).tube("K", [(8, 25), (9, 31)], 2.6, 2.2).rect(7, 32, 5, 3, "G").dots("w", (7, 35), (9, 35), (11, 35)).path("g", (0, 38), (3, 24)))
g.rows(10, 8, GOBHEAD.replace("yo", "xx").replace("oy", "xx").replace("yy", "xx"))
g.rows(13, 4, """
g.....gg.....g
gg...gRRg...gg
ggg.ggRRgg.ggg
gggggggggggggg
gKgKggggggKgKg
.gggggggggggg.
""").rows(15, 19, "..gggggg..\n.gKKRRKKg.\n..gKRRKg..\n...gggg...").rect(12, 28, 16, 2, "g").rows(17, 27, ".gggg.\ngRrRRg\n.gRRg.")
g.twin(lambda t: t.dots("g", (10, 11), (11, 13), (12, 14)))
add("goblin_emperor", g, EGOB + "C:purple-1 v:#120d1a K:dark-1 i:dark+1 x:#ff5a38 g:gold", hand=[31, 33])

g = G(28)
g.twin(lambda t: t.path("w", (10, 6), (7, 4), (6, 0)).path("w", (7, 4), (3, 3), (2, 0)).path("w", (5, 3), (4, 0)).path("B", (10, 7), (6, 5), (2, 4)))
g.poly([(8, 14), (3, 25), (24, 25), (19, 14)], "P").twin(lambda t: t.tube("P", [(7, 16), (4, 20)], 2.2, 1.6).ell(3.5, 21.5, 1.4, 1.4, "G").poly([(9, 14), (4, 15), (3, 19), (8, 17)], "F"))
g.rows(4, 6, """
...bbbbbbbbbbbbb....
..bbbbbbbbbbbbbbb...
G.bbbbbbbbbbbbbbb..G
GGbbkkkkbbbkkkkbb.GG
GGGbkEEkbbbkEEkbbGGG
.GebbkkbbbbbkkbbbeG.
..GbbbbbkkkbbbbbbG..
...bbbbbbbbbbbbbb...
....bkbkbkbkbkbb....
.....bkbkbkbkbb.....
""".replace("bbbbbbbbbbbbb....", "bbbbbbbbbbbbbb...", 1))
g.rows(6, 3, "f..F..f.f..F..f\nff.FF.f.f.FF.ff\n.f.FF.fff.FF.f.")
g.rect(13, 16, 2, 9, "R").rows(10, 18, "b.b..b.b\n.b.bb.b.\n...bb...").path("p", (4, 25), (6, 26), (8, 25), (10, 26), (12, 25), (15, 26), (17, 25), (19, 26), (21, 25), (23, 26))
g.twin(lambda t: t.dots("E", (1, 10), (1, 9), (0, 11), (1, 11), (2, 11)).dots("D", (1, 12), (0, 8)).rows(8, 21, "E\nD"))
add("high_shaman", g, EGOB + "P:purple p:purple=1 F:white f:red=3 E:element=4 D:element=2", hand=[23, 21])

g = G(32)                                                   # floats with crossed legs
g.ell(15.5, 28.5, 8, 1.4, "1")
g.poly([(9, 14), (6, 24), (25, 24), (22, 14)], "P").ell(9, 23, 6.4, 2.8, "P").ell(22, 23, 6.4, 2.8, "P").ell(15.5, 24.4, 5, 1.8, "p")
g.twin(lambda t: t.ell(10.6, 24.8, 2.4, 1.1, "G").tube("P", [(8.5, 16), (6, 20.5)], 2.2, 1.7).ell(6.4, 21.6, 1.5, 1.2, "H"))
g.rows(5, 3, """
........GGGGGG........
......GGGGGGGGGG......
.....GGGeeeeeeGGG.....
.....GGGGGGGGGGGG.....
.....GzzzGGGGzzzG.....
....GGzzkkGGkkzzGG....
..GGG.GGGGeeGGGG.GGG..
.GGe..GzzzzzzzzG..eGG.
GGe...zzzzddzzzz...eGG
GG....zzzzzzzzzz....GG
G......zzzzzzzz......G
.......zzzzzzzz.......
........zzzzzz........
........zzzzzz........
.........zzzz.........
.........zzz..........
..........z...........
""")
for x, y, r in ((3, 4, 1.9), (28, 5, 2.3), (1.6, 15.5, 1.4), (29.8, 16, 1.6), (15.5, 1, 1.2), (4, 28, 1.5), (27, 28.6, 1.4)): g.ell(x, y, r, r * .85, "s")
g.dots("E", (3, 4), (28, 5), (28, 4), (27, 5), (2, 15), (30, 16), (15, 1), (4, 28), (27, 28))
add("goblin_sage", g, EGOB + "P:tan p:tan=1 z:white s:stone 1:element=3@0.25~", hand=[25, 21])

g = G(32)
g.ell(15.5, 9, 11.5, 9, "1").ell(15.5, 9, 9, 7, ".")
for x, y in ((1, 8), (5, 1), (13, 0), (21, 1), (25, 8)): g.rows(x, y, SKULL5)
g.poly([(15.5, 3), (9, 11), (7, 17), (24, 17), (22, 11)], "V").poly([(9, 14), (3, 30), (28, 30), (22, 14)], "V")
g.twin(lambda t: t.tube("V", [(9, 17), (4.6, 18)], 2.4, 2.6).tube("V", [(4.6, 18), (3, 23)], 2.4, 2.8).rows(1, 24, "GGG\nG.G"))
g.ell(15.5, 11.2, 4.2, 3.9, "v").rows(11, 9, "vEEvvvvEEv\nvvEEvvEEvv").rows(12, 13, ".GGddGG.\n..GGGG..").twin(lambda t: t.rows(4, 11, "GG...\n.GGG.\n..GGG"))
g.poly([(12, 17), (11, 26), (20, 26), (19, 17)], "v")       # ribs with a green fire behind them
g.ell(15.5, 21, 2.6, 3.6, "D").ell(15.5, 21.6, 1.5, 2.2, "E").twin(lambda t: t.path("b", (15, 17), (12, 18), (12, 19)).path("b", (15, 20), (12, 21), (12, 22)).path("b", (15, 23), (13, 24)))
g.path("V", (3, 30), (5, 31)).twin(lambda t: t.path("V", (8, 30), (10, 31)).path("V", (13, 30), (14, 31)).dots("k", (7, 26), (7, 27), (8, 28), (7, 29)))
add("death_prophet", g, EGOB + "V:purple-1 v:#120c1c E:soul=4 D:soul=2 1:soul=3@0.22~", hand=[28, 24])

g = G(28)                                                   # crouching, ready to jump
g.path("s", (10, 10), (6, 9), (3, 11), (0, 10)).path("s", (10, 11), (6, 10), (3, 12), (1, 12)).path("t", (9, 12), (6, 11), (3, 13))
g.poly([(11, 11), (3, 22), (9, 25), (20, 22), (20, 12)], "C").tube("K", [(10, 21), (6, 22), (8, 25)], 2, 1.5).tube("K", [(17, 20), (21, 21), (20, 25)], 2.2, 1.5).rect(6, 25, 5, 1, "K").rect(18, 25, 5, 1, "K")
g.ell(15.5, 9, 5.4, 5.4, "C").poly([(10, 7), (9, 1), (16, 4)], "C").rows(11, 7, """
.vvvvvvvv
vvEEvvEEv
vvvEvvvEv
vvvvvvvvv
.sssssss.
""")
g.rows(4, 5, "GG....\nGGGG..\n.GeGGG\n...GGG").rows(20, 5, "....GG\n..GGGG\nGGGeG.\nGGG...")
g.tube("G", [(20, 14), (23.5, 16)], 1.5, 1.2).rect(23, 16, 2, 2, "G").rows(11, 15, "LL......\n.LLLL...\n...LLgL.\n.....LLL")
add("night_stalker", g, EGOB + "C:dark v:#0d0a16 K:blue-1 s:purple=3 t:purple=1 E:element=4", hand=[24, 17])

g = G(32)
g.twin(lambda t: t.poly([(13, 10), (6, 4), (0, 3), (3, 8), (0, 12), (4, 14), (1, 20), (6, 19), (5, 26), (13, 22)], "C").path("c", (12, 11), (6, 6), (1, 3)).path("c", (11, 14), (6, 12), (1, 12)).path("c", (11, 17), (7, 17), (2, 20)))
g.poly([(11, 12), (9, 26), (13, 31), (15.5, 27), (18, 31), (22, 26), (20, 12)], "V").ell(15.5, 9, 5.6, 6, "V").poly([(11, 6), (15.5, -1), (20, 6)], "V")
g.ell(15.5, 9.6, 4.2, 3.8, "v").rows(11, 8, "EE......EE\n.EEE..EEE.\n...E..E...")
g.twin(lambda t: t.rows(5, 6, "GG....\nGGGG..\n.GeGGG\n...GGG").tube("V", [(10, 15), (7.5, 20)], 1.8, 1.4).rows(5, 21, "GGG\nGGG").path("i", (5, 23), (3, 26), (3, 29)).path("i", (6, 23), (5, 27), (5, 30)).path("i", (7, 23), (7, 28)))
g.dots("E", (15, 17), (16, 17), (15, 18), (16, 18), (15, 19), (16, 19)).path("D", (12, 15), (15, 17)).path("D", (19, 15), (16, 17))
g.twin(lambda t: t.dots("u", (11, 31), (9, 29), (7, 28), (13, 31), (2, 15), (1, 7), (2, 23)))
add("shadow_reaper", g, EGOB + "C:purple-1 c:purple=2 V:dark-1 v:#08060e E:element=4 D:element=2 i:iron=4 u:purple=1@0.6~", hand=[25, 22])

g = G(32)
crystal(g, 5, 17, 13, 2.4, -3); crystal(g, 9.6, 14, 13, 2.4, -1.4); crystal(g, 26.5, 13, 11, 2.2, 3)
g.ell(15.5, 20, 7.6, 6, "L").rect(10, 25, 4, 4, "L").rect(18, 25, 4, 4, "L").rect(9, 28, 6, 2, "K").rect(18, 28, 6, 2, "K")
g.tube("z", [(7.5, 17), (6, 23)], 2.6, 2.2).rect(4, 24, 4, 3, "H")
g.tube("X", [(24, 17), (26, 22)], 3.2, 3).ell(26.5, 25, 3, 2.6, "X")      # this arm has turned to crystal
g.rows(6, 7, GOBHEAD)
g.rows(9, 3, "...gggggggg...\n..gggggggggg..\n.ggggggEEEggg.\n.ggggggExEggg.\nbbbbbbbEEEbbbb".replace("b", "K")).rows(10, 11, "iiii..iiii\niEEi..iEEi")
crystal(g, 12, 23, 5, 1.5, -.8); crystal(g, 17, 24, 6, 1.6, 1); crystal(g, 27.5, 21, 7, 1.6, 2)
g.rect(9, 24, 14, 1, "K").dots("g", (15, 24), (16, 24)).dots("x", (26, 24), (25, 20))
CRY = "A:element=3 B:element=1 C:element=4 "
add("core_delver", g, EGOB.replace("A:goblin", "z:goblin") + CRY + "L:leather K:leather=1 X:element x:#ffffff", hand=[27, 25])

# ---- rats
BIGRAT = FUR + "k:dark w:bone=4 W:bone=2 o:#17131f r:#ff5a3c "


def feet(g, y, xs, c="F", claw="w", w=4, h=3):
    for x in xs: g.rect(x, y - h, w, h, c).rect(x, y, w + 1, 1, "c").dots(claw, (x + w, y), (x + w - 2, y))


g = G(28)
g.path("T", (3, 18), (1, 20), (1, 24), (4, 25)).path("t", (2, 17), (0, 20), (0, 24), (3, 26))
g.ell(9.5, 14.5, 8.2, 7.6, "F").ell(16, 12.5, 7, 7.4, "D").ell(21.4, 14, 4.8, 4.6, "H").poly([(22, 11), (27.6, 15.4), (27, 17.6), (21, 18.6)], "H")
g.ell(7.6, 18, 4.6, 5, "G").ell(17, 18, 3.6, 5, "D")
for x, h in ((7, 4), (10, 5), (13, 6), (16, 6), (19, 4)): g.poly([(x - 1.4, 9 - (x > 9) * 2), (x - 1, 8 - h), (x + 1.8, 8 - (x > 9) * 2)], "s")
g.rows(18, 7, ".ee.\neEEe\neEEe\n.ee.").dots("r", (23, 13), (24, 13)).dots("n", (27, 15)).dots("w", (25, 18), (25, 19), (23, 18), (23, 19), (26, 18)).path("q", (18, 14), (16, 17)).path("q", (20, 15), (18, 18)).path("d", (13, 9), (12, 14), (13, 18))
feet(g, 25, (4, 15), w=5); feet(g, 24, (10, 20), "d")
add("behemoth_rat", g, BIGRAT + "D:fur H:fur q:pink=1")

g = G(32)
g.path("T", (4, 20), (1, 18), (0, 13), (2, 10)).path("t", (4, 19), (2, 17), (1, 13), (3, 10))
g.ell(8.5, 18.5, 7, 6.6, "F").ell(14, 17, 5.6, 6.6, "D").ell(6.5, 21.4, 4, 4.4, "G")
g.poly([(11, 12), (16, 4), (24, 3), (31, 9), (31, 14), (20, 16), (13, 20)], "H").poly([(13, 19), (19, 22), (29, 24), (30, 27), (20, 28), (12, 24)], "H")
g.poly([(16, 15), (31, 12.5), (30, 25), (19, 22.5)], "M").poly([(17, 18), (28, 20), (28, 23), (19, 21)], "m")
g.poly([(26, 12), (31.5, 12), (31.5, 20.5), (28.6, 20.5)], "w").poly([(20, 14), (25, 13), (23, 18)], "w").poly([(25, 25), (31, 26), (31, 18.6), (28.4, 18.6)], "W").poly([(20, 23), (24, 24), (22, 19)], "W").line(29, 13, 29, 19, "B")
g.rows(14, 3, ".eee.\neEEEe\neEEEe\n.eEEe\n..ee.").dots("r", (22, 7), (23, 7), (23, 8)).dots("o", (22, 6), (21, 6), (24, 7)).dots("n", (30, 9), (31, 10))
for x in (6, 9, 12): g.poly([(x - 1.4, 13), (x - 1.5, 8.6), (x + 1.8, 12.4)], "s")
g.path("d", (13, 12), (12, 16), (12, 20))
feet(g, 29, (3, 12), w=5, h=5); feet(g, 28, (8, 17), "d", h=4)
add("world_gnawer", g, BIGRAT + "D:fur H:fur+1 M:gore=1 m:red=3 B:bone=2")

g = G(28)
for dx, c in ((-7, "1"), (-3.5, "2")):                      # it is not entirely here
    g.ell(12 + dx, 14, 6, 4.4, c).ell(20 + dx, 11.4, 3.6, 3.2, c)
g.path("2", (6, 17), (2, 17), (0, 13), (1, 8), (4, 6), (6, 7)).ell(13.5, 14, 7, 4.8, "S").ell(20, 11.4, 4.2, 3.7, "S").poly([(21, 9), (27.4, 13), (26, 14.4), (20, 15)], "S").ell(8.5, 15.6, 3.6, 3.8, "S")
g.ell(10, 12, 5.4, 4.6, "S").ell(17, 6.6, 2.4, 2.6, "S").ell(21.4, 6.8, 1.8, 2.2, "S").ell(17, 6.8, 1.2, 1.4, "s").dots("s", (21, 6), (21, 7))
g.rows(21, 10, ".EE\nEEE").dots("w", (27, 13), (25, 15), (24, 15))
for x, y in ((8, 19), (12, 18), (17, 18), (20, 17)): g.rect(x, y, 2, 3, "S").rect(x, y + 3, 3, 2, "2").rect(x + 1, y + 5, 2, 1, "1")
g.path("E", (8, 11), (12, 12), (16, 11)).path("E", (9, 14), (13, 15), (17, 13)).dots("E", (3, 11), (6, 5), (2, 18), (24, 20), (13, 6)).dots("2", (4, 5), (25, 6), (1, 7))
add("phase_rat", g, "S:shade+1 s:pink=2 E:element=4 w:bone=4 1:shade=2@0.28~ 2:shade=2@0.55~")

g = G(32)
g.tube("u", [(6, 24), (1.6, 22), (1, 14), (4, 8), (3, 2)], .9, .5).path("K", (5, 24), (2, 22), (1, 14), (4, 8))
g.ell(11, 18, 9, 8.4, "K").ell(20.4, 17, 6, 5.6, "K").poly([(21, 11.6), (31.6, 20), (30.6, 22), (20, 23)], "K").ell(8, 21, 5.4, 5.6, "K")
g.ell(16.6, 9.4, 3.2, 3.4, "K").ell(22.4, 10, 2.4, 2.8, "K").ell(16.8, 9.8, 1.6, 1.8, "q").dots("q", (22, 10), (22, 11))
for x, y in ((5, 25), (11, 25), (17, 22), (22, 21)): g.poly([(x, y), (x + 4, y), (x + 3, y + 5), (x + 1, y + 5)], "K").dots("u", (x + 1, y + 5), (x + 3, y + 4), (x + 1, y + 6))
rim = [(x, y) for y in range(32) for x in range(32) if g.a[y][x] == "K" and (y == 0 or g.a[y - 1][x] == "." or x == 0 or g.a[y][x - 1] == ".")]
g.dots("e", *rim).path("e", (19, 7), (20, 9), (19, 12)).path("e", (24, 8), (25, 10), (24, 12)).path("e", (25, 13), (30, 18))
g.dots("x", (9, 13), (14, 19), (5, 21), (20, 18), (17, 14), (12, 24), (8, 26)).dots("p", (11, 17), (16, 16), (8, 18), (22, 16), (13, 14), (5, 17), (18, 20), (10, 21)).rows(11, 15, ".q...\nqpq..\n.qqpq\n...q.")
g.rows(23, 15, ".EE\nEEx").path("E", (25, 20), (28, 21), (30, 21)).dots("u", (28, 5), (6, 7), (9, 5), (29, 22), (1, 25), (26, 25), (15, 29))
add("void_rat", g, "K:#0b0814 e:shade=4 u:shade=3@0.6~ x:#ffffff p:shade=4 q:purple=1 E:element=4", outline="#05040a")

g = G(32)
g.ell(15, 17, 15.5, 13, "1").ell(14, 19, 13, 9.6, "2")
g.path("T", (4, 22), (1, 20), (1, 15), (4, 13)).path("t", (4, 21), (2, 19), (2, 15), (5, 13))
g.ell(10.5, 16, 8.6, 8, "F").ell(18, 13, 6.6, 6.6, "D").ell(23.6, 15.4, 5, 4.8, "H").poly([(24, 12), (31.4, 17), (30.6, 20), (22, 20.4)], "H").ell(8, 20, 4.8, 5.4, "G")
g.ell(15.4, 17.6, 4.2, 4.6, "k").path("w", (12, 14), (14, 17), (13, 21)).path("w", (15, 13), (17, 17), (16, 22)).path("w", (18, 14), (19, 17), (18, 21)).ell(15, 19, 1.4, 1.6, "b")
for x, y, r in ((7, 9, 2.6), (13, 6.6, 2.2), (4, 14, 1.9), (19, 8, 2), (9, 24, 1.8)): g.ell(x, y, r, r, "b").dots("B", (round(x - .6), round(y - .8)), (round(x), round(y - .8)))
g.rows(20, 8, ".e.e\neEEe\neEE.\n.ee.").rows(24, 13, ".bB\nbBB").dots("n", (31, 17)).dots("w", (29, 20), (29, 21), (27, 20), (27, 21), (25, 20)).path("b", (28, 21), (28, 25)).dots("b", (26, 23), (27, 27), (6, 28)).path("d", (6, 12), (9, 13)).path("d", (5, 17), (8, 17))
feet(g, 28, (4, 17), "F", w=5, h=4); feet(g, 27, (11, 23), "d")
add("plague_lord", g, BIGRAT.replace("F:fur ", "F:rot-1 ").replace("G:fur ", "G:rot-1 ").replace("d:fur=1", "d:rot=0") + "D:rot-1 H:rot b:venom=2 B:venom=4 k:gore=0 1:venom=2@0.16~ 2:venom=2@0.2~")

# ---- slimes
g = G(28)
g.ell(13.5, 25, 13.4, 2.4, "p").ell(13.5, 18, 10.4, 7.6, "S").ell(10, 11.4, 5.4, 5, "S").ell(17.6, 9.6, 3.6, 4.6, "S")
g.tube("S", [(5, 17), (2, 12), (3, 8)], 2.6, 1.6).tube("S", [(22, 17), (25.4, 13), (25, 9)], 2.6, 1.6).ell(24, 7.4, 1, 1, "B").ell(4, 5, 1, 1, "B")
g.rows(9, 14, ".NNNN.\nNNMMNN\nNMwwMN\nNMwwMN\nNNMMNN\n.NNNN.").rows(17, 16, "bb.b\n.bbb\nbb.b").rows(4, 19, SKULL5.replace("b", "q"))
g.dots("B", (7, 9), (12, 9), (18, 7), (16, 13), (22, 19), (13, 22), (18, 22), (6, 15)).dots("b", (8, 10), (17, 8), (21, 20)).dots("h", (7, 12), (8, 11), (7, 13), (16, 8), (3, 9)).dots("a", (8, 4), (11, 2), (20, 2), (14, 5), (1, 21), (26, 20))
add("corrosive_ooze", g, "S:acid N:acid=1 M:acid=0 w:#ffffff h:#ffffff@0.9 B:acid=4 b:bone=3 q:bone=2 k:acid=0 a:acid=4 p:acid=1@0.7~")

g = G(32)                                                   # a wave about to break to the right
g.poly([(0, 29), (1, 21), (5, 12), (11, 5), (19, 2), (26, 4), (30, 9), (30, 13), (26, 10), (21, 10), (18, 14), (19, 20), (24, 24), (31, 26), (31, 30), (0, 30)], "S")
g.poly([(18, 14), (21, 10.5), (25, 11), (22, 14), (21, 19), (24, 23), (19, 20)], "D")
for pts in (((3, 25), (6, 16), (12, 9), (19, 6), (25, 7)), ((8, 27), (10, 19), (15, 11), (20, 8)), ((14, 28), (14, 22), (16, 17))): g.path("L", *pts)
g.path("h", (10, 6), (15, 3), (20, 2), (25, 4), (29, 8)).dots("h", (30, 10), (30, 12), (28, 10), (26, 9), (31, 15), (29, 13), (27, 13), (30, 18), (24, 11), (28, 16))
g.rows(5, 18, SKULL7).rows(11, 12, "b....\nbb...\n.bbb.\n..bbb\n...b.").rows(15, 24, "b..b\nbbbb\nb..b").path("b", (22, 27), (26, 28)).path("b", (3, 27), (8, 28)).rows(18, 4, "b.b.b\nbbbbb")
g.path("h", (22, 25), (25, 25), (28, 26), (31, 26)).dots("L", (20, 27), (28, 28), (11, 28))
add("devouring_sea", g, "S:slime D:slime=1 L:slime=4 h:#f4fbff@0.92 b:bone k:slime=0")

g = G(32)
CRM = "A:mana=3 B:mana=1 C:#f4ffff@0.9 "
crystal(g, 8, 20, 15, 2.6, -5); crystal(g, 23, 20, 15, 2.6, 5); crystal(g, 11.4, 17, 15, 2.6, -2); crystal(g, 19.6, 17, 15, 2.6, 2); crystal(g, 15.5, 16, 16.4, 3, 0)
g.poly([(15.5, 9), (26, 15), (28.5, 22), (23, 29), (8, 29), (2.5, 22), (5, 15)], "b")
g.poly([(15.5, 9), (5, 15), (11, 17)], "a").poly([(5, 15), (2.5, 22), (9, 23), (11, 17)], "c").poly([(15.5, 9), (11, 17), (20, 17)], "c").poly([(15.5, 9), (20, 17), (26, 15)], "d").poly([(11, 17), (9, 23), (15.5, 27), (22, 23), (20, 17)], "a").poly([(2.5, 22), (8, 29), (9, 23)], "d").poly([(9, 23), (8, 29), (15.5, 27)], "b").poly([(20, 17), (22, 23), (28.5, 22), (26, 15)], "b").poly([(15.5, 27), (22, 23), (23, 29), (8, 29)], "e")
g.ell(15.5, 20.6, 3, 3, "x").rows(13, 18, "..pp..\n.p..p.\np....p\np....p\n.p..p.\n..pp..").path("C", (15, 9), (11, 16), (20, 16), (16, 9)).path("C", (11, 17), (9, 23))
for x, y, c in ((1, 9, "r"), (30, 9, "g"), (2, 27, "y"), (29, 27, "v"), (1, 16, "y"), (30, 16, "r")): g.dots(c, (x, y), (x, y - 1), (x, y + 1), (x - 1, y), (x + 1, y))
crystal(g, 4, 30, 6, 1.7, -1.6); crystal(g, 27, 30, 6, 1.7, 1.6)
add("prism_sovereign", g, CRM + "a:mana=3 b:mana=1 c:mana=4 d:mana=2 e:mana=0 x:#ffffff p:mana=4 r:#ff9c9c g:#a8f4b0 y:#fff0a0 v:#d0a8ff")

g = G(28)
g.poly([(6, 26), (4, 17), (8, 11), (13.5, 9), (19, 11), (23, 17), (21, 26)], "S").rect(0, 26, 28, 2, ".")
g.poly([(8, 12), (5, 5), (9.4, 7), (10, 0), (13.5, 5), (17, 0), (17.6, 7), (22, 5), (19, 12)], "S")      # a crown of itself
g.tube("S", [(6, 15), (2.4, 12), (3, 6)], 2.6, 1.7).tube("S", [(21, 15), (24.6, 12), (24, 6)], 2.6, 1.7).ell(3, 4, 2, 2, "L").ell(24, 4, 2, 2, "L").dots("x", (3, 4), (24, 4))
g.poly([(9, 24), (8, 17), (11, 14), (13.5, 7), (16, 14), (19, 17), (18, 24)], "L").ell(13.5, 18.4, 3.4, 3.4, "W").ell(13.5, 18.4, 1.8, 1.8, "x")
g.rows(9, 10, "xx....xx\n.xx..xx.").dots("h", (6, 16), (5, 17), (6, 15)).dots("m", (1, 20), (26, 21), (7, 2), (20, 2), (0, 9), (27, 9), (26, 16)).path("D", (7, 25), (10, 24)).path("D", (17, 24), (20, 25))
add("elemental_lord", g, "S:element-1 L:element=3 W:element=4 x:#ffffff h:#ffffff@0.8 m:element=4 D:element=0")

g = G(32)                                                   # a whirl that carries smaller cores around itself
g.ell(15.5, 27, 12, 4, "S").ell(15.5, 21, 9.6, 5, "S").ell(16.5, 15, 8, 5, "S").ell(15, 9.4, 6.4, 4.6, "S").ell(16.4, 4.6, 4.2, 3.6, "S").poly([(13, 5), (18, 1), (22, 1), (19, 5)], "S")
for cy, rx, k in ((27, 12, 0), (21, 9.6, 0), (15, 8, 1), (9.4, 6.4, -.5), (5, 4, 1)):
    for i in range(int(rx * 2) - 1):
        x = 15.5 + k - rx + 1 + i
        g.px(round(x), round(cy + 2.4 * math.sqrt(max(0, 1 - ((x - 15.5 - k) / rx) ** 2))), "D")
g.ell(15.5, 16.4, 3.6, 4.6, "L").ell(15.5, 16.4, 2, 2.8, "x")
g.path("W", (0, 18), (5, 22), (12, 24), (20, 23), (27, 19), (31, 14)).path("W", (4, 10), (9, 13)).path("W", (22, 11), (28, 7))
for x, y in ((2, 17), (29, 14), (6, 8), (26, 6), (24, 24)): g.ell(x, y, 2, 2, "L").dots("x", (x, y), (x - 1, y - 1))
g.dots("m", (10, 1), (24, 1), (1, 24), (30, 22), (2, 5), (30, 4)).dots("h", (11, 8), (10, 14), (8, 20), (12, 7))
add("primordial_slime", g, "S:element-1 D:element=1 L:element=3 W:element=4 x:#ffffff h:#ffffff@0.7 m:element=4")

g = G(32)
g.path("l", (6, 20), (2, 16), (0, 22)).path("l", (6, 24), (2, 23), (1, 29)).path("l", (25, 21), (29, 18), (31, 25)).path("l", (24, 25), (28, 25), (29, 30)).path("l", (8, 14), (4, 9), (1, 11))
g.tube("t", [(24, 14), (29, 11), (28, 5), (31, 2)], 1.2, .8)
g.tube("G", [(8, 11), (5, 5)], 2, 1.7).rows(2, 0, "G.G.G\nGGGGG\n.GGG.")                                # a goblin's arm
g.ell(15.5, 21, 11, 9, "S").ell(12, 12.6, 6.4, 5.4, "S").ell(20, 13.6, 5.6, 5, "S").rect(0, 30, 32, 2, ".")
g.poly([(16, 9), (18, 2), (22, 8)], "e").poly([(18, 8), (18.6, 4.6), (20.6, 8)], "E")
def eye(x, y, r, c="y"): g.ell(x, y, r, r, "w").ell(x + .3, y, r * .62, r * .62, c).dots("o", (round(x + .3), round(y)), (round(x + .3), round(y + .6)))
eye(11, 12, 3, "y"); eye(20.4, 13, 2.2, "v"); eye(6.6, 19, 1.8, "v"); eye(25, 20, 1.6, "y"); eye(17, 7.6, 1.2)
g.poly([(9, 20), (22, 19), (24, 22), (20, 27), (12, 27), (8, 23)], "M").rows(9, 20, "w.w.w.w.w.w.w\nw.w.w.w.w.w.w").rows(11, 25, ".w.w.w.w.\nw.w.w.w.w").ell(16, 23.4, 3, 1.4, "T")
g.rows(23, 25, SKULL5).path("b", (4, 26), (8, 28)).dots("h", (8, 9), (7, 10), (17, 11)).path("m", (27, 21), (30, 21), (31, 20))
add("abomination", g, "S:slime l:chitin=2 t:pink=2 G:goblin e:pink E:pink=1 w:bone=4 v:red=3 y:#ffd84a M:gore=0 T:red=3 b:bone h:#ffffff@0.9 m:bone=3")

# A slime that has chosen a noble shape. It has no face, only light: a splash of itself as a crown, a high collar,
# a mantle, and below the waist it still flows.
g = G(40)
g.ell(19.5, 36.4, 17, 3, "S").poly([(12, 22), (6, 30), (3, 37), (36, 37), (33, 30), (27, 22)], "S")
g.poly([(12, 16), (5, 26), (1, 37), (11, 38), (15, 24)], "C").poly([(27, 16), (34, 26), (38, 37), (28, 38), (24, 24)], "C")
g.twin(lambda t: t.path("g", (14, 24), (12, 32), (11, 38)).path("g", (1, 37), (6, 37), (11, 38)).poly([(13, 18), (7, 17), (6, 21), (12, 22)], "C").path("g", (6, 21), (9, 22), (13, 21)))
g.poly([(13, 16), (12, 24), (15, 27), (24, 27), (27, 24), (26, 16)], "V").poly([(17, 16), (19.5, 25), (22, 16)], "S").path("g", (16, 17), (19, 26)).path("g", (23, 17), (20, 26)).rect(14, 26, 12, 1, "g")
g.poly([(12, 17), (9, 8), (15, 13)], "C").poly([(27, 17), (30, 8), (24, 13)], "C").path("g", (9, 8), (12, 16)).path("g", (30, 8), (27, 16))   # the collar
g.ell(19.5, 10, 4.7, 5.6, "F").rect(18, 15, 4, 2, "F")
for x, h, l in ((13.6, 6, -2.4), (16.4, 7.6, -1.4), (19.5, 9, 0), (22.6, 7.6, 1.4), (25.4, 6, 2.4)): g.poly([(x - 1.8, 7.4), (x + l, 7.6 - h), (x + 1.8, 7.4)], "F")
g.dots("f", (11, 0), (28, 0), (15, 0), (24, 0)).rows(16, 10, "xxx..xxx").dots("h", (16, 7), (17, 6), (16, 8))
g.ell(19.5, 20, 1.6, 2, "n").dots("x", (19, 19), (19, 20), (20, 20))
g.twin(lambda t: t.tube("V", [(9, 21), (9, 26)], 2, 1.7).ell(10, 28.4, 1.6, 1.6, "F"))
g.dots("L", (18, 29), (17, 31), (21, 30), (22, 33), (16, 34), (24, 35), (19, 33)).path("D", (15, 29), (13, 34)).path("D", (24, 29), (26, 34)).dots("h", (6, 34), (8, 36), (31, 35))
add("slime_sovereign", g, "S:slime F:slime+1 f:slime=3 L:slime=4 D:slime=1 C:cloth-1 V:dark g:gold=3 n:slime=4 x:#ffffff h:#ffffff@0.85", hand=[29, 28])

# ---- ants
EANT = ANT + "E:element=4 e:element=2 W:#ffffff P:bone=3 I:iron-1 y:#ffd84a S:stone z:stone=1 "


def legs(g, y, xs, foot, spread=(-4, -1, 2, 5), c="l", thick=1):
    for x, k in zip(xs, spread):
        for t in range(thick): g.path(c, (x + t, y), (x + t + (k + (1 if k > 0 else -1)) // 1, y + (foot - y) // 2 - 1), (x + t + k, foot), (x + t + k + 1, foot))


g = G(20)
g.ell(5.4, 11, 5, 4.6, "A"); bands(g, 5.4, 11, 4, .05)
crystal(g, 3, 8, 5, 1.2, -1); crystal(g, 6.4, 8, 7, 1.4, .6)
g.swap("B", "q").swap("C", "E")
for y in range(20):
    for x in range(20):
        if g.a[y][x] == "A" and y < 8 and (x < 4 and y < 7 or 4 < x < 8 and y < 7): g.a[y][x] = "Q"
g.ell(11.4, 11.4, 2, 2.4, "T").ell(15, 8.6, 3, 3, "H").path("a", (16, 5), (16, 3), (18, 1)).path("a", (14, 5), (13, 3), (14, 1)).dots("E", (18, 0), (19, 1), (18, 1), (14, 0), (15, 1), (14, 1), (16, 8), (17, 8), (16, 9)).dots("m", (18, 10), (18, 11), (17, 12))
legs(g, 13, (9, 11, 12, 13), 17, (-3, -1, 2, 4))
add("ant_mage", g, EANT + "Q:element=3 q:element=1")

g = G(28)
g.ell(6.4, 16.4, 6, 5.6, "A"); bands(g, 6.4, 16.4, 4, .05); g.ell(6.4, 16.8, 2.8, 2.8, "e").ell(6.4, 16.8, 1.4, 1.4, "E")
g.ell(13, 17.4, 2.4, 3, "T").ell(19.4, 11, 7.2, 6.8, "H").ell(18.6, 8.6, 5.6, 4, "h")                       # a head full of thoughts
g.path("j", (14, 8), (16, 7), (17, 9), (19, 7), (21, 9), (23, 7)).path("j", (16, 5), (18, 6), (20, 5), (22, 6)).path("j", (14, 11), (17, 11), (19, 10))
g.dots("E", (22, 12), (23, 12), (22, 13), (23, 13), (25, 11), (25, 12), (19, 13), (20, 13), (24, 15), (21, 16)).dots("m", (23, 18), (25, 17), (24, 18))
g.path("a", (21, 4), (23, 1), (26, 0)).path("a", (17, 4), (16, 1), (13, 0)).path("a", (24, 6), (26, 4), (27, 4)).dots("E", (27, 0), (26, 1), (12, 0), (13, 1), (27, 5)).dots("1", (10, 2), (9, 6), (27, 8), (11, 5), (25, 2))
legs(g, 20, (11, 13, 14, 15), 25)
add("hive_oracle", g, EANT + "h:chitin=4 j:element=3 1:element=3@0.6~")

g = G(28)
g.ell(6.4, 13.6, 6.2, 5.8, "A"); bands(g, 6.4, 13.6, 4, .05)
g.poly([(1, 10), (4, 6), (9, 6), (12, 10), (9, 12), (3, 12)], "S").path("z", (6, 6), (6, 12)).path("z", (9, 7), (9, 12)).ell(13.6, 13.4, 3, 3.6, "T").ell(18.6, 9.6, 4.4, 4.2, "H").poly([(14, 8), (16, 4), (22, 4), (24, 7)], "S").dots("z", (18, 5), (18, 6), (21, 6))
g.dots("o", (20, 9), (21, 9), (20, 10)).path("a", (20, 4), (21, 1), (24, 0)).path("a", (17, 4), (17, 1)).dots("m", (22, 12), (22, 13), (20, 14), (20, 13))
g.tube("T", [(15, 15), (19, 17)], 1.6).tube("T", [(16, 13), (22, 15)], 1.4)
g.poly([(19, 13), (27.6, 13), (27.6, 18), (25, 20), (21, 18)], "S").poly([(16, 16), (24, 17), (24, 23), (21, 26), (17, 22)], "S").dots("p", (27, 14), (27, 16), (26, 19), (24, 18), (24, 20), (23, 24), (24, 22), (21, 26)).path("z", (19, 18), (21, 24)).path("z", (22, 14), (24, 18))
legs(g, 17, (9, 11, 13), 25, (-5, -1, 1))
add("tunnel_architect", g, EANT + "p:iron=4")

g = G(20)                                                   # carries its sting high over its back
g.tube("A", [(6.6, 13), (3, 11), (2.6, 6)], 2.4, 1.8).path("A", (3, 4), (5, 2), (7, 2)).path("A", (3, 3), (5, 1), (7, 1)).dots("s", (6, 15), (6, 14), (6, 11), (5, 13), (3, 13), (4, 9), (1, 9), (2, 9), (3, 9), (2, 6), (3, 6), (1, 6))
g.path("P", (8, 1), (10, 2), (12, 4)).path("P", (8, 2), (10, 3), (12, 5)).dots("v", (13, 6), (13, 8), (12, 6)).dots("g", (5, 11), (2, 7))
g.ell(10.4, 12.6, 1.8, 1.9, "T").ell(14.4, 11, 2.9, 2.7, "H").path("a", (16, 8), (17, 7), (19, 7)).dots("o", (16, 10), (16, 11)).dots("m", (17, 13), (18, 14), (17, 15)).dots("g", (13, 9))
legs(g, 14, (8, 10, 11, 12), 18, (-2, 0, 2, 4))
add("ant_stinger", g, EANT + "v:venom=4")

g = G(28)
g.tube("A", [(12, 17), (6, 18), (3, 13), (4.6, 7.4), (9, 5)], 3.6, 2.4)
for p in ((8, 21), (8, 20), (8, 19), (8, 18), (8, 17), (8, 16), (8, 15), (4, 20), (5, 18), (6, 17), (3, 19), (0, 14), (1, 14), (3, 14), (5, 13), (2, 14), (4, 13), (1, 9), (2, 9), (4, 9), (5, 10), (3, 9)): g.px(*p, "s")
g.poly([(9, 3), (12, 2.4), (27, 9.4), (11, 7.4)], "P").path("M", (12, 7), (18, 8), (26, 10)).dots("v", (27, 10), (27, 12), (26, 9), (24, 9), (27, 15)).dots("I", (10, 4), (10, 5), (10, 6), (11, 4), (11, 5), (11, 6))
g.ell(15, 16.6, 3, 3.4, "T").ell(20, 15, 4, 3.8, "H").poly([(16, 13), (19, 10.6), (23, 12), (20, 13.4)], "I").poly([(12, 14), (14, 12), (17, 13), (16, 17)], "I")
g.dots("y", (21, 15), (22, 15)).path("a", (23, 12), (25, 12), (27, 13)).path("m", (23, 17), (25, 18), (25, 20)).path("m", (22, 18), (23, 20))
legs(g, 19, (12, 14, 16, 18), 25)
add("venom_lancer", g, EANT + "v:venom=4")

g = G(32)
legs(g, 21, (8, 13, 18, 22), 29, (-4, -2, 1, 3), thick=3)
g.ell(9.5, 18, 9.2, 7, "A"); bands(g, 9.5, 18, 5, .04)
g.ell(19, 17.6, 5.4, 6.4, "T").ell(25.4, 17, 6, 7, "H").poly([(20, 14), (23, 8.6), (30, 10), (31, 16), (26, 13)], "I").poly([(19, 19), (22, 25), (29, 24), (26, 21)], "I")
g.rect(2, 9, 18, 5, "S").rect(4, 6, 6, 4, "S").rect(12, 4, 7, 6, "S")                                    # battlements on its back
for x in (2, 6): g.rect(x + 2, 4, 2, 2, "S")
for x in (12, 15, 18): g.rect(x, 2, 1 if x == 18 else 2, 2, "S")
g.path("z", (2, 11), (19, 11)).dots("z", (5, 9), (10, 9), (15, 9), (7, 10), (12, 10), (17, 10), (4, 12), (9, 12), (14, 12), (3, 13), (13, 13)).rect(14, 6, 2, 3, "k").dots("k", (6, 7), (6, 8)).path("w", (15, 1), (15, 0)).rows(16, 0, "rrr\nrr.")
g.poly([(0, 14), (21, 14), (19, 17), (3, 17)], "I").dots("P", (3, 16), (7, 16), (11, 16), (15, 16), (19, 16), (24, 7), (28, 8), (31, 11))
g.dots("y", (27, 16), (28, 16), (28, 17)).path("m", (29, 21), (31, 23), (30, 26)).path("m", (26, 23), (27, 26), (29, 27)).path("M", (28, 21), (30, 23)).path("a", (27, 9), (28, 5), (31, 4)).path("a", (24, 8), (24, 4))
add("siege_ant", g, EANT + "k:#17131f r:red=3 w:wood")

g = G(32)
g.poly([(18, 14), (2, 5), (0, 0), (8, 0), (20, 9)], "V").poly([(19, 13), (10, 4), (12, -1), (17, 0), (21, 9)], "v").poly([(18, 15), (1, 11), (0, 7), (6, 7), (18, 12)], "v").path("n", (18, 12), (9, 5), (2, 1)).path("n", (19, 11), (14, 4), (13, 0)).path("n", (17, 14), (8, 10), (2, 8))
g.ell(9, 19.6, 8.8, 8.8, "A"); bands(g, 9, 19.6, 5, .035, first=2)
for x, y in ((6, 15), (11, 15), (3, 20), (8.5, 20), (14, 20), (6, 25), (11.4, 25)): g.ell(x, y, 2, 2.2, "e").ell(x, y, 1.2, 1.3, "E").dots("W", (round(x - .3), round(y - .5)))   # brood cells that glow
g.ell(20, 17, 3.2, 4, "T").rows(18, 15, "YY.YY\n.YYY.\n..E..").ell(26, 12.4, 4.2, 4.2, "H").dots("E", (27, 12), (28, 12), (27, 11), (29, 14)).dots("m", (29, 15), (30, 16), (30, 17), (29, 18), (27, 16), (27, 17))
g.rows(21, 3, """
Y...Y...Y.
Y.Y.Y.Y.Y.
YYYyYyYYY.
YYYYYYYYYY
.YyYEYyYY.
.YYYYYYYY.
""").path("a", (28, 4), (30, 1), (31, 1)).path("a", (22, 4), (20, 1), (21, 0))
legs(g, 20, (18, 20, 22), 29, (-3, 0, 4)); g.path("l", (17, 22), (14, 26), (15, 29)).path("l", (23, 18), (28, 21), (29, 29), (30, 29))
add("hive_empress", g, EANT.replace("y:#ffd84a", "y:red=3") + "Y:gold=3 v:white=3@0.72 V:white=2@0.72 n:white=4@0.85")

# ================================================================ orcs
SECTION[0] = "orcs"
ORC = ("O:orc A:orc H:orc 9:orc e:orc=1 d:orc=1 0:#1d1a24 y:#ffd24a w:bone=4 W:bone=2 k:#1f1a29 K:dark h:hair-1 L:leather l:leather=1 b:leather=1 B:gold i:iron I:iron-1 j:iron=1 "
       "F:tan f:tan=1 r:red=2 R:red n:red=1 P:earth+1 p:earth c:cloth C:cloth-1 g:gold G:gold=1 v:#120c1c V:purple-1 E:element=4 D:element=3 q:element=3@0.4~ z:white Z:white-1 t:bone x:#ffffff ")


def figure(g, cx, y, w, t, leg, body="D", arm="A", hand="H", legs_="L", foot="b", bow=1.5, thick=2.0, gap=1.2, waist=.72):
    """A standing figure from the shoulders down. y: shoulders, w: half the width, t: length of the body, leg: length of the legs."""
    m = g.w - 1
    for s in (-1, 1):
        g.tube(legs_, [(cx + s * w * .42, y + t - 1), (cx + s * w * .5, y + t + leg - 1)], thick * .95, thick * .8)
        g.rect(round(cx + s * w * .5 - thick + (s > 0) * .4), round(y + t + leg - 1), round(thick * 2), 2, foot)
    g.poly([(cx - w - .4, y - 1), (cx - w * waist - .9, y + t + .6), (cx + w * waist + .9, y + t + .6), (cx + w + .4, y - 1)], "0")
    for s in (-1, 1):
        g.tube(arm, [(cx + s * (w + gap), y + .6), (cx + s * (w + gap + bow), y + t * .55), (cx + s * (w + gap + bow * .8), y + t)], thick, thick * .8)
        g.ell(cx + s * (w + gap + bow * .8), y + t + 1, thick * .95, thick * .85, hand)
    g.poly([(cx - w + .4, y - 1), (cx - w * waist, y + t + .6), (cx + w * waist, y + t + .6), (cx + w - .4, y - 1)], body)
    return g


add("orc", """
......kkkk......
.....kOOOOk.....
....OOOOOOOO....
....OOOOOOOO....
...eOOyoOOyoe...
....OOOOeOOO....
....wOdddddw....
.AAAwwOOOOwwAAA.
AAAA0LLLLLL0AAAA
AAAA0OOOOOO0AAAA
AAA.0OOOOOO0.AAA
AAA.0bbBBbb0.AAA
HHH..LLLLLL..HHH
.....LL..LL.....
.....OO..OO.....
....bbb..bbb....
""", ORC, hand=[16, 14])

add("orc_raider", """
.....w..ii..w.......
.....wwiiiiww.......
......iiiiii........
.....iiiiiiii.......
....iiiiiiiiii......
....eOyoOOyoOe......
.....rOOeOOrO.......
.....wOdddddw.......
.FFF.wwOOOOww.FFF...
FFFFFLLLLLLLLFFFFF..
fFfFf0LOOOOL0fFfFf..
AAAA.0LLOOLL0.AAAA..
AAA..0OLLLLO0..AAA..
iii..0bbBBbb0..iii..
HHH...LLLLLL...HHH..
......LLLLLL........
......LL..LL........
......FF..FF........
.....bbb..bbb.......
""", ORC, hand=[17, 15])

add("orc_shaman", """
...r....z....r......
..rz...rzr...zr.....
...rz..rzr..zr......
....FFFFFFFFFF......
...FFkwwwwwwkFF.....
...FOOOOOOOOOOF.....
...FeOEEOOEEOeF.....
....FzzOeOOzzF......
....wwOddddOww......
...FFwOOOOOOwFF.....
..FFFFFttttFFFFF....
..FfFPPtPPtPPFfF....
..AAPPPPtttPPPAA....
..AA.PPPPPPPP.AA....
..AA.bbttttbb.AA....
..HH.PPPPPPPP.HH....
.....PpPPpPPp.......
.....p.PP.pP........
......OO..OO........
""", ORC, hand=[16, 16])

ORCHEAD = """
....OOOOOOOO....
..OOOOOOOOOOOO..
.OOOOOOOOOOOOOO.
.OkkkkOOOOkkkkO.
eOOkyyOOOOyykOOe
eOOOyoOOOOoyOOOe
.OOOOOOeeOOOOOO.
.OwOOdddddddOwO.
.wwOdddddddddww.
.wwwOOOOOOOOwww.
...OOOOOOOOOO...
"""
SMALLORC = """
...OOOOOO...
..OOOOOOOO..
.OOOOOOOOOO.
eOkyoOOOyokOe
.OOOOOeOOOO.
.OwdddddddwO
.wwOOOOOOOww
..OOOOOOOO..
"""
g = G(28)
figure(g, 13.5, 11, 6.4, 8, 5, body="O", legs_="P", foot="b", thick=2.9, gap=1.6, bow=1.8)
g.rows(7, 3, SMALLORC.replace("yo", "xx").replace("k", "k"))
g.rows(10, 0, "...RR...\n..RRRR..\n..RRRR..\n...RR...").path("r", (9, 6), (11, 8)).path("r", (18, 6), (16, 8)).path("r", (9, 12), (12, 15), (10, 18)).path("r", (18, 12), (15, 15), (17, 18)).path("i", (8, 11), (13, 14), (19, 17)).path("j", (9, 11), (14, 14), (20, 17))
g.twin(lambda t: t.rect(2, 17, 4, 3, "i").rect(3, 16, 2, 1, "w").rect(2, 18, 4, 1, "j")).rect(9, 19, 10, 2, "L").dots("B", (13, 19), (14, 19), (13, 20), (14, 20))
add("orc_berserker", g, ORC.replace("x:#ffffff", "x:#ff5a38"), hand=[23, 20])

g = G(28)
g.rect(20, 0, 1, 14, "l").poly([(21, 0), (27.6, 1), (26, 4), (27.6, 7.6), (21, 8)], "R").rows(22, 2, "ttt\ntkt\n.t.")
g.poly([(8, 11), (2, 24), (25, 24), (19, 11)], "F")
figure(g, 13.5, 11, 5.6, 8, 5, body="i", legs_="L", foot="b", thick=2.6, gap=1.6)
g.twin(lambda t: t.ell(6, 11.4, 3.8, 2.6, "F").poly([(3, 11), (2, 5), (6, 10)], "w").poly([(6, 10), (6.6, 5.6), (9, 10)], "w").rect(3, 18, 3, 1, "B"))
g.rows(7, 3, SMALLORC).rows(8, 0, "...hhhhh...\n..hhhhhhh..\n.hhhhhhhhh.\n.h.......h.").rect(8, 18, 11, 2, "L").rows(11, 17, "ttttt\ntktkt\n.ttt.").dots("B", (13, 13), (14, 13), (13, 12), (14, 12)).path("k", (9, 14), (18, 14))
add("orc_chieftain", g, ORC, hand=[22, 20])

g = G(28)
g.poly([(13.5, 9), (6, 14), (3, 26), (24, 26), (21, 14)], "P").twin(lambda t: t.tube("P", [(8, 14), (4, 16), (2.4, 12)], 2.4, 2).ell(2.6, 10, 1.6, 1.7, "H").dots("p", (6, 25), (10, 25), (12, 25)))
g.rows(7, 5, SMALLORC.replace("yo", "EE").replace("k", "O"))
g.twin(lambda t: t.path("w", (9, 5), (7, 3), (7, 0)).path("w", (7, 3), (4, 2), (3, 0)).path("W", (9, 6), (6, 4)))
g.rows(7, 3, "...FFFFFFF...\n..FFkFFFkFF..\n.FFFFFFFFFFF.").rows(10, 14, "t.t..t.t\n.tttttt.\n..tEEt..\n...tt...").path("z", (13, 19), (13, 25)).path("z", (14, 19), (14, 25)).dots("r", (12, 20), (15, 20), (12, 23), (15, 23))
for x, y, s in ((0, 2, 0), (23, 3, 1), (23, 18, 1), (0, 19, 0)): g.rows(x, y, ["DDD..\nExE..\nDDD..\n.qq..\n..qq.", "..DDD\n..ExE\n..DDD\n..qq.\n.qq.."][s].replace("x", "D"))
add("orc_spiritcaller", g, ORC + "t:bone ", hand=[24, 11])

g = G(32)                                                   # upright, calm, in fine plate; the hair is long and white
g.poly([(10, 13), (5, 29), (26, 29), (21, 13)], "c").poly([(9, 5), (7, 18), (10, 22), (12, 10)], "z").poly([(22, 5), (24, 18), (21, 22), (19, 10)], "z")
figure(g, 15.5, 13, 5.4, 9, 7, body="J", arm="J", hand="H", legs_="J", foot="j", thick=2.3, gap=1.3, bow=.8, waist=.66)
g.twin(lambda t: t.ell(8.6, 13, 3.2, 2.4, "J").path("g", (6, 14), (8, 15), (11, 14)).rect(6, 20, 4, 1, "g").rect(11, 25, 4, 1, "g"))
g.rows(10, 4, "...OOOOOO...\n..OOOOOOOO..\n..OOOOOOOO..\n.eOkyOOykOe.\n..OOOeeOOO..\n..OOOOOOOO..\n..wOddddOw..\n...OOOOOO...").rows(10, 1, "....zzzz....\n..zzzzzzzz..\n.zzzzzzzzzz.\n.zzz....zzz.\n.zz......zz.\n.zg......gz.")
g.poly([(13, 21), (18, 21), (18, 29), (15.5, 30.6), (13, 29)], "c").rect(11, 21, 10, 1, "g").rows(12, 14, "g......g\n.gg..gg.\n..gEEg..\n...gg...").rows(14, 24, "gg.g\n.gg.\ng.gg")
add("high_orc", g, ORC + "J:steel ", hand=[24, 23])

g = G(32)
for x, s in ((4, 1), (27, -1)):
    g.rect(x, 0, 1, 14, "l").poly([(x, 1), (x - 4 * s, 2), (x - 3 * s, 5), (x - 4 * s, 9), (x, 9)] if s > 0 else [(x + 1, 1), (x + 5, 2), (x + 4, 5), (x + 5, 9), (x + 1, 9)], "R")
brute(g, body="i", arm="A", hand="H", leg="L")
g.twin(lambda t: t.ell(6, 11, 5, 3.4, "I").poly([(2, 10), (0, 3), (5, 9)], "w").poly([(5, 9), (5, 3.4), (8.6, 9)], "w").rect(1, 20, 6, 2, "i").rect(1, 21, 6, 1, "j").rect(8, 28, 6, 2, "b"))
g.ell(15.5, 9, 7.4, 5.4, "0").rows(8, 3, ORCHEAD).rows(10, 0, "...hhhhhh...\n..hhhhhhhh..\n.hhhhhhhhhh.\nhhh......hhh").rows(12, 0, "..BB..BB").rows(9, 23, "tttttttttttttt\n.tkt.tkkt.tkt.\n.ttt.tttt.ttt.").rect(8, 21, 16, 2, "L").path("k", (15, 15), (15, 20)).dots("B", (12, 17), (19, 17), (12, 20), (19, 20))
add("orc_warchief", g, ORC, hand=[27, 25])

g = G(40)
g.poly([(9, 14), (1, 26), (0, 39), (39, 39), (38, 26), (30, 14)], "R").twin(lambda t: t.path("n", (4, 24), (3, 38)).path("n", (8, 22), (8, 38)).dots(".", (2, 39), (5, 39), (6, 39), (9, 39)))
brute(g, 0.4, 2.8, 1.235, body="K", arm="A", hand="i", leg="K")
g.twin(lambda t: t.ell(7, 15, 6.4, 4.4, "K").path("g", (1, 17), (7, 19), (13, 17)).poly([(2, 13), (-1, 3), (6, 11)], "w").poly([(6, 11), (5, 2), (10, 10)], "w").poly([(10, 11), (11, 5), (13.4, 11)], "w").rect(2, 24, 8, 4, "K").rect(2, 24, 8, 1, "g").rect(10, 36, 9, 3, "K").rect(11, 32, 6, 1, "g"))
g.ell(19.5, 12, 9, 7, "0").rows(12, 5, ORCHEAD.replace("y", "x")).rows(11, 0, """
w......ww......w..
ww....wwww....ww..
.ww..wwggww..ww...
.gwwgwgEEgwgwwg...
.ggggggEEgggggg...
.GgGgGggggGgGgG...
""".replace("ww......w..", "ww......w.."))
g.rows(13, 20, "g............g\ngg.ttttttt..gg\n.ggtkktkkt.gg.\n..gtkktkktgg..\n...tttktttg...\n....tktkt.....").rect(10, 28, 20, 2, "g").rows(16, 27, ".gggggg.\ngREEEERg\ngREEEERg\n.gggggg.").poly([(16, 31), (24, 31), (22, 38), (18, 38)], "R")
add("orc_overlord", g, ORC.replace("x:#ffffff", "x:#ff6a3c"), hand=[34, 33])

# ================================================================ more peoples. They wear the same outfits as humans.
SECTION[0] = "people"
NOBEARD = {k: v for k, v in HAIR.items() if "beard" not in k}
SLIM = """
.....SSSSSS.....
{0}
{1}
{2}
{3}
.....SSssSS.....
......NNNN......
....AUUUUUUA....
....A.UUUU.A....
....A.UUUU.A....
....AUUUUUUA....
....HPPPPPPH....
.....PP..PP.....
.....BB..BB.....
"""


def folk(id, rows, hairs, skin, extra="", y=4, **more):
    person(id, rows, y, hairs, 2, legend=BODY.replace(":skin", ":" + skin) + extra, body=id, hand=[13, 14], **more)


# High elves: long ears that point upwards, a golden circlet. Wood elves: ears to the side, leaves and paint.
folk("high_elf", SLIM.format(".e...SSSSSS...e.", ".ee..SSgSSS..ee.", "..eeSSoSSoSee...", "...eSSSSSSSe...."), {k: NOBEARD[k] for k in ("long", "ponytail", "braid", "bob", "short")}, "skin", "g:gold=4 ")
folk("wood_elf", SLIM.format("......SSSSS.....", "ee..SSSSSSSS..ee", ".eeeSSoSSoSeee..", "...eSmSSSSmSe..."), {k: NOBEARD[k] for k in ("braid", "curls", "ponytail", "short", "crest", "bun")}, "skin", "m:green=2 ")
folk("dark_elf", SLIM.format("..e..SSSSSS..e..", "..ee.SSSSSS.ee..", "...eSSySSySe....", "....eSSSSSSe...."), {k: NOBEARD[k] for k in ("long", "short", "crest", "bob", "ponytail")}, "dark_elf_skin", "y:#ffb8f0 ")
folk("snow_elf", SLIM.format("..e..SSSSSS..e..", "..ee.SSSSSS.ee..", "...eSSbSSbSe....", "....SpSSSSpS...."), {k: NOBEARD[k] for k in ("long", "bun", "braid", "curls", "short")}, "snow_skin", "b:#3c78c8 p:pink=4 ")
# Dark and snow elves are known by their pale hair.
for id, slot in (("dark_elf", "pale_hair"), ("snow_elf", "pale_hair")):
    for l in SPRITES[id]["layers"]:
        if l.get("tint") == "hair": l["tint"] = slot

CATHAIR = {k: v for k, v in NOBEARD.items() if k in ("short", "bob", "ponytail", "crest", "braid")}
folk("catfolk", """
..F..........F..
..FF.SSSSSS.FF..
..FeFSSSSSSFeF..
...FSSgSSgSSF...
.w..SSSnnSSS..w.
...w.SwwwwS.w...
......SSSS......
FF..AUUUUUUA....
FF..AUUUUUUA....
.Ff.AUUUUUUA....
.Ff.AUUUUUUA....
..FfHPPPPPPH....
...FFPP..PP.....
.....SS..SS.....
""", {"none": "." * 16, **CATHAIR}, "catfur", "F:catfur f:catfur=1 g:#8ce060 n:pink=2 w:white=4 e:pink=3 ")
folk("wolfkin", """
..FF........FF..
..FFFSSSSSSFFF..
..FeFSSSSSSFeF..
...FSSgSSgSSF...
...SSSSSSSSSS...
...SSLLLLnnS....
....SLLLLLL.....
.FF.AUUUUUUA....
FFFfAUUUUUUA....
FFFfAUUUUUUA....
FFf.AUUUUUUA....
LFf.HPPPPPPH....
.L...PP..PP.....
.....SSS.SSS....
""", {"none": "." * 16, "short": HAIR["short"], "crest": HAIR["crest"], "curls": HAIR["curls"]}, "pelt", "F:pelt f:pelt=1 g:#ffc840 n:#1f1a29 L:pelt+1 e:pink=2 ")
folk("lizardfolk", """
.....CSSSSS.....
...CCSSSSSSS....
..CC.SSSSSSSS...
...CSSyoSSyoS...
....SSSSSSSSnSn.
....SLLLLLLLLLL.
.....kwkwkwkw...
....AUUUUUUA....
....AUUUUUUA....
S...AUUUUUUA....
SS..AUUUUUUA....
.SS.HPPPPPPH....
.SSSSPP..PP.....
..SSfSSS.SSS....
""", {"none": "." * 16}, "lizard", "C:lizard=1 f:lizard=1 y:#ffd84a L:lizard+1 n:#1f1a29 k:#3c2028 w:bone=4 ")

# ================================================================ wolves, bears and spiders
SECTION[0] = "beasts"
BEAST = ("F:pelt G:pelt H:pelt D:pelt-1 L:pelt+1 l:pelt+1 d:pelt=1 s:pelt=0 T:pelt e:pink=2 n:#1f1a29 y:#ffc840 r:#ff5038 w:bone=4 W:bone=2 k:#17131f 0:#1d1a24 "
         "i:iron I:iron-1 g:gold E:element=4 a:element=3 b:element=2 q:element=3@0.4~ x:#ffffff o:flame=4~ O:flame=3~ h:flame=2~ j:flame=2@0.5~ m:gore=1 M:red=2 ")

def canine(g, k=1.0, dx=0, dy=0, mane=True, ear=1.0):
    """A wolf in side view for a canvas of 28 pixels."""
    P = lambda *ps: [(dx + x * k, dy + y * k) for x, y in ps]
    R = lambda x, y: (round(dx + x * k), round(dy + y * k))
    E = lambda x, y, rx, ry, c: g.ell(dx + x * k, dy + y * k, rx * k, ry * k, c)
    g.tube("D", P((10.4, 16), (9.6, 20), (11.4, 24)), 1.9 * k, 1 * k).tube("D", P((20, 14), (21.4, 19), (21, 24)), 1.8 * k, k)
    g.tube("T", P((6, 12), (2.4, 14), (1.4, 19)), 2.2 * k, 1.1 * k)
    E(13, 13, 7, 4.2, "F"); E(8, 13.6, 4.4, 4.4, "G")
    g.tube("G", P((7.4, 15), (5.6, 19), (7.4, 24)), 2.2 * k, 1.1 * k).tube("F", P((17, 15), (17, 24)), 2 * k, 1.1 * k)
    if mane:
        E(17.4, 12, 4.6, 5.4, "F")
        for x, y in ((13, 8.6), (15, 7), (17, 5.4), (12, 10), (10, 9.6)): g.poly(P((x - 2, y + 2.4), (x - 2.4, y - 1.4), (x + 1.6, y + 1)), "D")
    g.tube("H", P((17.4, 11), (21, 8)), 3.4 * k, 2.8 * k); E(21.6, 7.4, 3.3, 2.9, "H")
    g.poly(P((22, 5.8), (27.8, 8.4), (27.4, 10), (22, 11)), "H").poly(P((22, 10.2), (26.6, 10), (25, 11.8), (21, 12)), "L")
    for x, c in ((18.8, "D"), (21.6, "H")): g.poly(P((x, 5.6), (x + .4, 1.4 - ear), (x + 2.8, 5.2)), c)
    x, y = R(22.4, 6.6); g.rows(x, y, "yk")
    x, y = R(27.4, 8.2); g.px(x, y, "n")
    for t in (23.4, 25, 26.4): g.px(*R(t, 10.4), "w")
    for fx, c in ((6.4, "G"), (16.2, "F"), (10.6, "D"), (20.4, "D")):
        x, y = R(fx, 24); g.rect(x, y, round(3 * k), max(1, round(1.2 * k)), c).px(x + round(3 * k), y + max(1, round(1.2 * k)) - 1, "w")
    return P, R


g = G(20); canine(g, .7, .2, .8, mane=False)
g.poly([(9, 8), (12, 5), (15, 9), (13, 13), (10, 12)], "L").dots("D", (9, 6), (10, 5), (11, 4), (12, 4))
add("wolf", g, BEAST)

g = G(24); canine(g, .86, 0, .6)
g.path("s", (14, 13), (17, 15)).path("s", (13, 14), (16, 16)).dots("r", (19, 6))
add("dire_wolf", g, BEAST)

g = G(24); canine(g, .84, .4, .8, mane=False, ear=1.6)
for x, y in ((0, 10), (1, 8), (3, 7), (0, 20), (4, 22), (9, 22), (14, 23), (19, 22), (2, 23), (7, 6)): g.px(x, y, "u")
g.dots("E", (19, 6), (20, 6)).swap("k", "S")
add("shadow_wolf", g, BEAST.replace(":pelt", ":shade") + "u:shade=2@0.5~ S:shade E:ember=4 y:ember=4 ", outline="#0b0814")

g = G(28); canine(g, 1, 0, .6)
g.ell(17.4, 13, 4.6, 6, "L").poly([(12, 9), (15, 4), (19, 6), (22, 13), (18, 19), (14, 17)], "L").tube("H", [(18, 11), (21, 8)], 3, 2.8).ell(21.6, 8, 3.3, 2.9, "H").poly([(22, 6.4), (27.8, 9), (27.4, 10.6), (22, 11.6)], "H").rows(22, 7, "yk").px(27, 9, "n").dots("w", (23, 11), (25, 11), (26, 11)).poly([(18.8, 6.2), (19.2, 1), (21.6, 5.8)], "D").poly([(21.6, 6.2), (22, 1), (24.4, 5.8)], "H")
g.path("s", (24, 6), (22, 10)).path("s", (8, 12), (11, 14)).path("s", (8, 14), (11, 16)).dots("d", (14, 8), (13, 12), (16, 16), (19, 17), (15, 13), (17, 9))
add("alpha_wolf", g, BEAST)

g = G(28); canine(g, 1, 0, 1)
g.swap("T", ".")
g.tube("h", [(6, 13), (2, 11), (2, 6)], 2, .6).tube("O", [(6, 13), (3, 11), (2, 8)], 1, .4)
for x, y, h in ((9, 10, 5), (12, 9, 7), (15, 7, 7), (18, 5, 6), (6, 12, 4)): g.poly([(x - 2, y + 1), (x - 1.6, y - h), (x + .4, y - h * .4), (x + 2, y + 1)], "h").poly([(x - 1, y + 1), (x - .8, y - h * .5), (x + 1, y + 1)], "O")
g.path("O", (9, 14), (12, 16), (15, 14)).path("h", (11, 16), (12, 18)).path("O", (17, 17), (18, 20)).path("o", (6, 18), (7, 21)).dots("o", (22, 8), (23, 8), (24, 11), (26, 11), (25, 12)).dots("O", (27, 12), (26, 13), (24, 13)).dots("j", (0, 4), (4, 4), (10, 1), (16, 0), (27, 15)).poly([(20, 5), (17, 2), (16, -1), (21, 3)], "W")
add("hellhound", g, BEAST.replace(":pelt", ":dark"))

g = G(28); canine(g, 1, 0, .6)
for x, y, h, l in ((9, 10, 6, -2), (12, 9.6, 7, -1.6), (15, 8, 7, -1.4), (6, 12, 4, -2)): crystal(g, x, y, h, 1.3, l, "a", "b", "E")
g.path("a", (8, 14), (11, 13), (14, 15)).path("a", (17, 13), (19, 16)).dots("E", (22, 7), (7, 22), (17, 22), (1, 18), (2, 16)).dots("q", (27, 12), (26, 13), (27, 14), (25, 14), (0, 23), (3, 5), (24, 22), (13, 20))
add("winter_wolf", g, BEAST.replace("F:pelt G:pelt H:pelt", "F:white G:white H:white").replace("D:pelt-1", "D:white-1").replace("L:pelt+1", "L:white+1").replace("T:pelt", "T:white"))

g = G(32)
# it wears the moon like a mane
arc_ = [(17 + 13 * math.cos(math.pi * t), 13 + 12 * math.sin(math.pi * t)) for t in np.linspace(.62, 1.5, 30)]
for x, y in arc_: g.ell(x, y, 1.3, 1.3, "M")
canine(g, 1.12, 0, 3.6, ear=1.6)
g.swap("y", "E").path("E", (9, 17), (12, 19), (16, 17)).path("E", (18, 21), (20, 18)).dots("x", (7, 16), (14, 14), (19, 24), (11, 22), (21, 13), (8, 26), (4, 20), (23, 25), (16, 20)).dots("E", (30, 16), (29, 17), (31, 18)).dots("x", (2, 5), (28, 3), (6, 1), (30, 9), (25, 1))
g.poly([(24, 13), (30, 14), (28, 17), (23, 17)], "m").dots("w", (25, 14), (27, 14), (29, 15), (25, 16), (27, 16))
add("moon_devourer", g, BEAST.replace(":pelt", ":shade").replace("d:shade=1", "d:shade=1") + "M:white=4~ u:white=3@0.18~ q:white=3@0.12~ E:ember=4 ")


def ursine(g, k=1.0, dx=0, dy=0):
    """A bear in side view for a canvas of 28 pixels: high shoulders, low head, thick legs."""
    P = lambda *ps: [(dx + x * k, dy + y * k) for x, y in ps]
    R = lambda x, y: (round(dx + x * k), round(dy + y * k))
    E = lambda x, y, rx, ry, c, **o: g.ell(dx + x * k, dy + y * k, rx * k, ry * k, c, **o)
    g.tube("D", P((10.6, 17), (11, 23)), 2.7 * k, 2.2 * k).tube("D", P((20, 16), (20.6, 23)), 2.6 * k, 2.1 * k)
    E(10.4, 13.6, 8.4, 6.8, "F"); E(17, 11.6, 6, 6.8, "F"); E(7, 15.4, 5, 5.6, "G")
    g.tube("G", P((6.4, 18), (5.6, 23.4)), 2.8 * k, 2.3 * k).tube("F", P((16, 16), (15.8, 23.4)), 2.8 * k, 2.3 * k)
    E(22, 11.6, 4.4, 4.2, "H"); g.poly(P((22.6, 10.4), (27.4, 12.4), (27.2, 15), (22, 15.6)), "L")
    E(19.6, 7.8, 1.7, 1.7, "H"); E(22.6, 7.2, 1.7, 1.7, "H"); g.px(*R(22.4, 7.2), "e")
    x, y = R(23.4, 10.6); g.px(x, y, "k").px(x, y - 1, "d")
    x, y = R(27, 12.4); g.dots("n", (x, y), (x - 1, y))
    g.px(*R(25.6, 14.8), "w").px(*R(24, 15), "w")
    for fx, c in ((3.6, "G"), (13.8, "F"), (9.4, "D"), (19, "D")):
        x, y = R(fx, 24); n = round(4.6 * k); g.rect(x, y, n, round(1.6 * k), c).dots("w", *[(x + n - i * 2, y + round(1.6 * k) - 1) for i in range(2)])
    return P, R


BEAR = BEAST.replace(":pelt", ":fur")
g = G(20); ursine(g, .7, 0, .6)
add("bear", g, BEAR)
g = G(24); ursine(g, .85, 0, .6)
for x, y in ((6, 7), (9, 5), (12, 4), (15, 3)): g.poly([(x - 1.6, y + 2), (x - 1.4, y - 2), (x + 1.8, y + 1.4)], "d")
g.path("w", (13, 9), (15, 12), (17, 11), (17, 8)).path("w", (14, 9), (16, 11)).dots("w", (21, 13), (21, 14), (19, 13), (19, 14)).px(20, 9, "r")
add("cave_bear", g, BEAR)
g = G(28); ursine(g, 1, 0, .6)
g.poly([(5, 9), (9, 6), (14, 5), (14, 13), (9, 15), (4, 14)], "i").poly([(13, 5), (18, 4), (22, 7), (20, 14), (14, 14)], "I").path("0", (14, 5), (14, 13)).path("0", (9, 6), (9, 14)).path("g", (4, 14), (9, 15), (14, 14), (20, 14)).dots("g", (11, 8), (16, 7), (6, 11), (18, 11)).poly([(20, 8), (24, 7.4), (26, 11), (23, 11), (21, 11)], "i").dots("r", (24, 11)).rect(3, 20, 6, 3, "i").rect(13, 20, 6, 3, "i").rect(3, 22, 6, 1, "g").rect(13, 22, 6, 1, "g")
for x, y in ((7, 7), (12, 5), (17, 4)): g.poly([(x - 1, y + 1), (x, y - 3), (x + 1.6, y + 1)], "w")
add("armored_bear", g, BEAR)
g = G(32)
g.poly([(3, 13), (7, 4), (10, 7), (14, 0), (18, 5), (21, 3), (23, 12)], "S").poly([(12, 4), (14, 0), (16.4, 4), (14.6, 5), (14, 7)], "x").poly([(6, 6), (7, 4), (9, 6.4), (7.4, 7)], "x").poly([(19.6, 4.6), (21, 3), (22, 6)], "x")
ursine(g, 1.14, 0, 2.4)
for x, y, rx in ((8, 9, 5), (15, 7, 4), (4, 13, 2)): g.ell(x, y, rx, 1.4, "p")
g.rows(4, 2, "..v..\n.vvv.\n.vvv.\nvvvvv\n..W..").rows(9, 3, ".v.\nvvv\nvvv\n.W.").ell(9, 17, 4, 3, "S", only="FG").ell(18, 14, 3, 3.4, "S", only="F").path("E", (8, 16), (10, 18), (9, 20)).path("E", (17, 13), (19, 15)).dots("E", (27, 14))
g.rows(20, 4, "g.g.g.g\ngggEggg\nggggggg").path("d", (12, 15), (13, 20))
add("mountain_king_bear", g, BEAR + "S:stone p:green=2 v:green-1 W:wood=1 ")

# ---- spiders
SPI = "A:shade H:shade L:shade=2 J:shade=3 m:bone=3 M:bone=4 r:red=4 R:red=2 w:bone=4 W:white=3@0.8~ k:#17131f v:venom=3 u:shade=2@0.4~ g:gold E:element=4 e:element=3 0:#1d1a24 i:iron t:purple=4 "


def spider_legs(g, cx, cy, reach, c="L", joint="J", thick=1, lift=1.0):
    """Eight legs that spread like a fan, with the knees outside."""
    k = reach / 9
    for s in (-1, 1):
        for pts in (((2.6, -2), (6, -6), (8, -4)), ((3, 0), (7, -2), (9, 0)), ((3, 1), (7, 3), (8, 6.4)), ((2.6, 2), (5, 6), (6, 10))):
            q = [(round(cx + s * x * k), round(cy + y * k * (lift if y < 0 else 1))) for x, y in pts]
            for t in range(thick): g.path(c, *[(x - s * t, y) for x, y in q])
            g.dots(joint, q[1])
    return g


g = G(16)
spider_legs(g, 7.5, 7, 7)
g.ell(7.5, 10, 2.8, 3.4, "A").ell(7.5, 5.4, 1.8, 1.8, "H").dots("r", (7, 4), (8, 4), (6, 5), (9, 5)).dots("m", (7, 9), (8, 10))
add("spider", g, SPI.replace("A:shade H:shade L:shade=2 J:shade=3", "A:shade+1 H:shade+1 L:shade=3 J:shade=4"))
g = G(24)
spider_legs(g, 11.5, 11, 11.4, thick=2, lift=1.1)
g.ell(11.5, 15.4, 3, 4.8, "A").ell(11.5, 9, 3, 3, "H").dots("r", (9, 8), (10, 7), (13, 7), (14, 8), (10, 9), (13, 9)).dots("w", (10, 12), (10, 13), (13, 12), (13, 13)).path("k", (9, 14), (14, 14)).path("k", (9, 17), (14, 17)).path("J", (11, 6), (12, 6))
add("huntsman_spider", g, SPI.replace(":shade", ":fur"))
g = G(24)
g.path("W", (0, 0), (11, 11), (23, 0)).path("W", (0, 12), (23, 12)).path("W", (11, 0), (11, 23)).path("W", (0, 23), (11, 12), (23, 23)).path("W", (4, 11), (6, 6), (11, 4), (17, 6), (19, 11), (17, 17), (11, 19), (6, 17), (4, 11))
spider_legs(g, 11.5, 11, 9.4)
g.ell(11.5, 14.6, 4.6, 5, "A").ell(11.5, 7.6, 2.4, 2.2, "H").dots("r", (10, 7), (13, 7), (11, 6), (12, 6)).path("M", (9, 12), (11, 14), (12, 14), (14, 12)).path("M", (9, 16), (11, 17), (12, 17), (14, 16)).dots("M", (11, 20), (12, 21), (11, 22))
add("web_weaver", g, SPI)
g = G(28)
spider_legs(g, 13.5, 13, 13, c="U", joint="M")
g.ell(13.5, 18, 5.6, 6.4, "U").ell(13.5, 18, 4.4, 5, "a").ell(13.5, 10, 3.6, 3.4, "H").dots("E", (11, 9), (12, 8), (15, 8), (16, 9), (12, 10), (15, 10)).path("J", (9, 14), (11, 12)).path("J", (18, 14), (16, 12)).dots("J", (13, 16), (14, 18), (12, 20), (15, 21), (8, 18), (19, 19), (13, 24)).dots("w", (12, 13), (15, 13))
add("veil_spider", g, SPI + "a:shade=2@0.6~ U:shade=4@0.75~ J:shade=4 E:ember=4 ")
g = G(28)
spider_legs(g, 13.5, 13, 13.6, thick=2)
g.ell(13.5, 18, 8, 8, "A").ell(13.5, 8.4, 3.8, 3.4, "H").dots("r", (11, 7), (12, 6), (15, 6), (16, 7), (12, 8), (15, 8), (13, 5), (14, 5)).dots("w", (12, 11), (12, 12), (15, 11), (15, 12))
for x, y in ((9, 16), (13, 14), (18, 16), (11, 20), (16, 20), (13, 23), (8, 21), (19, 21)): g.ell(x, y, 1.6, 1.6, "M").px(x, y, "m")
for x, y in ((2, 25), (25, 25), (25, 1), (2, 1)): g.ell(x, y, 1.2, 1.1, "H").dots("L", (x - 2, y - 1), (x + 2, y - 1), (x - 2, y + 1), (x + 2, y + 1)).px(x, y, "r")
add("brood_mother", g, SPI)

# A weaver in armour on the body of a great spider.
g = G(32)
spider_legs(g, 15.5, 21, 14.6, thick=2, lift=.9)
g.ell(15.5, 25, 7.4, 5.6, "A").poly([(12, 23), (15.5, 21), (19, 23), (17, 28), (14, 28)], "R").dots("g", (15, 24), (16, 25), (15, 26), (16, 27))
g.poly([(11, 10), (12, 20), (19, 20), (20, 10)], "i").tube("i", [(10, 11), (7, 14), (9, 17)], 1.6, 1.3).tube("i", [(21, 11), (24, 14), (22, 17)], 1.6, 1.3).ell(9.4, 17.6, 1.1, 1.1, "S").ell(21.6, 17.6, 1.1, 1.1, "S").twin(lambda t: t.ell(10.4, 10.6, 2.6, 1.9, "i").poly([(8, 10), (6, 5), (10.6, 8.6)], "i").path("g", (8, 12), (11, 12)))
g.path("g", (12, 12), (15, 15), (16, 15), (19, 12)).rect(12, 18, 8, 1, "g").path("W", (9, 18), (12, 20), (19, 20), (22, 18)).dots("w", (11, 19), (20, 19))
g.poly([(11, 2), (9, 12), (12, 12), (12, 5)], "h").poly([(20, 2), (22, 12), (19, 12), (19, 5)], "h").ell(15.5, 5.6, 3.6, 4.2, "S").poly([(11, 5), (12, 1), (19, 1), (20, 5), (15.5, 3.4)], "h").rows(12, 0, "g..gg..g\ngg.gg.gg").dots("k", (14, 6), (17, 6)).dots("r", (14, 5), (17, 5), (15, 3), (16, 3))
add("arachne", g, SPI + "S:snow_skin s:snow_skin=1 h:pale_hair W:white=4 i:dark+1 ", hand=[21, 17])

# ================================================================ demons and angels
SECTION[0] = "demons"
DEM = ("S:demon A:demon H:demon D:demon-1 d:demon=1 s:demon=0 W:demon=1 b:demon=3 0:#1d1a24 k:#17131f h:bone=3 j:bone=2 t:bone=4 y:#ffe060 r:#ff5038 R:red n:red=1 V:purple-1 v:purple=1 P:purple "
       "K:dark i:dark+1 g:gold G:gold=1 E:ember=4 e:ember=3 q:ember=3@0.4~ o:flame=4~ O:flame=3~ f:flame=2~ F:flame=2@0.5~ x:#ffffff L:leather l:leather=1 z:pale_hair m:gore=1 c:hair-1 ")


def front(g, f):
    """Draws something in front of what is there, with a dark line around it."""
    t = G(g.w, g.h)
    f(t)
    for y in range(g.h):
        for x in range(g.w):
            if t.a[y][x] == "." and g.a[y][x] != "." and any(0 <= x + a < g.w and 0 <= y + b < g.h and t.a[y + b][x + a] != "." for a, b in ((1, 0), (-1, 0), (0, 1), (0, -1))): g.a[y][x] = "0"
    for y in range(g.h):
        for x in range(g.w):
            if t.a[y][x] != ".": g.a[y][x] = t.a[y][x]
    return g


def bat_wings(g, root, wrist, tips, c="W", bone="b", claw="h"):
    """Two leathery wings."""
    def one(t):
        t.poly([root, wrist, *tips], c)
        for p in tips: t.path(bone, wrist and (round(wrist[0]), round(wrist[1])), (round(p[0]), round(p[1])))
        t.path(bone, (round(root[0]), round(root[1])), (round(wrist[0]), round(wrist[1]))).px(round(wrist[0]), round(wrist[1]) - 1, claw)
    return g.twin(one)


g = G(16)
bat_wings(g, (6, 9), (2.6, 4), [(0, 6), (1, 10), (4, 11)])
front(g, lambda t: t.rows(3, 1, """
h........h
hh.SSSS.hh
.SSSSSSSS.
SSyoSSyoSS
.SSSSSSSS.
..SktktS..
...SSSS...
..ASSSSA..
..ASSSSA..
..H.LL.H..
...S..S...
..SS..SS..
"""))
g.path("A", (11, 12), (13, 13), (14, 11), (14, 10)).dots("h", (13, 9), (15, 9), (14, 9))
add("imp", g, DEM.replace("y:#ffe060", "y:#ffe060 o:#17131f"), hand=[12, 10])

g = G(24)
bat_wings(g, (8, 10), (3.4, 3), [(0, 6), (0, 12), (3, 16), (7, 17)])
front(g, lambda t: figure(t, 11.5, 10, 4, 6, 5, body="S", legs_="S", foot="s", thick=1.8, gap=1, bow=1.2))
g.rows(6, 2, """
h..........h
hh........hh
.hhSSSSSShh.
..SSSSSSSS..
..SkySSykS..
..SSSSSSSS..
...SktktS...
....SSSS....
""").rect(8, 16, 8, 2, "L").dots("g", (11, 16), (12, 16)).path("d", (9, 11), (11, 13), (12, 13), (14, 11)).path("A", (15, 17), (19, 19), (21, 17), (21, 14)).dots("h", (20, 13), (22, 13), (21, 12))
add("fiend", g, DEM, hand=[18, 17])

# A lady of the night court: closed dark robe, small horns, folded wings.
g = G(24)
bat_wings(g, (9, 11), (4.4, 6), [(2, 9), (2, 13), (5, 16)])
front(g, lambda t: t.poly([(9.6, 10), (8.6, 15), (5, 22.6), (18, 22.6), (14.6, 15), (13.6, 10)], "V").rect(8, 3, 8, 8, "S")).tube("V", [(9, 11), (7.6, 14), (10, 16)], 1.3, 1.1).tube("V", [(14.4, 11), (15.8, 14), (13, 16)], 1.3, 1.1).dots("S", (11, 16), (12, 16))
g.rows(7, 1, """
..h....h..
.hh.cc.hh.
..cccccc..
.cccccccc.
.ccSSSScc.
.cSoSSoSc.
.cSSSSSSc.
.cc.SS.cc.
.cc....cc.
.cc....cc.
..c....c..
""").path("P", (11, 11), (10, 14)).path("g", (9, 10), (11, 11), (12, 11), (14, 10)).path("P", (11, 18), (9, 22)).path("v", (13, 17), (15, 22)).path("g", (5, 22), (18, 22)).path("D", (17, 20), (20, 20), (21, 18)).dots("D", (20, 17), (22, 17), (21, 16))
add("succubus", g, DEM + "o:#ff70a0 ", hand=[13, 16])

g = G(28)
brute(g, 0, 1, .875, body="S", arm="A", hand="H", leg="D")
g.ell(13.5, 7.6, 5, 4.6, "0").rows(8, 4, "...SSSSSS...\n..SSSSSSSS..\n.SkkSSSSkkS.\n.SkySSSSykS.\n..SSSddSSS..\n..tSddddSt..\n...dttttd...\n....SSSS....")
g.twin(lambda t: t.tube("h", [(9, 6), (4, 5), (2, 1)], 1.8, .7).path("j", (8, 7), (4, 6)).rect(8, 24, 4, 3, "s").rect(2, 18, 4, 2, "K").px(3, 18, "g").ell(5, 11, 3, 1.8, "K"))
g.path("e", (10, 13), (13, 16), (10, 19)).path("e", (17, 13), (14, 16), (17, 19)).rect(7, 20, 14, 2, "L").rows(11, 19, "ttttt\ntktkt\n.ttt.")
add("horned_demon", g, DEM, hand=[23, 22])

g = G(28)                                                   # a horse of smoke and fire
g.tube("F", [(6, 12), (2, 12), (0, 7)], 2, .8).tube("f", [(6, 12), (3, 12), (1, 8)], 1.4, .5)
g.tube("i", [(9.6, 16), (10.6, 20), (9, 25)], 1.8, .9).tube("i", [(18.6, 15), (20.6, 20), (20, 25)], 1.7, .9)
g.ell(12, 13.6, 7.4, 4.3, "K").ell(8, 13.4, 4.4, 4.6, "K").ell(17, 13, 4, 4.8, "K")
g.tube("K", [(6.4, 15), (5, 20), (6.4, 25)], 2.1, .9).tube("K", [(17, 16), (16.4, 25)], 1.9, .9).tube("K", [(17, 12), (20.4, 7), (21, 5)], 3, 2.2).poly([(20, 2.6), (23, 3), (27.6, 9), (26.6, 11.6), (24, 11), (20, 7)], "K").poly([(20, 3.4), (20.4, 0), (22.6, 3)], "K")
for x, y, h in ((18, 2, 4), (16, 5, 5), (14.4, 8, 4), (12.6, 9.6, 3)): g.poly([(x - 2.6, y - h * .4), (x - 1, y + 4), (x + 2.4, y + 3)], "f").poly([(x - 1.4, y), (x, y + 3.4), (x + 1.6, y + 2.6)], "O")
g.dots("r", (23, 5), (24, 5)).dots("o", (27, 10), (26, 12), (27, 13)).dots("F", (27, 15), (25, 14)).path("f", (10, 12), (13, 14), (15, 12)).path("f", (7, 14), (8, 16))
for x in (4, 8, 15, 19): g.rect(x, 25, 4, 1, "s").dots("f", (x, 24), (x + 3, 24)).dots("F", (x - 1, 23), (x + 4, 23))
add("nightmare", g, DEM.replace("s:demon=0", "s:dark=0"))

g = G(32)
bat_wings(g, (12, 13), (5, 4), [(0, 7), (0, 14), (3, 19), (8, 21)])
front(g, lambda t: t.poly([(12.4, 13), (11, 19), (5, 30.6), (26, 30.6), (20, 19), (18.6, 13)], "V").rect(12, 4, 8, 9, "S").tube("V", [(12, 14), (9, 18), (6.6, 15)], 1.8, 1.6).tube("V", [(19, 14), (22, 18), (24.4, 15)], 1.8, 1.6)).poly([(14.6, 20), (13, 30.6), (18, 30.6), (16.4, 20)], "P").tube("V", [(12, 14), (9, 18), (6.6, 15)], 1.8, 1.6).tube("V", [(19, 14), (22, 18), (24.4, 15)], 1.8, 1.6).ell(6.2, 13, 1.2, 1.3, "S").ell(24.8, 13, 1.2, 1.3, "S")
g.rows(10, 3, """
...cccccc...
..cccccccc..
..ccSSSScc..
..cSoSSoSc..
..cSSSSSSc..
.ccSSSSSScc.
.cc..SS..cc.
.cc......cc.
.cc......cc.
.cc......cc.
..c......c..
""").rows(10, 0, "h...g..g...h\nhh.gg.Eg.ghh\n.hggggggggh.".replace("gg.Eg.g", "g.gEEg.")).path("g", (12, 13), (15, 16), (16, 16), (19, 13)).path("g", (5, 30), (26, 30)).path("g", (14, 20), (13, 29)).path("g", (17, 20), (18, 29)).dots("E", (15, 17), (16, 17), (15, 18), (16, 18))
for x, y in ((6, 9), (25, 9)): g.ell(x, y, 2.2, 2.2, "q").ell(x, y, 1.1, 1.1, "E")
g.dots("q", (3, 24), (28, 24), (4, 28), (27, 27), (2, 21), (29, 20)).dots("y", (9, 26), (22, 27), (12, 24), (20, 24), (8, 29))
add("dream_sovereign", g, DEM + "o:#ff70a0 ", hand=[25, 14])

g = G(32)
bat_wings(g, (9, 12), (4, 2), [(0, 3), (0, 11), (1, 18), (5, 21)])
front(g, lambda t: brute(t, 1.2, 2, .92, body="S", arm="A", hand="H", leg="D"))
g.ell(15.5, 9.6, 6, 5.2, "0").rows(9, 5, "...SSSSSSSS...\n..SSSSSSSSSS..\n.SkkkSSSSkkkS.\n.SkyyOSSOyykS.\n..SSSSddSSSS..\n..SSkkkkkkSS..\n..StktkktktS..\n...SkktktkS...\n....SSSSSS....".replace("O", "k"))
g.twin(lambda t: t.tube("h", [(11, 7), (6, 6), (4, 1)], 2, .7).tube("h", [(12, 5), (10, 2), (11, -1)], 1.2, .5).path("j", (10, 8), (6, 7)).ell(6, 13, 4, 2.6, "K").poly([(3, 13), (1, 8), (5, 11)], "K").path("g", (3, 14), (9, 14)).rect(3, 20, 5, 3, "K").rect(3, 20, 5, 1, "g").rect(8, 28, 6, 3, "K"))
g.path("O", (12, 16), (15, 19), (12, 23)).path("O", (19, 16), (16, 19), (19, 23)).ell(15.5, 19, 1.6, 1.8, "o").rect(8, 23, 16, 2, "L").rows(12, 22, SKULL7.replace("b", "t")).rect(12, 28, 8, 1, "n")
add("greater_demon", g, DEM, hand=[26, 25])

g = G(40)
bat_wings(g, (13, 16), (6, 3), [(1, 1), (0, 10), (0, 19), (3, 27), (9, 29)])
for x, h in ((3, 7), (8, 10), (31, 10), (36, 7), (19, 5)): g.poly([(x - 3, 40), (x - 1, 40 - h), (x + .6, 40 - h * .5), (x + 3, 40)], "f").poly([(x - 1.4, 40), (x, 40 - h * .5), (x + 1.6, 40)], "O")
front(g, lambda t: brute(t, 2.4, 4.4, 1.1, body="S", arm="A", hand="H", leg="K"))
g.ell(19.5, 13, 7, 6, "0").rows(12, 7, """
....SSSSSSSS....
..SSSSSSSSSSSS..
.SSSSSSSSSSSSSS.
.SkkkkSSSSkkkkS.
.SkooOSSSSOookS.
..SSSSSddSSSSS..
..SSSkkkkkkSSS..
..SktktkktktkS..
..SSkkkkkkkkSS..
...SStkttktSS...
.....SSSSSS.....
""")
g.twin(lambda t: t.tube("h", [(14, 9), (8, 9), (4, 4), (6, -1)], 2.4, .8).tube("h", [(15, 7), (13, 3), (14, -1)], 1.5, .6).path("j", (13, 11), (8, 11), (5, 7)).ell(7.6, 17, 5, 3.2, "K").poly([(4, 16), (1, 9), (7, 14)], "K").poly([(8, 15), (8, 9), (11.6, 14.6)], "K").path("g", (3, 19), (8, 20), (12, 18)).rect(4, 26, 6, 4, "K").rect(4, 26, 6, 1, "g").rect(11, 35, 7, 4, "K").rect(11, 35, 7, 1, "g"))
g.rows(14, 5, "g..g....g..g\ngg.gg..gg.gg\n.gggOEEOggg.").path("O", (15, 21), (19, 25), (15, 30)).path("O", (24, 21), (20, 25), (24, 30)).ell(19.5, 25, 2.6, 2.8, "f").ell(19.5, 25, 1.6, 1.8, "o").rect(10, 30, 20, 3, "K").rect(10, 30, 20, 1, "g").rows(16, 29, SKULL7.replace("b", "t")).poly([(15, 33), (25, 33), (22, 39), (18, 39)], "R")
add("archdemon", g, DEM, hand=[34, 32])

# ---- angels
SECTION[0] = "angels"
ANG = ("S:skin+1 s:skin=2 H:hair d:hair=1 W:white Q:white+1 w:white=2 V:white-1 g:gold G:gold=1 y:gold=4 J:steel C:cloth D:cloth-1 0:#1d1a24 k:#17131f h:gold=4@0.8~ e:element=3 E:element=4 q:element=3@0.4~ x:#ffffff X:#ffffff@0.7~ "
       "l:#fff2b0@0.35~ L:#fff2b0@0.7~ K:dark i:dark+1 f:dark-1 F:dark+1 o:flame=3 O:flame=4 r:red=3 b:#3c78c8 N:blue ")


def feathers(g, root, top, tips, c="W", c2="V", reach=1.0):
    """Two feathered wings: every feather is a long leaf from the bone of the wing to a tip."""
    def one(t):
        for i, p in enumerate(tips):
            k = i / max(1, len(tips) - 1)
            a = (top[0] + (root[0] - top[0]) * k, top[1] + (root[1] - top[1]) * k)
            dx, dy = p[0] - a[0], p[1] - a[1]
            n = max(1e-3, math.hypot(dx, dy))
            ox, oy = -dy / n * 1.5 * reach, dx / n * 1.5 * reach
            mid = (a[0] + dx * .55, a[1] + dy * .55)
            t.poly([(a[0] + ox, a[1] + oy), (mid[0] + ox * 1.2, mid[1] + oy * 1.2), p, (mid[0] - ox * 1.2, mid[1] - oy * 1.2), (a[0] - ox, a[1] - oy)], c2 if i % 2 else c)
        t.tube(c, [root, top], 1.6 * reach, 1.3 * reach)
    return g.twin(one)


HALO = "..hhhh..\nhh....hh\n..hhhh.."
HEAD = "..HHHH..\n.HHHHHH.\n.HSSSSH.\n.SkSSkS.\n.SSSSSS.\n..SSSS.."
g = G(16)
feathers(g, (6, 8), (3, 6), [(0, 5), (0, 9), (2, 12)], reach=.8)
g.rows(4, 0, HALO).rows(4, 3, HEAD.replace("k", "b")).rows(4, 9, "..WWWW..\n.WWWWWW.\n.SWggWS.\n.WWWWWW.\n.WWWWWW.\n..S..S..")
add("lesser_angel", g, ANG, hand=[11, 11])

g = G(24)
feathers(g, (9, 11), (5, 5), [(1, 2), (0, 7), (0, 12), (2, 17), (5, 20)])
g.poly([(9, 11), (7, 22.6), (16, 22.6), (14, 11)], "W").tube("W", [(8.6, 12), (7.4, 15.6)], 1.4, 1.2).tube("W", [(14.4, 12), (15.6, 15.6)], 1.4, 1.2).dots("S", (7, 17), (16, 17), (7, 18), (16, 18)).rect(9, 15, 6, 1, "g").path("C", (11, 12), (11, 21)).path("C", (12, 12), (12, 21)).path("g", (7, 22), (16, 22))
g.rows(8, 0, HALO).rows(8, 4, HEAD.replace("k", "b")).dots("H", (8, 8), (15, 8), (8, 9), (15, 9), (8, 7), (15, 7))
add("angel", g, ANG, hand=[16, 17])

g = G(28)
feathers(g, (11, 12), (6, 4), [(2, 0), (0, 5), (0, 11), (1, 17), (4, 21), (7, 23)])
figure(g, 13.5, 12, 4.4, 7, 6, body="J", arm="J", hand="S", legs_="J", foot="g", thick=1.9, gap=1, bow=1)
g.twin(lambda t: t.ell(8, 12, 2.7, 2, "g").poly([(9, 7), (6, 2), (10.4, 5)], "g")).poly([(10, 19), (17, 19), (18, 25), (9, 25)], "C").rect(9, 19, 9, 1, "g").path("g", (10, 12), (13, 15), (14, 15), (17, 12)).dots("y", (13, 16), (14, 16))
g.rows(9, 4, "..JJJJJJ..\n.JJJggJJJ.\n.JJggggJJ.\n.JbbJJbbJ.".replace("b", "S") + "\n.JSkSSkSJ.\n.JJSSSSJJ.\n...SSSS...").rows(10, 0, HALO)
add("battle_angel", g, ANG, hand=[19, 20])

g = G(28)
feathers(g, (11, 11), (7, 3), [(4, -1), (1, 1), (0, 6), (0, 11), (2, 15)]); feathers(g, (11, 15), (6, 15), [(1, 17), (1, 21), (4, 24), (7, 25)], reach=.9)
g.poly([(9.6, 12), (7, 26.6), (20, 26.6), (17.4, 12)], "W").twin(lambda t: t.tube("W", [(9, 13), (7, 17)], 1.7, 1.4).ell(7, 19, 1.2, 1.3, "S").rect(6, 17, 3, 1, "g").path("C", (11, 17), (9, 26)).ell(9, 12.4, 2.2, 1.6, "g"))
g.path("g", (10, 12), (13, 16), (14, 16), (17, 12)).rect(10, 17, 8, 1, "g").path("g", (7, 26), (20, 26)).dots("E", (13, 14), (14, 14)).poly([(12, 18), (15, 18), (16, 26), (11, 26)], "Q")
g.rows(10, 5, HEAD.replace("k", "b")).dots("H", (10, 9), (17, 9), (10, 10), (17, 10), (10, 8), (17, 8), (10, 11), (17, 11)).rows(9, 0, "...h..h...\n.h.hLLh.h.\n.hhhhhhhh.\nh........h\n.hhhhhhhh.").dots("g", (12, 7), (15, 7), (13, 7), (14, 7))
add("archangel", g, ANG, hand=[20, 19])

g = G(28)
feathers(g, (11, 12), (6, 4), [(2, 0), (0, 5), (0, 11), (1, 17), (4, 21), (7, 23)], "K", "f")
g.poly([(9.6, 12), (7, 26.6), (20, 26.6), (17.4, 12)], "f").twin(lambda t: t.tube("K", [(9, 13), (7, 17)], 1.7, 1.4).ell(7, 19, 1.2, 1.3, "S").ell(9, 12.4, 2.4, 1.8, "i").dots(".", (9, 26), (12, 26)))
g.path("r", (11, 13), (13, 17), (12, 21), (13, 25)).path("G", (10, 12), (13, 15), (14, 15), (17, 12)).rect(10, 17, 8, 1, "G").rows(10, 5, HEAD.replace("k", "r")).dots("H", (10, 9), (17, 9), (10, 10), (17, 10), (10, 8), (17, 8), (10, 11), (17, 11))
g.rows(10, 0, "..GG.G..\nGG....G.\n...GG...").dots("K", (3, 24), (24, 21), (1, 21), (23, 26), (5, 26))
add("fallen_angel", g, ANG.replace("H:hair d:hair=1", "H:pale_hair d:pale_hair=1"), hand=[20, 19])

# Wheels within wheels, set with eyes, carried by wings.
g = G(32)
feathers(g, (12, 14), (7, 6), [(4, 0), (1, 3), (0, 9), (0, 15), (2, 20)]); feathers(g, (12, 19), (7, 22), [(1, 22), (2, 27), (6, 31), (10, 31)], reach=.9)
def wheel(rx, ry, tilt, c, c2, n):
    at = lambda a: (15.5 + rx * math.cos(a) * math.cos(tilt) - ry * math.sin(a) * math.sin(tilt), 16 + rx * math.cos(a) * math.sin(tilt) + ry * math.sin(a) * math.cos(tilt))
    for r, ch in ((1.8, "0"), (.9, c)):
        for i in range(140): g.ell(*at(i / 140 * math.tau), r, r, ch)
    for i in range(n):
        x, y = at(i / n * math.tau + .3)
        g.dots("x", (round(x), round(y)), (round(x) + 1, round(y))).px(round(x), round(y), c2)


wheel(10.6, 4, .75, "G", "b", 4); wheel(10.6, 4, -.75, "y", "b", 4); wheel(11.4, 11.4, 0, "g", "b", 8)
g.ell(15.5, 16, 5.8, 4.8, "0")
g.ell(15.5, 16, 5, 4, "Q").ell(15.5, 16, 3, 3, "e").ell(15.5, 16, 1.5, 1.8, "k").dots("x", (14, 14), (15, 14)).path("g", (11, 14), (15, 12), (16, 12), (20, 14)).path("g", (11, 18), (15, 20), (16, 20), (20, 18))
for x, y in ((15, 0), (4, 13), (27, 13), (15, 30)): g.dots("L", (x, y), (x + 1, y), (x, y + 1), (x + 1, y + 1))
add("throne_angel", g, ANG)

g = G(40)
for i in range(20): rays_ = i * math.tau / 20; g.path("l" if i % 2 else "L", (round(19.5 + 9 * math.cos(rays_)), round(9 + 9 * math.sin(rays_))), (round(19.5 + (13 if i % 2 else 11) * math.cos(rays_)), round(9 + (13 if i % 2 else 11) * math.sin(rays_))))
feathers(g, (16, 14), (11, 4), [(8, -1), (4, -1), (1, 4), (0, 10), (3, 14)], "Q", "W", 1.2); feathers(g, (16, 18), (8, 15), [(1, 13), (0, 19), (1, 25), (5, 28)], "W", "V", 1.2); feathers(g, (16, 23), (9, 25), [(2, 29), (3, 35), (8, 39), (12, 38)], "Q", "W", 1.2)
g.poly([(15, 15), (13, 25), (9, 38.6), (30, 38.6), (26, 25), (24, 15)], "W").poly([(17, 26), (15, 38.6), (24, 38.6), (22, 26)], "g").poly([(18, 27), (17, 38.6), (22, 38.6), (21, 27)], "Q")
g.twin(lambda t: t.tube("W", [(14.4, 17), (11.4, 21), (13, 25)], 2.1, 1.7).ell(14, 26, 1.4, 1.3, "S").ell(14, 16, 3, 2.2, "g").rect(11, 23, 4, 1, "g").path("C", (15, 27), (12, 38)))
g.path("g", (15, 16), (19, 20), (20, 20), (24, 16)).rect(15, 24, 10, 1, "g").rows(17, 19, "..EE..\n.ExxE.\nExxxxE\n.ExxE.\n..EE..").path("g", (9, 38), (30, 38))
g.rect(17, 10, 6, 7, "s")
g.rows(14, 6, "...HHHHHH...\n..HHHHHHHH..\n..HHSSSSHH..\n..HSbSSbSH..\n..HSSSSSSH..\n..HHSSSSHH..\n..HH.SS.HH..\n..HH....HH..\n...H....H...".replace("b", "O"))
g.rows(12, 0, "......yy........\n..y..yxxy..y....\n..yy.yxxy.yy....\n..gyyggggyyg....\n..gggggggggg....".replace("....\n", "\n")[:-4]).dots("O", (6, 7), (33, 7), (4, 20), (35, 20), (6, 32), (33, 32)).dots("o", (6, 8), (33, 8), (4, 21), (35, 21), (6, 33), (33, 33))
add("seraph", g, ANG, hand=[25, 26])

# ================================================================ spirits, plants, constructs, mimics
SECTION[0] = "spirits"
SPR = "0:element=0 S:element T:element-1 L:element=3 E:element=4 D:element=1 d:element=0 q:element=3@0.4~ Q:element=3@0.2~ x:#ffffff X:#ffffff@0.7~ k:#17131f g:gold W:element=3@0.7~ "


def wind(g, cx, y0, y1, r0, r1, c="S", dark="T", turns=2.2, phase=0.0):
    """A body of flowing matter: discs that grow or shrink along a wave, with bands."""
    for y in range(y0, y1 + 1):
        k = (y - y0) / max(1, y1 - y0)
        r = r0 + (r1 - r0) * k
        x = cx + math.sin(k * turns * math.pi + phase) * 1.6
        for i in range(round(x - r), round(x + r) + 1): g.px(i, y, dark if (y * 2 + i) % 7 < 2 else c)
    return g


g = G(16)
g.ell(7.5, 7, 6.6, 6.6, "Q").ell(7.5, 7.4, 4.4, 4.4, "S").poly([(4.4, 6), (6, 1), (8, 3), (10, .4), (11, 6)], "S").ell(7.5, 8, 2.6, 2.6, "E").ell(7.5, 8.2, 1.3, 1.3, "x").dots("q", (6, 13), (8, 14), (7, 15), (10, 13), (2, 3), (13, 4)).dots("L", (7, 12), (8, 12))
add("wisp", g, SPR)
g = G(20)
wind(g, 9.5, 12, 18, 3.6, 1, phase=.6)
g.ell(9.5, 9.6, 5.4, 4.6, "S").tube("S", [(4.6, 9), (2, 12), (3, 15)], 1.8, 1.3).tube("S", [(14.4, 9), (17, 12), (16, 15)], 1.8, 1.3).poly([(6, 5), (7, 0), (9.5, 3), (12, 0), (13, 5)], "S").ell(9.5, 5.4, 3.4, 3, "S").rows(7, 5, "xx.xx\nE...E").ell(9.5, 10, 2, 2, "E").px(9, 10, "x").px(10, 10, "x").dots("q", (1, 5), (17, 4), (4, 18), (15, 18))
add("elemental", g, SPR)
g = G(28)
g.ell(13.5, 14, 13.4, 13.4, "Q"); wind(g, 13.5, 18, 26, 5.4, 2, phase=.4)
g.tube("T", [(6.6, 11), (2.6, 14), (3, 20)], 2.8, 2.2).tube("T", [(20.4, 11), (24.4, 14), (24, 20)], 2.8, 2.2)
front(g, lambda t: t.ell(13.5, 13.4, 7, 6.4, "S"))
g.ell(3, 21.4, 2.6, 2.3, "T").ell(24, 21.4, 2.6, 2.3, "T").poly([(8, 7), (7, 0), (11, 4), (13.5, -1), (16, 4), (20, 0), (19, 7)], "T")
front(g, lambda t: t.ell(13.5, 7, 4.6, 3.8, "S"))
g.rows(10, 6, "xx....xx\n.xx..xx.").ell(13.5, 14, 3.2, 3.2, "L").ell(13.5, 14, 2, 2, "x").path("E", (7, 12), (9, 15), (8, 18)).path("E", (20, 12), (18, 15), (19, 18)).dots("E", (1, 8), (25, 7), (5, 25), (22, 25))
add("greater_elemental", g, SPR)
g = G(32)
g.ell(15.5, 15, 15.4, 14.6, "Q"); wind(g, 15.5, 20, 31, 6.4, 2.4, phase=.2)
g.poly([(9, 11), (3, 26), (9, 24), (12, 29), (15.5, 25), (19, 29), (22, 24), (28, 26), (22, 11)], "D")
front(g, lambda t: t.poly([(11, 11), (9, 23), (15.5, 26), (22, 23), (20, 11)], "S"))
g.tube("S", [(9, 12), (4, 15), (3, 9)], 2.4, 1.9).tube("S", [(22, 12), (27, 15), (28, 9)], 2.4, 1.9).twin(lambda t: t.ell(8.6, 11.6, 3.4, 2.3, "L").poly([(6, 11), (4, 5), (9, 9)], "L"))
for x in (3, 28): g.ell(x, 5.4, 2.6, 2.8, "L").ell(x, 5.4, 1.3, 1.5, "x")
front(g, lambda t: t.ell(15.5, 7, 4.2, 4.4, "S"))
g.poly([(11, 6), (10, 0), (13, 3), (15.5, -1), (18, 3), (21, 0), (20, 6)], "L").rows(12, 7, "xxx..xxx").path("E", (12, 13), (15, 16), (16, 16), (19, 13)).ell(15.5, 18, 2, 2.4, "E").ell(15.5, 18, 1, 1.4, "x")
add("spirit_lord", g, SPR)
g = G(40)
for r_, c in ((19.6, "Q"), (16, "Q")): g.ell(19.5, 18, r_, r_ * .96, c)
for i in range(8):
    a = i / 8 * math.tau + .2
    x, y = 19.5 + 17.8 * math.cos(a), 18 + 16.6 * math.sin(a)
    g.ell(x, y, 1.9, 1.9, "L").ell(x, y, .9, .9, "x")
wind(g, 19.5, 26, 39, 8, 3, phase=.2)
g.poly([(12, 14), (5, 28), (3, 37), (10, 33), (13, 39), (19.5, 33), (26, 39), (29, 33), (36, 37), (34, 28), (27, 14)], "D")
front(g, lambda t: t.poly([(14, 14), (11, 29), (19.5, 34), (28, 29), (25, 14)], "S"))
g.poly([(17.4, 20), (16, 31), (19.5, 33), (23, 31), (21.6, 20)], "L")
g.twin(lambda t: t.tube("T", [(12.6, 16), (7, 20), (6, 26)], 2.6, 2.1).ell(6, 27, 2.2, 2, "L").ell(11.4, 14.4, 4.4, 2.8, "L").poly([(8, 14), (4, 6), (12, 11)], "L").poly([(12, 12), (11, 6), (15, 11)], "L"))
front(g, lambda t: t.ell(19.5, 9.4, 4.8, 5, "S"))
g.poly([(14, 8), (12, 0), (15.6, 3.4), (17, -1), (19.5, 3), (22, -1), (23.4, 3.4), (27, 0), (25, 8), (19.5, 6)], "L").rows(16, 9, "xxx..xxx").dots("E", (19, 12), (20, 12)).path("E", (15, 16), (19, 20), (20, 20), (24, 16)).ell(19.5, 22, 2.4, 2.8, "E").ell(19.5, 22, 1.3, 1.7, "x")
add("spirit_monarch", g, SPR)

# ---- elementals: made of matter that floats together. Spirits: something with a face that is not quite there.
g = G(16)
g.ell(7.5, 8, 6.4, 6.2, "Q").poly([(7, 2), (11, 5), (10, 9), (5, 9), (4, 5)], "S").poly([(7, 2), (11, 5), (7.6, 6)], "L").rows(5, 6, "x..x").poly([(2, 9), (5, 11), (3, 13), (1, 11)], "T").poly([(12, 9), (14, 11), (12, 13), (10, 11)], "T").poly([(7, 11), (9, 12), (8, 15), (6, 13)], "T").dots("E", (3, 4), (13, 5), (9, 14))
add("elemental_mote", g, SPR)
g = G(32)
g.ell(15.5, 16, 15.4, 15, "Q")
for x, y, r_ in ((3.4, 10, 2.6), (27.6, 10, 2.6), (2.4, 20, 2.2), (28.6, 20, 2.2)): g.ell(x, y, r_, r_ * .9, "T").px(x - 1, y - 1, "L")
g.poly([(9, 22), (22, 22), (24, 30), (18, 28), (15.5, 31), (13, 28), (7, 30)], "D")
front(g, lambda t: t.poly([(7, 11), (24, 11), (22, 22), (18, 25), (13, 25), (9, 22)], "S"))
g.poly([(3, 9), (12, 9), (10, 15), (5, 15)], "T").poly([(28, 9), (19, 9), (21, 15), (26, 15)], "T").poly([(3, 9), (12, 9), (8, 11)], "L").poly([(28, 9), (19, 9), (23, 11)], "L")
g.tube("T", [(6, 15), (5, 20), (8, 23)], 2.2, 2.4).tube("T", [(25, 15), (26, 20), (23, 23)], 2.2, 2.4)
front(g, lambda t: t.ell(15.5, 7, 4.4, 4, "S"))
g.poly([(11, 5), (10, 0), (13, 2.6), (15.5, -1), (18, 2.6), (21, 0), (20, 5)], "g").rows(13, 6, "xx.xx").rows(13, 9, "ddddd").poly([(15.5, 13), (19, 17), (15.5, 21), (12, 17)], "E").poly([(15.5, 15), (17, 17), (15.5, 19), (14, 17)], "x").path("L", (10, 13), (12, 17), (11, 21)).path("L", (21, 13), (19, 17), (20, 21))
add("elemental_prince", g, SPR)
g = G(40)
g.ell(19.5, 19, 19.6, 19, "Q")
# The gate it came through stands open behind it.
for i in range(40):
    a = i / 40 * math.tau
    x, y = 19.5 + 17.4 * math.cos(a), 17.5 + 16.4 * math.sin(a)
    g.ell(x, y, 1.5, 1.5, "T" if i % 5 else "L")
for i in range(6):
    a = i / 6 * math.tau + .5
    g.ell(19.5 + 17.4 * math.cos(a), 17.5 + 16.4 * math.sin(a), 1, 1, "x")
g.poly([(12, 27), (27, 27), (31, 39), (24, 36), (19.5, 39), (15, 36), (8, 39)], "D")
front(g, lambda t: t.poly([(10, 14), (29, 14), (27, 26), (22, 31), (17, 31), (12, 26)], "S"))
g.twin(lambda t: t.poly([(5, 11), (15, 11), (13, 18), (7, 19)], "T").poly([(5, 11), (15, 11), (10, 13.4)], "L").tube("T", [(8, 19), (6, 25), (9, 30)], 2.8, 3.2).ell(9, 31, 3, 2.6, "S").px(8, 30, "L").poly([(6, 11), (4, 5), (9, 10)], "L"))
front(g, lambda t: t.ell(19.5, 9.6, 5.2, 4.8, "S"))
g.poly([(14, 7), (12, -1), (16, 3), (19.5, -2), (23, 3), (27, -1), (25, 7)], "g").rows(16, 9, "xxx.xxx\n.x...x.").rows(16, 12, "ddddddd").poly([(19.5, 16), (24, 21.5), (19.5, 27), (15, 21.5)], "E").poly([(19.5, 18.6), (22, 21.5), (19.5, 24.4), (17, 21.5)], "x").path("L", (13, 17), (15, 22), (14, 27)).path("L", (26, 17), (24, 22), (25, 27))
add("elemental_sovereign", g, SPR)
g = G(20)
g.ell(9.5, 10, 8.4, 9, "Q").poly([(5, 8), (3, 16), (6, 15), (7, 19), (9.5, 16), (12, 19), (13, 15), (16, 16), (14, 8)], "D")
front(g, lambda t: t.poly([(6, 8), (5.4, 14), (9.5, 16), (13.6, 14), (13, 8)], "S").ell(9.5, 6, 4.6, 4.4, "S"))
g.ell(9.5, 6.6, 3, 2.8, "w").rows(8, 6, "k..k") if False else g.ell(9.5, 6.6, 3, 2.8, "x").dots("D", (8, 6), (8, 7), (11, 6), (11, 7)).dots("L", (7, 3), (9, 2), (11, 3)).tube("S", [(5.6, 10), (3.6, 13)], 1.4, 1).tube("S", [(13.4, 10), (15.4, 13)], 1.4, 1).ell(9.5, 12, 1.3, 1.5, "E").px(9, 12, "x")
add("spirit", g, SPR)
g = G(28)
g.ell(13.5, 14, 13.2, 13.6, "Q")
for i in range(12):
    a = i / 12 * math.tau
    g.ell(13.5 + 8.4 * math.cos(a), 7.4 + 7.4 * math.sin(a), .8, .8, "L")
g.poly([(8, 11), (3, 24), (8, 22), (10, 27), (13.5, 23), (17, 27), (19, 22), (24, 24), (19, 11)], "D")
front(g, lambda t: t.poly([(9, 11), (7, 21), (13.5, 24), (20, 21), (18, 11)], "S"))
g.twin(lambda t: t.poly([(9, 11), (3, 15), (1, 21), (6, 20), (9, 17)], "T").path("L", (8, 12), (3, 16)))
front(g, lambda t: t.ell(13.5, 7.4, 5, 5, "S"))
g.ell(13.5, 8, 3.4, 3.4, "x").dots("D", (12, 7), (12, 8), (15, 7), (15, 8)).path("L", (11, 3), (13, 2), (16, 3)).path("E", (10, 13), (13, 16), (14, 16), (17, 13)).ell(13.5, 18, 1.7, 2, "E").ell(13.5, 18, .8, 1, "x")
add("high_spirit", g, SPR)

# The signs of the concepts, small enough to float above a head.
for id_, art in {
    "fire": "...x....\n..xx....\n..xxx.x.\n.xxLxxx.\n.xLLLxx.\n.xLELLx.\n..xEEx..",
    "water": "...x....\n...xx...\n..xLx...\n.xLLLx..\n.xLLEx..\n.xLEEx..\n..xxx...",
    "earth": "........\n...xx...\n..xLLx..\n.xLLLEx.\nxLLEEEEx\nxxxxxxxx",
    "wind": "..xxx...\n.x...x..\n.....x..\nxxxxx...\n........\nxxxxxxx.\n......x.\n....xx..",
    "light": "x..x..x.\n.x...x..\n..xxx...\nx.xLx.x.\n..xxx...\n.x...x..\nx..x..x.",
    "darkness": "..xxx...\n.xx.....\nxxx.....\nxxx.....\nxxxx..x.\n.xxxxx..\n..xxx...",
    "time": "xxxxxxx.\n.xLLLx..\n..xLx...\n...x....\n..x.x...\n.x.L.x..\nxxxxxxx.",
    "space": "x.....x.\n.x...x..\n..xxx...\n..xEx...\n..xxx...\n.x...x..\nx.....x.",
    "death": "..xxxx..\n.xxxxxx.\n.xdxxdx.\n.xxxxxx.\n..xddx..\n..xxxx..\n..x..x..",
    "growth": "xx...xx.\nxLx.xLx.\n.xLxLx..\n..xxx...\n...x....\n...x....\n..xxx...",
    "memory": ".xxxxxx.\n.xLLLLx.\n.xLxxLx.\n.xLxxLx.\n.xLLLLx.\n.xxxxxx.\n..xxxx..",
    "dreams": "..xxx...\n.xLLLxx.\nxLLLLLLx\n.xxxxxx.\n..x.....\n.....x..\n...x....",
    "hunger": "x.x.x.x.\nxxxxxxx.\n.ddddd..\n.ddddd..\nxxxxxxx.\nx.x.x.x.",
    "war": "x.....x.\nxx...xx.\n.xx.xx..\n..xxx...\n.xx.xx..\ngx...xg.\n.g...g..",
    "silence": "........\n.xxxxxx.\nx......x\nxxxxxxxx\nx.x.x..x\n.xxxxxx.",
    "luck": ".xx.xx..\nxLLxLLx.\nxLLxLLx.\n.xxxxx..\nxLLxLLx.\nxLLxLLx.\n.xx.xxx.",
}.items():
    add(f"concept_{id_}", G(10).rows(1, 1, art), SPR)

# ---- plants
SECTION[0] = "plants"
PLA = ("V:leaf U:leaf+1 u:leaf=1 v:leaf=4 B:bark b:bark=1 C:cap c:cap+1 m:cap=1 t:bone=4 T:bone=2 k:#17131f r:red=3 R:red=1 n:red=2 y:#ffe070 Y:#ffe070@0.5~ E:element=4 e:element=3 q:element=3@0.35~ w:linen W:linen=1 "
       "o:earth O:earth=1 g:gold x:#ffffff p:pink=4 P:pink=2 s:#d8c8f0@0.6~ G:green-1 0:#1d1a24 ")
add("seedling", """
....V......VV...
...VVV....VVVV..
...VVVu..VVVVV..
....VVu.uVVVu...
.....uu.uVuu....
......uVuu......
.....BBBBB......
....BBBBBBB.....
....BykBykB.....
....BBBBBBB.....
.....BBBBB......
.....b.b.b......
....bb.b.bb.....
""", PLA)
add("sporeling", """
.....CCCCC.....
...CCcwwCCCC...
..CCccwwCCCCC..
.CCCCCCCCCwwCC.
.CwwCCCCCCwwCC.
.CwwCCCCCCCCCC.
..mmmmmmmmmmm..
....wwwwwww....
....wkwwwkw....
...wwwwwwwww...
...w.wwwww.w...
.....wwwww.....
.....WW.WW.....
....WW...WW....
""", PLA)
g = G(24)
g.path("G", (6, 23), (3, 21), (0, 22)).path("G", (16, 23), (20, 21), (23, 22)).tube("G", [(11, 22), (8, 17), (12, 12), (12, 9)], 1.8, 1.4)
for pts in (((9, 20), (3, 17), (2, 20)), ((11, 20), (18, 17), (20, 20)), ((9, 16), (4, 12), (3, 14))): g.poly([pts[0], pts[1], pts[2]], "V")
g.ell(12.5, 6.6, 6.4, 5.6, "C").poly([(12, 6), (24, 2), (24, 12)], ".").poly([(9, 6.6), (21, 1.6), (20, 5), (12, 7)], "C").poly([(9, 7), (21, 12), (19, 9), (12, 7)], "C").poly([(10, 6.8), (18.4, 4), (18.4, 9.6)], "R")
g.dots("t", (13, 5), (15, 4), (17, 4), (19, 3), (13, 8), (15, 9), (17, 10), (19, 10), (14, 5), (16, 9)).dots("w", (7, 4), (9, 2), (6, 8), (10, 10), (8, 6)).path("V", (6, 2), (4, 0)).path("V", (5, 6), (1, 5)).rect(5, 22, 13, 2, "o")
add("snapvine", g, PLA)
g = G(20)
g.ell(9.5, 5, 7, 4.8, "V").ell(4.6, 7, 3.6, 3, "V").ell(14.6, 7, 3.6, 3, "V").tube("B", [(9.5, 8), (9.5, 15)], 3, 2.6).tube("B", [(7, 10), (3, 12), (2, 15)], 1.2, .8).tube("B", [(12, 10), (16, 12), (17, 15)], 1.2, .8).tube("B", [(8, 15), (6, 18)], 1.4, 1).tube("B", [(11, 15), (13, 18)], 1.4, 1)
g.dots("y", (8, 11), (11, 11)).dots("k", (8, 12), (11, 12), (9, 14), (10, 14)).dots("v", (6, 3), (9, 2), (12, 4), (4, 6)).dots("u", (8, 6), (13, 7), (6, 7), (15, 8))
add("treeling", g, PLA)
g = G(28)
for pts, r0 in ((((13, 26), (7, 22), (5, 14), (9, 8), (5, 3)), 2.2), (((14, 26), (20, 22), (22, 15), (18, 9), (23, 4)), 2.2), (((13, 26), (13, 18), (15, 12), (12, 6)), 2.6), (((11, 26), (4, 25), (1, 20)), 1.6), (((16, 26), (24, 25), (27, 19)), 1.6)): g.tube("G", list(pts), r0, .8)
for x, y in ((5, 14), (8, 9), (21, 15), (19, 10), (14, 14), (13, 20), (6, 20), (21, 20), (2, 21), (26, 21)): g.px(x - 2, y - 1, "t").px(x + 2, y, "t")
for x, y, f in ((5, 2, 1), (23, 3, -1), (12, 5, 1)): g.ell(x, y, 2.8, 2.4, "C").path("t", (x - 1, y), (x + 1, y)).px(x, y - 1, "R").px(x, y + 1, "R")
g.ell(13.5, 23, 4.4, 3.4, "C").rows(11, 21, "tktktk\nkRRRRk\nktktkt").rect(6, 26, 16, 2, "o")
for x, y in ((9, 17), (18, 18), (17, 6), (3, 8)): g.poly([(x - 2, y), (x + 1, y - 2), (x + 2, y + 1)], "V")
add("strangler_vine", g, PLA)
g = G(28)
g.poly([(9, 13), (6, 25.6), (21, 25.6), (18, 13)], "w").tube("w", [(9, 15), (5, 18), (5, 22)], 1.9, 1.5).tube("w", [(18, 15), (22, 18), (22, 22)], 1.9, 1.5).path("W", (11, 17), (10, 25)).path("W", (14, 18), (14, 25)).path("W", (17, 17), (18, 25))
g.ell(13.5, 8.6, 13, 8, "C").poly([(1, 10), (26, 10), (22, 14), (5, 14)], "m").rows(9, 13, "wwwwwwwwww\nwwkkwwkkww\nwwyywwyyww\n.wwwwwwww.\n..wkkkkw..\n...wwww...")
for x, y, r_ in ((7, 5, 2.2), (15, 3.4, 2), (20, 7, 2.2), (12, 7.4, 1.4), (4, 9, 1.4)): g.ell(x, y, r_, r_ * .8, "w")
for x, y, s in ((3, 25, 1), (24, 25, 1), (6, 27, .7)): g.ell(x, y - 1, 2 * s, 1.4 * s, "C").px(x, y, "w").px(x, y + 1, "w")
g.dots("s", (1, 17), (3, 15), (25, 16), (26, 13), (2, 20), (25, 20), (0, 13)).path("g", (10, 1), (10, 0)).path("g", (17, 0), (17, 1)).rows(10, 0, "g..gg..g")
add("fungal_lord", g, PLA)


def tree_giant(g, k, dx, dy, crown=((13.5, 6, 11, 6), (5, 9, 5, 4.4), (22, 9, 5, 4.4))):
    """A walking tree for a canvas of 28 pixels."""
    P = lambda *ps: [(dx + x * k, dy + y * k) for x, y in ps]
    for x, y, rx, ry in crown: g.ell(dx + x * k, dy + y * k, rx * k, ry * k, "V")
    g.tube("B", P((9.4, 13), (4, 15), (2.6, 21)), 2.2 * k, 1.4 * k).tube("B", P((17.6, 13), (23, 15), (24.4, 21)), 2.2 * k, 1.4 * k)
    for s in (-1, 1):
        for q in (-1.4, 0, 1.4): g.tube("B", P((13.5 + s * 11, 20.6), (13.5 + s * 11 + q, 24)), .7 * k, .5 * k)
        g.tube("B", P((13.5 + s * 2.6, 20), (13.5 + s * 4.6, 26)), 2.4 * k, 1.8 * k).tube("B", P((13.5 + s * 4.6, 26), (13.5 + s * 8, 27)), 1.1 * k, .6 * k)
    g.poly(P((8, 9), (8.6, 21), (18.4, 21), (19, 9)), "B")
    return P


g = G(28)
tree_giant(g, 1, 0, 0)
g.rows(9, 11, ".kkkBBkkk.\n.kyyBByyk.\n.kkkBBkkk.\n...BbbB...\n..kkkkkkk.\n..kBkBkBk.").path("b", (10, 18), (11, 21)).path("b", (16, 18), (16, 21)).dots("v", (8, 3), (13, 2), (18, 4), (4, 8), (22, 7)).dots("u", (10, 7), (17, 7), (6, 10), (21, 11), (13, 5)).dots("r", (5, 6), (20, 4), (11, 4))
add("treant", g, PLA, hand=[24, 22])
g = G(32)
P_ = tree_giant(g, 1.14, .1, 1, ((13.5, 5, 12.6, 6), (4, 9, 5.4, 5), (23, 9, 5.4, 5)))
g.rows(10, 14, "kkkkBBBBkkkk\nkyyyBBBByyyk\n.kkkBBBBkkk.\n...BBbbBB...\n.VVVVVVVVVV.\n.VVVVkkVVVV.\n..VVVVVVVV..\n...VVVVVV...\n....VvVV....\n.....VV.....").twin(lambda t: t.path("B", (8, 10), (5, 4), (2, 2)).path("B", (6, 6), (7, 2)))
g.path("E", (9, 26), (11, 28)).path("E", (22, 25), (20, 28)).path("E", (4, 20), (3, 23)).path("E", (27, 20), (28, 23)).dots("v", (9, 3), (14, 1), (20, 3), (4, 8), (27, 8)).dots("u", (11, 8), (18, 8), (6, 12), (25, 13)).dots("Y", (1, 3), (30, 3), (15, 0), (2, 16), (29, 16)).dots("y", (8, 6), (23, 5), (15, 5))
add("elder_treant", g, PLA, hand=[28, 25])
g = G(40)
g.ell(19.5, 17, 19.6, 17, "q")
for x, y, rx, ry in ((19.5, 8, 14, 8), (8, 14, 8, 6.4), (31, 14, 8, 6.4), (19.5, 15, 12, 6)): g.ell(x, y, rx, ry, "V")
g.tube("B", [(19.5, 37), (18.6, 28), (20, 18)], 4.4, 2.6).tube("B", [(18, 25), (12, 20), (8, 16)], 1.6, .8).tube("B", [(21, 24), (27, 20), (32, 16)], 1.6, .8).tube("B", [(19.6, 20), (15, 14), (13, 9)], 1.3, .7).tube("B", [(20, 19), (24, 13), (26, 8)], 1.3, .7)
for a, b in (((17, 35), (8, 38)), ((18, 36), (13, 39)), ((22, 35), (31, 38)), ((21, 36), (27, 39))): g.tube("B", [a, b], 1.6, .8)
for pts in (((19, 38), (18, 31), (20, 25), (19, 19)), ((19, 28), (13, 21), (9, 17)), ((20, 26), (27, 20), (31, 16)), ((20, 20), (24, 13)), ((19, 20), (15, 13))): g.path("E", *pts)
for x, y in ((6, 12), (12, 6), (19, 3), (27, 5), (33, 12), (16, 11), (24, 10), (9, 18), (30, 18), (20, 14), (3, 16), (36, 16)): g.ell(x, y, 1.1, 1.1, "e").px(x, y, "x")
g.dots("v", (14, 3), (23, 2), (8, 9), (31, 9), (18, 7), (26, 13), (12, 14)).dots("u", (16, 15), (22, 16), (10, 12), (29, 12), (20, 10)).dots("Y", (5, 24), (34, 25), (11, 28), (29, 29), (8, 33), (32, 33), (2, 21), (37, 20)).rows(17, 30, "kk..kk\n.k..k.").swap("k", "y")
add("world_tree", g, PLA)

# ---- constructs
SECTION[0] = "constructs"
CON = ("S:rockkind A:rockkind H:rockkind s:rockkind=1 z:rockkind=0 C:clay c:clay=1 d:clay=0 i:iron I:iron-1 j:iron=1 K:dark k:#17131f J:steel g:gold G:gold=1 E:element=4 e:element=3 D:element=1 q:element=3@0.35~ x:#ffffff 0:#1d1a24 "
       "p:green=2 P:green=3 a:mana=3 b:mana=1 m:mana=4 r:red=3 R:red n:red=1 v:#0e0b16 T:cloth t:cloth=1 L:leather Z:soul=4 V:purple-1 w:bone=4 ")
add("clay_golem", """
.....CCCCCC.....
....CCCCCCCC....
....CkkCCkkC....
....CkkCCkkC....
....CCCCCCCC....
.CCC.CCkkCC.CCC.
CCCCC.CCCC.CCCCC
CCCCCCCCCCCCCCCC
CCC.CCCddCCC.CCC
CCC.CCCddCCC.CCC
CCC.CCCCCCCC.CCC
CCC..CCCCCC..CCC
.....CC..CC.....
....CCC..CCC....
....CCC..CCC....
""", CON)


def golem(g, k, dx, dy, c="S", joint="0", head=True):
    """Built of separate blocks for a canvas of 28 pixels. Every block is shaded for itself."""
    R = lambda x, y, w, h, ch: g.rect(round(dx + x * k), round(dy + y * k), max(1, round(w * k)), max(1, round(h * k)), ch)
    for x in (7, 15.4): R(x, 20.6, 5.6, 3, joint); R(x - .6, 21.6, 6.6, 5.4, c); R(x - .6, 21.4, 6.6, .9, joint)
    R(6.6, 8, 14.8, 13, joint); R(7, 8, 14, 6.4, c); R(8, 15.2, 12, 5.4, c)
    for x in (.6, 21.6): R(x, 7, 6, 5.6, c); R(x + .4, 13.2, 5, 4.6, c); R(x - .4, 18.4, 6.4, 5, c)
    if head: R(9.6, 1.4, 8.8, 6, c)
    return R


g = G(24)
golem(g, .85, 0, .2)
g.rows(9, 3, "EE..EE").path("s", (8, 9), (10, 11), (9, 12)).path("s", (15, 14), (13, 16)).dots("p", (2, 6), (3, 6), (4, 6), (1, 7), (19, 6), (20, 6), (9, 1), (10, 1), (7, 7)).dots("P", (2, 5), (20, 5), (10, 0)).dots("z", (3, 13), (20, 17), (12, 19))
add("stone_golem", g, CON, hand=[20, 18])
g = G(28)
golem(g, 1, 0, 0, "i")
g.rect(11, 3, 6, 2, "v").dots("r", (12, 4), (15, 4), (12, 3), (15, 3)).twin(lambda t: t.ell(3.4, 7.4, 3.8, 2.8, "I").dots("k", (1, 8), (5, 8), (1, 19), (5, 19), (2, 22), (8, 10), (12, 10), (9, 17), (7, 24), (11, 24)).rect(0, 14, 6, 1, "g").rect(6, 22, 7, 1, "g"))
g.rect(7, 14, 14, 1, "g").ell(13.5, 11, 2.4, 2.2, "k").ell(13.5, 11, 1.5, 1.4, "r").path("j", (10, 16), (17, 16)).path("j", (10, 18), (17, 18)).path("I", (9, 1), (9, -1)).rect(12, 0, 4, 1, "g")
add("iron_golem", g, CON, hand=[24, 21])
g = G(28)
golem(g, 1, 0, .6, "b", head=False)
for x, y, h, w, l in ((4, 9, 8, 2.2, -2.4), (23, 9, 8, 2.2, 2.4), (10, 9, 6, 1.7, -1.4), (17, 9, 6, 1.7, 1.4), (13.5, 9, 8.6, 2.6, 0), (3, 17, 5, 1.8, -1.6), (24, 17, 5, 1.8, 1.6), (9, 22, 6, 2, -.6), (18, 22, 6, 2, .6), (13.5, 20, 9, 3, 0), (3, 25, 5, 2.2, 0), (24, 25, 5, 2.2, 0)): crystal(g, x, y, h, w, l, "a", "b", "m")
g.rows(11, 6, "xx..xx").ell(13.5, 15, 2, 2.2, "x").dots("m", (1, 3), (26, 4), (6, 1), (21, 1))
add("crystal_golem", g, CON + "b:mana=2 ", hand=[24, 22])
g = G(32)
golem(g, 1.14, 0, .6)
g.twin(lambda t: t.rect(0, 7, 8, 7, "S").poly([(1, 7), (3, 2), (6, 7)], "S").path("g", (0, 13), (7, 13)).path("e", (2, 9), (4, 9), (4, 11), (2, 11)).path("e", (2, 17), (4, 19)).path("e", (4, 17), (2, 19)).path("g", (0, 22), (6, 22)).rect(8, 25, 6, 1, "g").dots("E", (3, 24), (4, 25), (10, 28)))
g.rect(11, 2, 10, 7, "S").rect(12, 4, 8, 2, "v").rows(12, 4, "EEE..EEE").poly([(11, 3), (15.5, -1), (21, 3)], "g").rect(15, 6, 2, 3, "s").path("e", (11, 12), (15, 9), (16, 9), (20, 12), (16, 16), (15, 16), (11, 12)).ell(15.5, 12.4, 1.6, 1.8, "E").path("g", (9, 17), (22, 17)).path("e", (12, 19), (12, 22), (15, 22)).path("e", (19, 19), (19, 22), (17, 22)).dots("p", (1, 7), (2, 7), (28, 7), (27, 7), (9, 9), (22, 24), (13, 24)).dots("P", (1, 6), (28, 6))
add("ancient_guardian", g, CON, hand=[27, 25])
g = G(40)
for x, y in ((6, 3), (33, 5), (2, 13), (37, 15)): g.rect(x - 1, y - 1, 4, 3, "S").px(x, y, "e")
golem(g, 1.42, 0, .8)
g.twin(lambda t: t.poly([(0, 10), (2, 2), (5, 5), (8, 1), (10, 10)], "S").rect(0, 10, 10, 8, "S").path("e", (2, 12), (7, 12), (7, 15), (3, 15), (3, 13)).rect(0, 17, 10, 1, "g").path("E", (3, 21), (6, 24), (3, 26)).rect(0, 27, 9, 1, "g").dots("E", (3, 30), (5, 32), (2, 33)).rect(9, 31, 9, 1, "g").path("e", (12, 34), (15, 37)))
g.rect(13, 3, 14, 9, "S").rows(12, 0, "g..g..gEEg..g..g\nggggggggggggggg.\n.GgGgGgGgGgGgG..").rect(14, 5, 12, 3, "v").rows(14, 5, ".EEE....EEE.\nEEEEE..EEEEE\n.EEE....EEE.").rect(18, 8, 4, 4, "s").rows(16, 9, "v.v..v.v")
g.ell(19.5, 17, 5.4, 4.4, "v").ell(19.5, 17, 4.2, 3.4, "D").ell(19.5, 17, 2.8, 2.6, "e").ell(19.5, 17, 1.5, 1.6, "x").path("g", (12, 13), (15, 21), (24, 21), (27, 13)).path("e", (14, 25), (18, 25), (18, 28)).path("e", (25, 25), (21, 25), (21, 28)).dots("p", (0, 10), (1, 10), (2, 9), (38, 9), (37, 10), (13, 12), (26, 23), (11, 24), (10, 37), (28, 38), (29, 38)).dots("P", (1, 9), (38, 8), (10, 36))
add("colossus_of_ages", g, CON, hand=[34, 32])

add("living_armor", """
......iiii......
.....iiiiii.....
....iiiiiiii....
....ivvvvvvi....
....ivZvvZvi....
....iivvvvii....
.....iiiiii.....
.iii.vvvvvv.iii.
iiiiiiiiiiiiiiii
iii.iiijjiii.iii
.v..iiijjiii..v.
iii..iijjii..iii
iii..gggggg..iii
.....ii..ii.....
.....vv..vv.....
....iii..iii....
""", CON, hand=[15, 13])
g = G(24)
g.ell(11.5, 14, 11, 9, "q").poly([(7, 9), (2, 21), (5, 20), (8, 23), (15, 23), (18, 20), (21, 21), (16, 9)], "V")
figure(g, 11.5, 9.6, 4.6, 6.4, 5, body="K", arm="K", hand="K", legs_="K", foot="K", thick=2, gap=1.2, bow=1)
g.twin(lambda t: t.ell(6, 9.6, 3.2, 2.3, "K").poly([(4, 9), (2, 4), (7, 8)], "K").path("Z", (3, 13), (5, 13)).dots("Z", (6, 22), (9, 21)))
g.rows(7, 1, "..KKKKKK..\n.KKKKKKKK.\n.KKKKKKKK.\n.KvvvvvvK.\n.KvZZvZvK.\n.KKvvvvKK.\n..KvKvKv..\n...KKKK...").path("Z", (10, 11), (12, 14), (11, 17)).path("Z", (14, 12), (13, 15)).dots("q", (2, 3), (21, 5), (1, 10), (22, 11), (12, 0))
add("haunted_armor", g, CON + "q:soul=3@0.3~ ", hand=[18, 17])
g = G(28)
g.ell(13.5, 15, 13.4, 12, "q").poly([(8, 11), (1, 26), (5, 24), (8, 27), (19, 27), (22, 24), (26, 26), (19, 11)], "R")
figure(g, 13.5, 11, 5.6, 8, 6, body="K", arm="K", hand="K", legs_="K", foot="K", thick=2.5, gap=1.4, bow=1.2)
g.twin(lambda t: t.ell(6.6, 11, 4, 2.9, "K").poly([(3, 10), (0, 3), (7, 8)], "K").path("g", (3, 12), (9, 13)).rect(3, 18, 4, 1, "g").tube("w", [(9, 5), (5, 4), (4, 0)], 1.2, .5))
g.rows(8, 2, "...KKKKKK...\n..KKKKKKKK..\n..KKgKKgKK..\n..KggggggK..\n..KvvvvvvK..\n..KZZvvZZK..\n..KKvvvvKK..\n...KvKKvK...\n....KKKK....").path("r", (10, 13), (13, 16), (14, 16), (17, 13)).ell(13.5, 16, 1.7, 1.9, "r").px(13, 15, "x").path("Z", (10, 17), (12, 20)).path("Z", (17, 17), (15, 20)).rect(9, 19, 10, 1, "g").poly([(12, 20), (15, 20), (16, 26), (11, 26)], "n")
g.dots("q", (3, 6), (24, 7), (1, 16), (26, 17))
add("cursed_champion", g, CON + "q:soul=3@0.22~ ", hand=[21, 21])

# ---- mimics. At rest a mimic is the very same picture as a closed chest.
SECTION[0] = "mimics"
SPRITES["mimic"] = {"layers": SPRITES["chest_closed"]["layers"]}
MIM = "W:wood w:wood=1 V:wood-1 i:iron I:iron=1 g:gold=3 G:gold=2 k:#1a0c14 t:bone=4 T:bone=2 r:red=3 R:red=2 n:red=1 y:#ffe060 o:#17131f p:pink=3 P:pink=1 x:#ffffff z:steel B:gold s:#8ce060@0.7~ E:element=4 "
add("mimic_open", """
...WWWWWWWWWW...
..WWyyWWWWyyWWW.
.iWWyoWWWWyoWWi.
.iWWWWWWWWWWWWi.
.iiiiiiiiiiiiii.
.t.tt.tt.tt.tt..
.kkkkkkkkkkkkkk.
.nnnnnnnnnnnnn..
.knnpppppnnnnk..
.t.tprrpt.tt.t..
.iiippprriiiiii.
.iVVVpprrVVVVVi.
.iVVVVpprrVVVVi.
.iVVVVVpprrVVVi.
.iiiiiiippriiii.
""", MIM)
CH = """
..WWWWWWWWWWWWWW..
.BWWWWWWWWWWWWWWB.
.BWWWWWWBBWWWWWWB.
.BWWWWWWBBWWWWWWB.
.BWWWWWWWWWWWWWWB.
BBBBBBBggggBBBBBBB
.wwwwwwgkkgwwwwww.
.BVVVVVgkkgVVVVVB.
.BVVVVVggggVVVVVB.
.BVVVVVVVVVVVVVVB.
.BVVBVVVVVVVVBVVB.
.BVVVVVVVVVVVVVVB.
.BBBBBBBBBBBBBBBB.
.BB............BB.
"""
add("greater_mimic", CH, MIM)
g = G(24)
g.rows(2, 1, """
...WWWWWWWWWWWWWW...
..BWWyyyWWWWyyyWWB..
.BWWWyooWWWWyooWWWB.
.BWWWyyyWWWWyyyWWWB.
.BWWWWWWWBBWWWWWWWB.
.BBBBBBBBBBBBBBBBBB.
.t.tt.ttt.ttt.tt.t..
.tkttkkttkkttktttkt.
.kkkkkkkkkkkkkkkkkk.
.nnnnnnnnnnnnnnnnnn.
.nnnnpppppppnnnnnnn.
.kttnprrrrrptnttktk.
.t.ttpprrrrptt.tt.t.
.BBBBBpprrrrpBBBBBB.
.BVVVVVpprrrpVVVVVB.
.BVVBVVVpprrpVVBVVB.
.BVVVVVVVpprrpVVVVB.
.BBBBBBBBBpprrpBBBB.
""").tube("p", [(15, 18), (18, 21), (22, 20)], 1.4, .8).path("P", (2, 16), (0, 19), (1, 22)).path("P", (21, 14), (23, 12), (23, 9)).dots("s", (6, 20), (12, 21), (4, 21)).dots("B", (4, 20), (5, 20), (4, 21), (17, 20), (18, 20), (18, 21), (5, 21), (17, 21))
add("greater_mimic_open", g, MIM)
g = G(28)                                                   # a heap of treasure with far too many teeth
g.ell(13.5, 22, 13.2, 6, "B").ell(13.5, 16, 10, 7, "B").rect(0, 26, 28, 2, ".")
rnd = np.random.default_rng(9)
for _ in range(46):
    x, y = int(rnd.uniform(1, 26)), int(rnd.uniform(10, 25))
    if g.a[y][x] == "B": g.px(x, y, "g").px(min(27, x + 1), y, "G" if rnd.random() < .5 else "g")
g.rows(5, 0, "..WWWWWWWWWWWW..\n.iWWWWWWWWWWWWi.\niWWyyWWWWWWyyWWi\niWWyoWWyyWWoyWWi\niWWWWWWyoWWWWWWi\niiiiiiiiiiiiiiii\nt.tt.tt.tt.tt.t.\nkkkkkkkkkkkkkkkk\nnnnnnnnnnnnnnnnn\nknnnppppppnnnnnk\nk.tnprrrrrpntt.k\nttt.pprrrrpt.ttt").tube("p", [(13, 12), (15, 17), (20, 20), (25, 18)], 2, .9).path("r", (14, 13), (16, 17), (20, 20))
g.path("z", (3, 21), (1, 12)).path("x", (2, 20), (0, 12)).path("B", (1, 20), (5, 21)).path("z", (24, 14), (27, 5)).rows(21, 13, ".B..\nBBBB").ell(6, 21, 1.6, 1.6, "R").px(6, 20, "x").ell(20, 24, 1.5, 1.4, "E").rows(9, 20, "g.g.g\nggggg\ngRgRg").dots("t", (3, 23), (5, 24), (8, 24), (11, 24), (15, 24), (18, 23), (23, 22), (24, 24)).dots("k", (4, 24), (7, 24), (10, 24), (14, 24), (17, 23)).ell(23, 21, 1.4, 1.3, "y").px(23, 21, "o").ell(3.4, 17, 1.2, 1.2, "y").px(3, 17, "o")
add("treasure_horror", g, MIM)

# ================================================================ insects
SECTION[0] = "insects"
INS = ("Y:wasp y:wasp+1 z:wasp=1 K:dark k:#17131f s:dark=1 S:dark=2 l:dark=2 L:dark=3 a:dark=3 W:white=4@0.62~ w:white=3@0.45~ n:white=2@0.75~ N:white=1@0.7~ o:#17131f r:red=4 R:red=2 m:bone=3 M:bone=1 v:venom=3 V:venom=4 u:venom=2@0.35~ "
       "i:iron I:iron-1 j:iron=1 g:gold G:gold=1 c:cloth C:cloth-1 E:element=4 e:element=3 D:element=1 q:element=3@0.35~ x:#ffffff 0:#1d1a24 b:bone B:bone=2 t:steel=4 T:steel=2 "
       "F:moth f:moth+1 d:moth=1 H:moth=4 P:mantis p:mantis+1 Q:mantis=1 J:mantis-1 A:beetle ")


def places(k, dx, dy):
    """Two helpers that move points given for a standard canvas: exact, and rounded to pixels."""
    return (lambda *ps: [(dx + x * k, dy + y * k) for x, y in ps]), (lambda *ps: [(round(dx + x * k), round(dy + y * k)) for x, y in ps])


def striped(g, pts, r0, r1, chars, n):
    """A tapering body with rings: every ring has its own character."""
    line_ = [(x0 + (x1 - x0) * i / 40, y0 + (y1 - y0) * i / 40) for (x0, y0), (x1, y1) in zip(pts, pts[1:]) for i in range(40)] + [pts[-1]]
    for i, (x, y) in enumerate(line_):
        k = i / (len(line_) - 1)
        g.ell(x, y, r0 + (r1 - r0) * k, r0 + (r1 - r0) * k, chars[min(n - 1, int(k * n)) % len(chars)])
    return g


def wasp(g, k=1.0, dx=0, dy=0, body="Y", dark="K", head="Y", fat=1.0, sting=1.0, wing=1.0, rings=6):
    """A wasp in flight, for a canvas of 24 pixels."""
    P, R = places(k, dx, dy)
    E = lambda x, y, rx, ry, c: g.ell(dx + x * k, dy + y * k, rx * k, ry * k, c)
    g.poly(P((13, 8), (13 - 6 * wing, 1.4), (13 - 11 * wing, 2.4), (13 - 10 * wing, 6)), "w")
    for leg in (((12, 11), (10.6, 14.6), (12.6, 17.4)), ((14, 11.4), (14, 15.4), (16, 18)), ((16, 11), (17.4, 14), (19.6, 15.4))): g.path("l", *R(*leg))
    g.path("k", *R((6.2, 18.6), (7.4 + sting, 20 + sting * 1.6))).path("s", *R((6.6, 18), (7.6 + sting, 19.6 + sting * 1.6)))
    g.tube(dark, P((11.6, 10), (9.4, 11.4)), 1 * k, .8 * k)
    striped(g, P((8.8, 12), (5.6, 14.6), (6, 18.4)), 3 * k * fat, 1.2 * k, body + dark, rings)
    E(13.8, 9.2, 3.2, 2.9, dark); E(14.4, 8.4, 2.1, 1.5, body); E(18.6, 8.8, 2.8, 2.7, head)
    g.dots("o", *R((19.6, 8.4), (19.6, 9.2))).path("a", *R((19, 6.4), (20.4, 3.6), (22.6, 3))).path("a", *R((18, 6.2), (18.8, 3), (20.6, 1.4))).dots("m", *R((20.6, 11), (21.2, 11.8), (20, 12)))
    g.poly(P((14, 7.6), (14 - 2 * wing, -.4), (14 - 9 * wing, -1), (14 - 9 * wing, 1.8), (14 - 4 * wing, 6.8)), "W").path("n", *R((13, 6.6), (14 - 8 * wing, .4))).path("n", *R((12.6, 6), (14 - 5 * wing, 3.4)))


add("wasp_worker", """
..WWWW..........
.WWWnWWW....a.a.
..WWnWWWW..a.a..
...WWnWWW..a....
....WWWYYYYYY...
.....KKYYKYYoY..
...KKK.KKKYYYYm.
..YYK..l.l.YY...
.KKYY.l..l..l...
.YYKK.l...l.....
.KKYY...........
..YKK...........
...s............
....s...........
""", INS)
g = G(20); wasp(g, .83, .2, .8, head="K", sting=1.4)
g.dots("Y", (16, 6), (15, 6), (15, 9)).path("m", (17, 9), (19, 10), (18, 12)).dots("m", (17, 11))
add("wasp_soldier", g, INS)
g = G(24); wasp(g, 1, 0, .4, fat=1.42, rings=7, wing=.86)
g.rows(16, 2, "g..g\ngggg").dots("y", (13, 7), (15, 7), (4, 13))
add("wasp_queen", g, INS)
g = G(24); wasp(g, 1.04, -.4, .2, head="y", fat=1.24, sting=1.8, rings=5)
g.path("m", (20, 11), (22, 12), (21, 14)).path("m", (19, 12), (20, 14)).path("k", (17, 6), (20, 7)).dots("r", (19, 9), (20, 9), (19, 8))
add("hornet", g, INS.replace("Y:wasp ", "Y:wasp-1 ").replace("K:dark ", "K:earth-1 "))
g = G(24); wasp(g, .92, -.6, .2, sting=0, rings=6)           # the sting has become a lance that points forward
g.poly([(3, 17), (6, 15.4), (23.6, 21.4), (5, 20)], "b").path("B", (6, 19), (22, 21)).dots("V", (23, 22), (21, 22)).dots("v", (22, 23), (19, 22)).rect(4, 17, 2, 3, "j")
add("wasp_lancer", g, INS)
g = G(28); wasp(g, 1.16, -.4, .8, dark="i", head="I", fat=1.1, sting=2, rings=6)
g.ell(15.6, 10.4, 3.6, 3, "i").poly([(12, 9), (13, 5), (16, 8)], "i").path("g", (13, 12), (18, 12)).ell(21.4, 11, 3.2, 3, "I").rect(21, 10, 4, 1, "k").dots("r", (22, 10), (23, 10)).poly([(19, 8), (17, 3), (22, 7)], "c").poly([(18, 5), (14, 2), (20, 4)], "C").path("m", (23, 13), (26, 14), (25, 17)).path("m", (22, 14), (23, 17)).path("t", (18, 14), (22, 18), (27, 20)).path("T", (18, 15), (21, 18), (26, 21))
add("hornet_knight", g, INS)
g = G(28)
g.ell(12, 15, 12, 10, "u")
wasp(g, 1.12, .2, .8, fat=1.3, sting=1.8, rings=6)
for x, y, r in ((7, 14, 1.7), (15, 9, 1.4), (8, 19, 1.3), (21, 9, 1.1)): g.ell(x, y, r, r, "v").px(round(x - .4), round(y - .4), "V")
g.dots("v", (10, 23), (11, 25), (4, 8), (20, 20), (2, 18), (24, 17), (16, 21)).dots(".", (6, 1), (8, 3), (5, 3), (10, 2), (7, 5)).dots("V", (22, 11), (22, 10))
add("plague_wasp", g, INS.replace("Y:wasp ", "Y:rot ").replace("y:wasp+1", "y:rot+1").replace("u:venom=2@0.35~", "u:venom=2@0.18~"))
g = G(28); wasp(g, 1.16, -.2, 1.6, fat=1.5, sting=1.6, rings=8)
g.ell(16, 11.4, 4.2, 2.6, "c").ell(16, 10.4, 4.6, 1.3, "x").dots("g", (14, 13), (16, 13), (18, 13)).rows(18, 3, "g..g..g\ngg.g.gg\nggEEEgg\nggggggg").path("g", (5, 14), (9, 17)).dots("E", (22, 11), (22, 12))
add("wasp_empress", g, INS)
g = G(32)
g.poly([(15, 13), (6, 6), (0, 9), (2, 14), (10, 15)], "w").poly([(16, 11), (9, 0), (0, 0), (2, 5), (11, 11)], "W").poly([(17, 10), (17, -1), (10, -1), (13, 7)], "W").path("n", (15, 10), (3, 2)).path("n", (15, 10), (13, 1)).path("n", (13, 13), (3, 10))
for leg in (((14, 16), (12, 21), (15, 26)), ((17, 17), (18, 22), (21, 26)), ((20, 16), (23, 20), (27, 22))): g.path("l", *leg).path("L", *[(x + 1, y) for x, y in leg]).dots("m", (leg[2][0] + 1, leg[2][1] + 1))
g.tube("K", [(14, 14), (11, 16)], 1.4, 1.1); striped(g, [(10, 16.4), (5.4, 20), (6, 26)], 4.6, 1.6, "YK", 7)
g.poly([(5, 26), (8, 25), (15, 31), (13, 31.6)], "b").dots("V", (15, 30), (16, 31)).ell(17, 13, 4.6, 4.2, "K").ell(18, 11.6, 3.2, 2, "Y").ell(24, 12.6, 4, 3.8, "Y").poly([(22, 10), (17, 5), (15, 5), (21, 13)], "b").poly([(25, 9.4), (23, 3), (27, 9)], "b").dots("r", (25, 12), (26, 12), (25, 11)).path("m", (26, 15), (30, 16), (29, 20)).path("m", (25, 16), (27, 20)).path("M", (27, 16), (28, 19)).path("a", (26, 9), (28, 5), (31, 4)).path("g", (14, 16), (17, 17), (20, 16))
for x, y in ((7, 13), (4, 16), (2, 19)): g.poly([(x - 1, y + 2), (x - 2, y - 2), (x + 2, y + 1)], "b")
add("sky_tyrant", g, INS)


# ---- beetles
def beetle(g, k=1.0, dx=0, dy=0, shell="A", body="K", head="K"):
    """A beetle in side view for a canvas of 24 pixels: a high shell, a neck shield and a small head."""
    P, R = places(k, dx, dy)
    E = lambda x, y, rx, ry, c, **o: g.ell(dx + x * k, dy + y * k, rx * k, ry * k, c, **o)
    for leg in (((5, 16), (3, 18), (2, 21)), ((9, 17), (8.4, 19), (9.6, 21)), ((13, 17), (14.6, 19), (14, 21)), ((17, 16), (19.6, 18), (20, 21))): g.tube("l", P(*leg), .8 * k, .6 * k)
    E(10, 15.4, 8.6, 2.6, body)
    top = G(g.w).ell(dx + 9.6 * k, dy + 12.4 * k, 8.8 * k, 6.6 * k, shell)
    for y in range(round(dy + 16 * k)):
        for x in range(g.w):
            if top.a[y][x] != ".": g.a[y][x] = shell
    E(17.4, 13.4, 3.2, 3.8, body); E(20.6, 15, 2.2, 2, head)
    g.path("0", *R((8, 6), (5.4, 11), (5, 15))).px(*R((21.4, 14.6))[0], "r").path("a", *R((21.6, 13), (23, 11.6)))


g = G(16); beetle(g, .68, .2, .4)
g.dots("x", (6, 5), (5, 6))
add("beetle", g, INS)
g = G(24); beetle(g, .98, 0, 1.4)
g.tube("b", [(20, 13), (22.4, 9), (20.4, 4)], 1.5, .7).path("b", (21, 8), (19, 7)).tube("b", [(18, 11), (18.6, 7)], 1, .5).dots("x", (7, 8), (6, 9), (8, 8))
add("horned_beetle", g, INS)
g = G(24); beetle(g, .92, 2, .6)
for x in (6, 10, 14): g.path("R", (x + 1, 7), (x, 11), (x + 1, 14)).path("r", (x + 2, 8), (x + 1, 11))
g.tube("K", [(5, 14), (2.6, 15)], 1.8, 1.4).ell(1.6, 15, 1.4, 1.6, "f").dots("F", (0, 13), (0, 17), (1, 12), (0, 11), (2, 18), (0, 19)).dots("x", (1, 15))
add("bombardier", g, INS.replace("F:moth f:moth+1", "F:flame=3~ f:flame=4"))
g = G(28); beetle(g, 1.14, 0, 1.6, shell="i", body="I", head="I")
g.path("0", (3, 16), (10, 14), (18, 13)).path("0", (12, 8), (13, 18)).path("g", (2, 19), (18, 19)).dots("k", (6, 12), (10, 11), (15, 10), (6, 17), (10, 17), (16, 16)).dots("x", (8, 10), (9, 9))
for x, y in ((5, 9), (9, 7), (13, 7)): g.poly([(x - 1.6, y + 2), (x - 1, y - 3), (x + 1.8, y + 1.4)], "i")
g.path("m", (25, 19), (27, 20), (26, 22)).tube("i", [(22, 16), (26, 13), (27, 10)], 1.2, .6)
add("iron_beetle", g, INS)
g = G(28); beetle(g, 1.12, .2, 1.2)
g.path("E", (4, 15), (7, 11), (11, 10), (14, 12)).path("E", (8, 17), (10, 13), (13, 14), (16, 12)).path("e", (4, 12), (5, 9)).dots("x", (7, 11), (13, 14), (10, 13)).ell(11, 8.6, 1.5, 1.2, "E").path("E", (19, 14), (21, 16), (19, 18)).dots("E", (24, 17)).path("g", (18, 12), (22, 13)).path("g", (2, 18), (16, 18))
g.ell(24, 6, 2.4, 2.4, "q").ell(24, 6, 1.3, 1.3, "E").px(24, 6, "x").dots("q", (3, 5), (14, 3), (20, 4), (26, 10))
add("rune_scarab", g, INS)
g = G(32); beetle(g, 1.36, -.4, 1.8)
for x, y, rx, ry in ((6, 14, 4, 3.4), (13, 10, 4.4, 3.4), (18, 14, 3, 2.6), (10, 17, 3, 2)): g.ell(x, y, rx, ry, "O", only="A0")
g.poly([(8, 9), (11, 1), (15, 8)], "O").poly([(3, 12), (5, 5), (8, 10)], "O").poly([(15, 9), (18, 4), (20, 10)], "O").poly([(9.8, 4), (11, 1), (12.6, 4), (11, 5)], "X")
g.path("p", (2, 14), (5, 11), (9, 9), (14, 7), (19, 9)).path("h", (3, 13), (6, 10), (10, 8)).dots("p", (8, 13), (9, 13), (16, 12), (12, 15), (4, 18), (20, 15), (20, 11)).rows(16, 0, "..U..\n.UUU.\n.UUU.\nUUUUU\n..Z..").rows(5, 3, ".U.\nUUU\nUUU\n.Z.").tube("b", [(27, 20), (31, 16), (29, 10)], 1.7, .8).tube("b", [(24, 17), (26, 11)], 1.2, .6).dots("E", (29, 21))
add("mountain_beetle", g, INS + "p:green=2 h:green=3 O:stone X:stone=4 U:green-1 Z:wood=1 ")


# ---- centipedes: a winding row of plates with a pair of legs each
def centipede(g, way, n, r0, r1, plate="A", dark="s", leg="l", reach=2.4):
    """way: a function from 0 (tail) to 1 (head) that gives a place."""
    row = [way(i / (n - 1)) for i in range(n)]
    for i, (x, y) in enumerate(row[:-1]):
        a, b = row[max(0, i - 1)], row[i + 1]
        d = math.hypot(b[0] - a[0], b[1] - a[1]) or 1
        ux, uy = (b[0] - a[0]) / d, (b[1] - a[1]) / d
        r = r0 + (r1 - r0) * i / (n - 1)
        for s in (-1, 1): g.path(leg, (round(x - uy * s * r), round(y + ux * s * r)), (round(x - uy * s * (r + reach) - ux), round(y + ux * s * (r + reach) - uy)))
    for i, (x, y) in enumerate(row):
        r = r0 + (r1 - r0) * i / (n - 1)
        g.ell(x, y, r + .3, r + .3, dark).ell(x + .3, y - .1, r - .25, r - .1, plate)
    return row


def fangs(g, x, y, c="m"): return g.path("a", (x + 1, y - 2), (x + 3, y - 4)).path("a", (x, y - 2), (x + 1, y - 5)).dots(c, (x + 2, y + 1), (x + 3, y + 2), (x + 2, y + 3), (x + 3, y), (x + 1, y + 3)).dots("o", (x + 1, y - 1))


CEN = INS.replace("A:beetle", "A:centipede") + "h:centipede+1 "
g = G(20)
centipede(g, lambda t: (2.4 + 13 * t, 11 + 4.4 * math.sin(t * 5.4 + 2.4)), 11, 1.4, 2, reach=1.8)
g.ell(15.4, 15.2, 2.3, 2.1, "h"); fangs(g, 15, 14)
add("centipede", g, CEN)
g = G(24)
centipede(g, lambda t: (2.6 + 16.4 * t, 13 - 6 * math.sin(t * 5.6 + .4)), 13, 1.6, 2.3, reach=2)
g.ell(19, 14.6, 2.8, 2.5, "h"); fangs(g, 19, 14, "v"); g.dots("V", (22, 18), (21, 19), (23, 20)).dots("v", (5, 8), (8, 8), (11, 13), (14, 18), (3, 11))
add("venom_centipede", g, CEN)
g = G(24)
g.ell(6, 19, 6.4, 3.4, "O").ell(6, 18, 4.4, 2, "k")
centipede(g, lambda t: (6 + 12.6 * t, 18 - 13 * math.sin(t * 2.5)), 11, 2.2, 2.9, plate="S", reach=2)
g.ell(18.4, 11, 3.3, 3, "O").path("X", (17, 9), (20, 9)); fangs(g, 19, 11); g.path("m", (21, 13), (23, 14), (22, 17)).dots("O", (1, 16), (11, 21), (13, 22), (2, 22), (10, 16)).dots("X", (0, 17), (12, 20))
add("tunnel_centipede", g, CEN + "O:earth X:earth=4 S:centipede-1 ")
g = G(28)
row = centipede(g, lambda t: (3.4 + 19 * t, 14 + 7.4 * math.sin(t * 6 + 2.6)), 14, 2, 2.9, leg="i", reach=3.4)
for x, y in row[1:-1:2]: g.px(round(x), round(y - 1), "x")
g.ell(22.4, 19.4, 3.3, 3, "h").path("i", (20, 17), (24, 17)); fangs(g, 22, 19, "t"); g.path("t", (25, 20), (27, 21), (26, 25)).path("t", (24, 22), (24, 25)).dots("r", (23, 18), (24, 18))
add("hundred_blades", g, CEN)
g = G(32)                                                   # rises out of a hole that has no bottom
g.ell(9, 26, 9, 4.6, "k").ell(9, 26, 7, 3, "e").ell(9, 26, 5.4, 2, "k")
row = centipede(g, lambda t: (9 + 10.4 * t - 5.4 * math.sin(t * math.pi * 1.6), 26 - 21 * math.sin(t * 2.1)), 16, 3.2, 3.9, plate="K", leg="L", reach=3)
for i, (x, y) in enumerate(row[1:-1]): g.dots("E" if i % 2 else "e", (round(x), round(y)), (round(x) + 1, round(y)))
hx, hy = round(row[-1][0]), round(row[-1][1])
g.ell(hx, hy, 4.6, 4.2, "K").path("a", (hx, hy - 4), (hx + 2, hy - 8)).path("a", (hx + 3, hy - 3), (hx + 6, hy - 7)).dots("E", (hx + 1, hy - 1), (hx + 2, hy - 1), (hx - 1, hy - 2), (hx + 3, hy - 2), (hx, hy)).path("b", (hx + 3, hy + 2), (hx + 5, hy + 5), (hx + 3, hy + 8)).path("b", (hx, hy + 3), (hx - 1, hy + 6), (hx + 1, hy + 8))
g.dots("q", (2, 14), (28, 26), (4, 6), (25, 29), (30, 21), (3, 19))
add("abyss_centipede", g, CEN + "K:centipede-1 E:ember=4 e:ember=3 q:ember=3@0.4~ ")


# ---- moths, seen from above with open wings
def moth(g, k=1.0, dx=0, dy=0, up="F", low="d", body="f"):
    """For a canvas of 24 pixels."""
    P, R = places(k, dx, dy)
    g.twin(lambda t: t.poly(P((11, 11), (6, 13), (3, 18), (6, 21.6), (10, 18)), low).poly(P((11, 7), (6, 3), (0, 3), (.4, 9), (4, 13.6), (11, 13)), up))
    g.tube(body, P((11.5, 8), (11.5, 17)), 1.9 * k, 1 * k).ell((g.w - 1) / 2, dy + 6 * k, 1.9 * k, 1.8 * k, body)
    g.twin(lambda t: t.path("a", *R((10.6, 5), (9, 2.4), (7, 1.4))).dots("a", *R((8, 1), (6.6, 2.6))))


add("moth_larva", """
.......f...f....
......FFF.FFF...
..f..FFFFdFFFff.
.FFFdFFFFdFFFFF.
FFFFdFFFFdFFkFFa
FFFFdFFFFdFFFFF.
dFFddFFFddFFFFm.
.d.d.d.d.d.d.d..
""", INS)
g = G(24); moth(g, 1, 0, .4)
g.ell(11.5, 17.6, 4.4, 4.4, "q").ell(11.5, 17.4, 2.4, 2.6, "e").ell(11.5, 17.4, 1.3, 1.5, "x").twin(lambda t: t.ell(4.4, 7.6, 1.6, 1.6, "e").px(4, 7, "x").path("d", (1, 10), (4, 13)).dots("E", (6, 17), (7, 18))).dots("k", (10, 6), (13, 6))
add("lantern_moth", g, INS + "e:ember=3 E:ember=4 q:ember=3@0.35~ ")
g = G(24); moth(g, 1, 0, .4, low="F")
g.twin(lambda t: t.path("d", (2, 6), (5, 8), (9, 7)).path("d", (3, 9), (7, 11)).path("f", (1, 4), (6, 5)).path("d", (5, 17), (8, 18)).dots(".", (0, 8), (2, 12), (4, 20)).dots("u", (1, 14), (2, 17), (0, 20), (4, 22), (7, 23), (1, 1), (9, 22), (0, 12), (3, 15))).dots("k", (10, 6), (13, 6))
add("dust_moth", g, INS + "u:tan=4@0.7~ ")
g = G(28); moth(g, 1.16, .2, .4, low="F", body="H")
g.twin(lambda t: t.poly([(6, 21), (4, 27), (8, 27), (9, 21)], "F").ell(5, 9, 2.6, 2.6, "E").ell(6, 8.4, 2, 2, "F").path("d", (1, 5), (7, 6), (12, 9)).path("d", (2, 13), (8, 14)).dots("x", (2, 7), (9, 11), (6, 18), (8, 20), (5, 25))).dots("k", (12, 7), (15, 7)).dots("q", (1, 1), (26, 1), (0, 20), (27, 20), (13, 1), (14, 1), (2, 24), (25, 24))
add("moon_moth", g, INS.replace("F:moth ", "F:mana ").replace("d:moth=1", "d:mana=1").replace("f:moth+1", "f:mana+1").replace("H:moth=4", "H:white") + "E:gold=4 q:mana=4@0.6~ ")
g = G(32)
for r, c in ((15.6, "q"), (12, "q")): g.ell(15.5, 14, r, r * .9, c)
moth(g, 1.34, .1, 1, up="V", low="v", body="H")
g.twin(lambda t: t.poly([(6, 24), (3, 31), (8, 29), (11, 23)], "v").ell(6, 10, 3.4, 3.2, "0").ell(6, 10, 2.7, 2.5, "E").ell(6, 10, 1.4, 1.5, "k").px(5, 9, "x").ell(8, 21.6, 1.9, 1.8, "0").ell(8, 21.6, 1.2, 1.2, "E").path("w", (1, 6), (7, 6), (13, 10)).path("w", (2, 15), (8, 16), (13, 14)).path("y", (3, 27), (8, 26)).dots("y", (1, 9), (3, 13), (11, 16), (5, 5)))
g.rows(12, 1, "y..yy..y\nyy.EE.yy\n.yyyyyy.").dots("k", (14, 8), (17, 8)).dots("E", (1, 24), (30, 24), (0, 17), (31, 17), (2, 1), (29, 1))
add("dream_moth", g, INS.replace("V:venom=4", "V:shade").replace("v:venom=3", "v:shade-1").replace("w:white=3@0.45~", "w:shade=4").replace("y:wasp+1", "y:gold=3") .replace("H:moth=4", "H:white") + "E:element=4 q:element=3@0.16~ ")


# ---- mantises
def mantis(g, k=1.0, dx=0, dy=0, body="P", blade="p", wingc="J"):
    """Upright, with folded arms, looking to the right; for a canvas of 24 pixels."""
    P, R = places(k, dx, dy)
    for leg in (((8, 16), (5, 14.4), (3.6, 22)), ((10, 16), (8.6, 18.6), (8.6, 22)), ((12, 15), (15, 17), (15.6, 22))):
        q = R(*leg)
        g.path("Q", *q).px(q[2][0] + 1, q[2][1], "Q")
    g.tube(body, P((12, 14.4), (7, 16), (1.6, 18)), 2.4 * k, 1 * k).poly(P((13, 11.6), (6, 13), (0, 17), (3, 17.6), (11, 15.6)), wingc)
    g.tube(body, P((12, 14), (14, 9), (15.4, 6.4)), 1.7 * k, 1.1 * k)
    g.poly(P((13, 3), (19.6, 2.4), (17.4, 7), (15.6, 7)), body).dots("r", *R((14, 3.4), (18.4, 3.2))).path("a", *R((16, 2.4), (17, 0), (20, -.6))).path("a", *R((15, 2.6), (14.4, 0), (16, -1)))
    g.tube(body, P((14.4, 9.4), (18, 11.6)), 1.2 * k, 1 * k).poly(P((17, 12.6), (19, 10.6), (22.6, 4), (21.4, 11), (18.6, 13.4)), blade)


g = G(20); mantis(g, .82, 0, 1)
g.dots("Q", (17, 7), (16, 9))
add("mantis", g, INS)
g = G(24); mantis(g, 1, 0, 1, blade="t")
g.poly([(18, 14), (20, 11), (23.6, 1), (22.6, 11), (19, 15)], "t").path("T", (19, 14), (22, 10), (23, 4)).poly([(16, 14), (17, 11), (20, 15), (23, 19), (17, 16)], "t").path("T", (17, 15), (22, 19)).dots("Q", (6, 14), (3, 16), (9, 13)).path("p", (13, 11), (15, 7))
add("blade_mantis", g, INS)
g = G(28); mantis(g, 1.16, 0, 1.2, blade="x")
g.swap("Q", "L").dots("e", (17, 5), (21, 5), (16, 5), (22, 5)).dots("L", (3, 23), (1, 21), (6, 26), (22, 22), (12, 26), (0, 17), (24, 15), (26, 9)).path("Z", (6, 18), (12, 15)).path("Z", (3, 19), (9, 17)).poly([(21, 15), (24, 11), (27, 2), (26, 13), (22, 17)], "x")
add("ghost_mantis", g, INS.replace("P:mantis p:mantis+1 Q:mantis=1 J:mantis-1", "P:white=3@0.85 p:white=4 Q:white=2 J:white=2@0.6") + "L:white=3@0.6~ Z:white=4@0.8 r:soul=4 e:soul=4 ")
g = G(32)                                                   # stands like a monk, the blades lowered
g.ell(15.5, 8, 8, 7.4, "h").ell(15.5, 8, 6.6, 6, ".")
g.twin(lambda t: t.poly([(12, 13), (6, 18), (3, 30), (9, 28), (13, 31), (15, 20)], "J").path("Q", (11, 16), (7, 21), (5, 29)).path("Q", (12, 18), (10, 24), (9, 27)))
g.poly([(12.4, 12), (11, 22), (12.6, 31), (18.4, 31), (20, 22), (18.6, 12)], "P").poly([(14, 13), (13, 30), (18, 30), (17, 13)], "c").path("g", (14, 14), (13, 30)).path("g", (17, 14), (18, 30)).rect(11, 20, 10, 1, "g").dots("E", (15, 16), (16, 16), (15, 17), (16, 17))
g.twin(lambda t: t.tube("P", [(11.4, 13), (7, 15), (6, 19)], 1.7, 1.2).poly([(4.6, 18), (7.4, 18.6), (6, 25), (2.6, 31.6), (4, 24)], "t").path("T", (6, 20), (5, 25), (3, 30)).dots("g", (5, 18), (6, 18), (7, 18)))
g.poly([(9, 4), (22, 4), (18, 11.6), (13, 11.6)], "P").poly([(12, 4), (19, 4), (17, 8), (14, 8)], "p").twin(lambda t: t.ell(10.4, 5.4, 1.5, 1.7, "k").px(10, 5, "x").path("a", (13, 3), (11, 0), (7, 0))).dots("Q", (14, 10), (17, 10)).rows(12, 1, "g..gg..g\n.gggggg.")
add("mantis_saint", g, INS + "h:gold=4@0.5~ ")

# ---- materials
SECTION[0] = "materials"
add("mat_wasp_venom", """
.....hh.....
.....HH.....
....zccz....
....z..z....
...zVVVVz...
..zVVVVVVz..
..zVxVVVVz..
.zVxVVkVVVz.
.zVVVkkkVVz.
.zVVVVkVVVz.
..zVVVVVVz..
...zzzzzz...
""", ITEM + "V:venom ")
add("mat_beetle_shell", """
....VVVV....
..VVVVvVVV..
.VVvVVvVVVV.
.VvVVVvVVVV.
VVvVVVvVVVVV
VVVVVVvVVVVV
VVVVVVvVVVVV
VVVVVVvVVVVV
.VVVVVvVVVV.
.VVVVVvVVVV.
..VVVV.VVV..
...VV...V...
""", ITEM + "V:beetle v:beetle=0 ")
add("mat_moth_dust", """
.....x..y...
..y.........
......y..x..
....hh......
...LHHL.....
..LLLLLL....
.LyxyLLLL...
.LLyLLLLl...
.LLLLLLll...
.LLLLLlll.y.
..LLLlll.yxy
...lll..yxyy
""", ITEM + "y:tan=4 L:linen l:linen=1 ")
add("mat_mantis_blade", """
.........A..
........AAB.
........ABB.
.......AABB.
......AAABC.
.....AAABBC.
....AAABBC..
...AAABBC...
..BAABBC....
.BBABBC.....
.nNBCC......
.nnN........
..n.........
""", ITEM + "n:green=2 N:green=3 ")

# ---- a cat that has lived in the dungeon for too long
SECTION[0] = "beasts"
add("dungeon_cat", """
..........F...F.
..........FF.FF.
FF........FFFFF.
.FF......FFFFFFF
..F......FyoFyoF
..F......FFFFFFF
..FF.dFFFFFFpFF.
...FFFFFdFFlwlw.
...FFdFFFFFFl...
...FFFFdFFFl....
...FFFFFFFFF....
...FFlllFFFF....
...FF.F..FF.F...
...F..F..F..F...
...FF.FF.FF.FF..
""", "F:catfur d:catfur=1 l:catfur+1 y:#8cf070 o:#17131f p:pink=3 w:bone=4 ")

# ================================================================ creatures from the book of ideas
SECTION[0] = "strange"
STR = ("h:troll=4 S:troll A:troll H:troll s:troll=1 z:troll=0 0:#1d1a24 k:#17131f x:#ffffff m:green=1 M:green=2 n:green=3 g:gold G:gold=1 y:gold=4 w:bone=4 b:bone B:bone=2 L:leather l:leather=1 W:wood v:wood=1 V:wood=4 r:red=3 R:red u:red=1 i:iron I:iron-1 j:iron=1 "
       "K:dark c:cloth C:cloth-1 t:linen T:linen=1 o:stone O:stone=1 Q:stone=4 E:ember=4 e:ember=3 q:ember=3@0.3~ p:purple P:purple-1 d:earth D:earth=1 a:tan f:#ffd890 ")

# ---- trolls: they sit, wide and patient, one palm open
def troll(g, k=1.0, dx=0, dy=0, belly="S", palm=True):
    """A sitting troll for a canvas of 28 pixels."""
    P_, R_ = places(k, dx, dy)
    E_ = lambda x, y, rx, ry, c: g.ell(dx + x * k, dy + y * k, rx * k, ry * k, c)
    E_(13.5, 13, 10.6, 7.4, "S")
    front(g, lambda t: t.ell(dx + 13.5 * k, dy + 18.4 * k, 8.4 * k, 6.6 * k, belly))
    for s in (-1, 1):
        x = 13.5 + s * 6.4
        front(g, lambda t: t.ell(dx + x * k, dy + 23.4 * k, 5 * k, 3.4 * k, "A").rect(round(dx + (x - 3.4 + s * 1.6) * k), round(dy + 24.6 * k), round(6.4 * k), round(2 * k), "H"))
    front(g, lambda t: t.tube("A", P_((4, 11), (2.6, 17), (6, 21)), 3 * k, 2.4 * k).ell(dx + 7 * k, dy + 21.4 * k, 2.6 * k, 2.2 * k, "H"))
    if palm:
        x, y = R_((15, 13.4))[0]
        front(g, lambda t: t.tube("A", P_((23, 11), (25.4, 16), (22, 19)), 2.9 * k, 2.2 * k).rows(x, y, "..h.h.h..\n..h.h.h.h\nh.h.h.h.h\nhhhhhhhhh\n.hhhsshhh\n.hhsssshh\n..hhhhhh."))
    else: front(g, lambda t: t.tube("A", P_((23, 11), (24.6, 17), (21, 21)), 3 * k, 2.4 * k).ell(dx + 20 * k, dy + 21.4 * k, 2.6 * k, 2.2 * k, "H"))
    front(g, lambda t: t.ell(dx + 13.5 * k, dy + 7.4 * k, 5.4 * k, 4.6 * k, "S").ell(dx + 13.5 * k, dy + 8.6 * k, 2 * k, 2 * k, "A"))
    g.dots("E", *R_((11, 6.6), (16, 6.6))).path("s", *R_((9.4, 5.4), (12, 5.6))).path("s", *R_((15, 5.6), (17.6, 5.4))).path("k", *R_((10.6, 10.6), (16.4, 10.6))).dots("w", *R_((11, 9.8), (16, 9.8)))
    return P_, R_


g = G(24); troll(g, .86, 0, -.2)
for x, y, r in ((3, 7, 2.6), (20, 7, 2.6), (6, 5, 1.6), (17, 5, 1.4)): g.ell(x, y, r, r * .62, "M")
g.dots("n", (2, 6), (4, 6), (19, 6), (21, 6), (6, 4)).dots("m", (3, 10), (20, 10), (8, 15), (13, 18)).path("z", (13, 14), (14, 16), (13, 18)).dots("M", (10, 2), (12, 2), (13, 2)).dots("n", (11, 1), (12, 1))
add("toll_troll", g, STR)
g = G(28); troll(g, 1, 0, .4, belly="g")
for x, y in ((9, 15), (12, 18), (16, 15), (17, 20), (10, 21), (13, 14), (14, 22), (5, 12), (3, 16), (22, 12), (24, 15), (7, 10), (20, 9), (6, 24), (20, 24)): g.dots("y", (x, y), (x + 1, y)).dots("G", (x, y + 1), (x + 1, y + 1))
g.path("g", (9, 12), (13, 14), (18, 12)).rows(18, 14, "..y.\n.gyg\ngGgG").dots("y", (11, 5), (15, 4), (13, 3)).rows(10, 0, "y..y..y\nyy.y.yy\nggggggg").ell(3, 26, 2.6, 1.2, "g").ell(25, 26, 2.4, 1.1, "g").dots("y", (2, 25), (25, 25))
add("gilded_troll", g, STR)
g = G(28); troll(g, 1, 0, .4)
front(g, lambda t: t.ell(13.5, 18.4, 11.4, 7.6, "S"))
g.ell(13.5, 19.6, 1.2, 1.4, "z").path("s", (6, 22), (13, 25), (21, 22)).path("s", (5, 15), (9, 13)).path("s", (22, 15), (18, 13)).path("k", (9, 11), (18, 11)).path("k", (10, 12), (17, 12)).dots("w", (10, 10), (12, 12), (15, 12), (17, 10)).rows(0, 18, ".rr..\nrrrr.\nrrrrb\n.rrbb") .rows(22, 17, "..aa.\n.aVVa\naVaVa\n.aaa.").dots("M", (4, 8), (5, 8), (21, 8), (23, 9)).dots("b", (3, 26), (24, 26), (25, 25), (2, 25))
add("mountain_belly", g, STR)
g = G(28); troll(g, 1, 0, .4, palm=False)
g.rect(7, 13, 13, 11, "l").path("0", (7, 13), (20, 13)).dots("r", (9, 16), (12, 19), (16, 17), (11, 22), (17, 21), (14, 15)).dots("u", (10, 17), (13, 20), (15, 22), (8, 20)).ell(7, 21.6, 2.8, 2.4, "R").ell(20, 21.6, 2.8, 2.4, "R").path("r", (7, 24), (7, 26)).px(20, 25, "r").poly([(19, 5), (27, 3), (27.6, 13), (21, 13.6)], "o").path("Q", (21, 13), (27, 12)).path("r", (22, 12), (26, 11)).rect(22, 13, 2, 9, "v").ell(23, 21, 2, 1.8, "R").dots("r", (11, 7), (16, 7))
add("gate_butcher", g, STR.replace(":troll", ":troll-1").replace("s:troll-1=1", "s:troll=1").replace("z:troll-1=0", "z:troll=0").replace("E:ember=4", "E:red=4"))
g = G(32); troll(g, 1.14, 0, .6)
def book(x, y, c, w=4, h=5): g.rect(x, y, w, h, c).rect(x + w - 1, y + 1, 1, h - 2, "t").px(x + 1, y + 1, "g")
def lantern(x, y0, y): g.path("l", (x, y0), (x, y)).rect(x - 1, y, 3, 1, "j").rect(x - 1, y + 1, 3, 3, "f").px(x, y + 2, "x").rect(x - 1, y + 4, 3, 1, "j")
for x, y, c in ((2, 15, "R"), (6, 17, "p"), (26, 13, "c"), (11, 17, "M"), (16, 19, "R"), (22, 20, "p")): book(x, y, c)
for x, y0, y in ((4, 7, 10), (28, 6, 8), (9, 9, 13), (23, 9, 13)): lantern(x, y0, y)
g = front(g, lambda t: t.rect(18, 17, 9, 6, "t")); g.path("T", (22, 17), (22, 22)).path("T", (19, 19), (21, 19)).path("T", (24, 19), (26, 19)).path("T", (19, 21), (21, 21)).path("T", (24, 21), (25, 21)).path("i", (11, 7), (14, 7), (14, 8), (11, 8)).path("i", (17, 7), (20, 7), (20, 8), (17, 8)).path("z", (14, 7), (17, 7))
g.rect(9, 1, 5, 2, "R").rect(12, 0, 6, 1, "c").rect(10, 0, 3, 1, "t").rect(14, 1, 6, 2, "p").dots("M", (5, 6), (6, 6), (25, 6), (26, 7))
add("lorekeeper", g, STR)

# ---- the Hollowface and what comes after it
MASK = "S:skin+1 s:skin=2 H:hair h:hair=1 c:cloth C:cloth-1 D:cloth=1 T:trim F:rot+1 f:rot=1 e:rot=0 k:#0c0a12 o:#1a1420 l:leather=1 L:leather g:gold=3 x:#fff8f0 r:red=1 0:#1d1a24 K:dark-1 n:#0c0a12@0.45~ q:soul=3@0.35~ E:soul=4 "
add("hollowface", """
.....FFFFFF.....
....FFFFFFFF....
....FFkkkkFF....
....FkkkkkkF....
....FkkkkkkF....
.....FkkkkF.....
......FFFF..SSS.
....cccccc.HHSSS
...FccTTccFHoSoS
...FccTTccFFSSSS
...F.cccc.FFSooS
...F.llgl..f.SS.
...f.cccc.......
.....LL.LL......
.....LL.LL......
....lll.lll.....
""", MASK, hand=[5, 12])
g = G(28)
g.poly([(13.5, 5), (6, 12), (2, 26.6), (25, 26.6), (21, 12)], "K").twin(lambda t: t.tube("K", [(8, 12), (4, 17), (5, 21)], 2.4, 1.8).ell(5, 22, 1.4, 1.6, "F"))
def face(x, y, s="S", hair="H", mood=0):
    g.rows(x, y, [".hhhh.\nhSSSSh\nhoSoSh\n.SSSS.\n.SooS.\n..SS..", ".hhhh.\nhSSSSh\nhoSoSh\n.SSSS.\n.oSSo.\n..oo..", ".hhhh.\nhSSSSh\nhSSSSh\n.ooSo.\n.SSSS.\n..oo.."][mood].replace("S", s).replace("h", hair))
g.ell(13.5, 6.4, 4.6, 5, "F").ell(13.5, 7, 3, 3.4, "k")
face(5, 13, "S", "H", 0); face(16, 12, "s", "h", 1); face(10, 18, "S", "L", 2); face(18, 20, "S", "H", 0); face(3, 20, "s", "l", 1)
g.path("g", (9, 11), (13, 13), (18, 11))
add("many_face", g, MASK, hand=[22, 22])
# At first sight a person like any other. One eye sits too low, and the smile is a little too wide.
person("perfect_copy", HUMAN.replace("....SSSoSSoS....\n....SSSSSSSS....\n.....SSssSS.....", "....SSSoSSSS....\n....SSSSSSoS....\n....rrrrrrrr...."), 4, NOBEARD, 2, legend=BODY + "r:#5c2430 ", body="perfect_copy", hand=[13, 14])
g = G(32)                                                   # a father, a mother and a child with one and the same face
g.ell(15.5, 28.6, 15, 2.6, "n")
def member(x, y, h, w, c, hair, long=False):
    front(g, lambda t: (t.poly([(x - w, y + 6), (x - w - 1, y + h), (x + w + 1, y + h), (x + w, y + 6)], c), t.rect(round(x - 2.5), round(y), 6, 7, "S"), t.rect(round(x - 3), round(y - 1), 7, 3, hair), long and t.rect(round(x - 4), round(y), 2, 9, hair).rect(round(x + 4), round(y), 2, 9, hair)))
    X, Y = round(x - 2.5), round(y)
    g.dots("k", (X + 1, Y + 3), (X + 4, Y + 3)).path("r", (X, Y + 5), (X + 5, Y + 5)).dots("x", (X + 2, Y + 5), (X + 3, Y + 5))
member(7, 4, 24, 4, "c", "h"); member(24, 6, 22, 4, "T", "H", True); member(15.5, 14, 14, 3, "C", "h")
g.path("S", (11, 18), (12, 21), (13, 22)).path("S", (20, 18), (19, 21), (18, 22)).path("F", (8, 27), (12, 30), (15, 28)).path("F", (24, 27), (20, 30), (16, 28)).path("f", (15, 28), (16, 30)).dots("f", (12, 30), (20, 30))
add("household", g, MASK)

# ---- worms that think for others
WRM = "S:pink+1 s:pink=1 d:pink=0 w:white=4 W:white=3@0.6~ k:#17131f r:red=4 g:gold G:gold=1 y:gold=4 R:red n:red=1 F:white f:rot K:dark G2:goblin ".replace("G2:goblin ", "") + "O:goblin o:goblin=1 U:fur u:fur=1 E:soul=4 0:#1d1a24 b:skin B:hair t:bone "
add("threadling", """
................
.........SSS....
........SSSSS...
........SkSkS...
........SSSSS...
.W.......SrS....
..W.....SSS.....
.W.....SSS......
......SSSs......
.W...SSSs..SSs..
..W.SSSs..SSsS..
.W..SSs..SSs.S..
....SSSSSSSs..W.
.....SSSSSs..W..
..............W.
""", WRM)
g = G(24)
g.tube("S", [(4, 6), (9, 2.6), (15, 3), (19, 6), (17, 9)], 2.6, 2.2).path("s", (6, 7), (10, 5), (15, 6)).ell(17, 9, 3, 2.7, "S").dots("k", (16, 9), (18, 9), (17, 7)).dots("r", (16, 11), (17, 11), (18, 11)).tube("S", [(4, 6), (2, 9), (3, 12)], 2, .7)
for x, y in ((4, 15), (7, 14), (10, 15), (13, 15), (16, 16), (19, 16)): g.path("W", (x if x < 12 else x - 1, 6), (x, y))
g.rows(3, 14, "O.OOO.O\n.OkOkO.\n..OOO..\n.OOOOO.\nO.OOO.O\n..O.O..\n.OO.OO.").rows(12, 17, "U.....UU.\n.U.UUUUkU\n..UUUUUUU\n..UuUUU..\n..U.U.U..")
g.dots("w", (4, 14), (9, 18), (6, 14), (14, 18), (19, 17))
add("puppeteer", g, WRM)
g = G(28)
front(g, lambda t: t.poly([(9, 14), (5, 27), (22, 27), (18, 14)], "R").rect(9, 9, 9, 7, "b").poly([(8, 13), (13.5, 21), (19, 13)], "F"))
g.path("k", (11, 11), (12, 11)).path("k", (15, 11), (16, 11)).rect(11, 14, 5, 5, "B").path("n", (13, 21), (13, 27)).dots("k", (10, 15), (13, 17), (17, 15)).rect(8, 7, 11, 3, "g").dots("y", (9, 7), (13, 7), (18, 7)).dots("E", (13, 8), (10, 8), (16, 8)).twin(lambda t: t.poly([(8, 7), (8, 3), (10, 6.6)], "g").tube("R", [(8, 16), (5, 21)], 2.2, 1.8).ell(5, 22.6, 1.5, 1.4, "b"))
g.tube("S", [(14, 8), (12, 4), (16, 2), (20, 4), (22, 9)], 2, 1.7).ell(22, 9.6, 2.6, 2.5, "S").dots("k", (21, 9), (23, 9)).dots("r", (22, 11), (21, 11), (23, 11)).path("s", (12, 5), (15, 4), (19, 5)).rows(20, 5, "y.y.y\nggggg").path("W", (12, 7), (8, 12), (6, 20)).path("W", (17, 7), (20, 14), (22, 20))
add("crown_worm", g, WRM)

# ---- moths that eat metal
g = G(20); moth(g, .83, 0, .6, up="F", low="d")
g.twin(lambda t: t.dots(".", (3, 7), (5, 9), (2, 9), (5, 15)).dots("e", (1, 4), (4, 5), (6, 7), (4, 12), (4, 16)).dots("f", (2, 5), (7, 9))).dots("k", (8, 5), (11, 5))
add("rust_moth", g, INS.replace("F:moth ", "F:centipede ").replace("d:moth=1", "d:centipede=1").replace("f:moth+1", "f:centipede+1") + "e:iron=3 ")
g = G(24); moth(g, 1, 0, .4, low="F")
g.twin(lambda t: t.path("E", (2, 5), (5, 5), (5, 9), (2, 9)).path("E", (8, 7), (8, 11)).path("E", (7, 9), (9, 9)).path("e", (5, 16), (7, 19)).path("e", (7, 16), (5, 19)).dots("x", (2, 5), (8, 9), (6, 17)).dots("q", (1, 1), (0, 14), (2, 21))).dots("k", (10, 6), (13, 6))
add("rune_moth", g, INS.replace("F:moth ", "F:iron ").replace("d:moth=1", "d:iron=1").replace("f:moth+1", "f:iron+1"))
g = G(28); moth(g, 1.16, .2, .4, low="d", body="L")
g.twin(lambda t: t.poly([(13, 6), (7, 3), (1, 2), (6, 8), (12, 11)], "f").path("L", (2, 3), (7, 6), (12, 9)).path("L", (3, 12), (9, 12)).path("e", (5, 9), (8, 10)).dots("q", (1, 17), (3, 22), (9, 26)))
g.poly([(11.4, 11), (15.6, 11), (15, 23), (13.5, 27.6), (12, 23)], "t").path("T", (14, 12), (14, 25)).path("x", (13, 12), (13, 22)).rect(9, 9, 10, 2, "g").dots("y", (9, 9), (18, 9)).rect(13, 5, 2, 4, "l").ell(13.5, 4, 1.4, 1.3, "g").dots("r", (12, 7), (15, 7)).dots("E", (13, 10), (14, 10))
add("relic_moth", g, INS.replace("F:moth ", "F:iron ").replace("d:moth=1", "d:iron=1").replace("f:moth+1", "f:iron+1") + "l:leather=2 L:iron=1 y:gold=4 ")

# ---- crabs that live in what others leave behind
CRB = STR.replace("S:troll A:troll H:troll s:troll=1 z:troll=0", "S:crab A:crab H:crab s:crab=1 z:crab=0") + "N:#ffd98a F:flame=3 "
def crab(g, k=1.0, dx=0, dy=0, claw=1.0):
    """Legs, claws and stalked eyes, for a canvas of 28 pixels. The shell is drawn afterwards."""
    P_, R_ = places(k, dx, dy)
    g.twin(lambda t: [t.tube("s", P_(*q), 1 * k, .7 * k) for q in (((9, 21), (4, 19), (1.6, 25)), ((10, 22), (6, 22), (5, 27)), ((11, 22), (9, 24), (9, 27)))])
    g.ell((g.w - 1) / 2, dy + 21 * k, 8.4 * k, 4 * k, "S")
    g.twin(lambda t: t.tube("A", P_((7, 20), (2.6, 16)), 1.5 * k, 1.3 * k).ell(dx + 2.8 * k, dy + 13 * k, 2.8 * k * claw, 3.4 * k * claw, "A").poly(P_((2.8, 14), (1.6, 7.6), (4.4, 7.6)), "."))
    g.twin(lambda t: t.path("s", *R_((11, 19), (10.6, 17))).dots("x", *R_((10.6, 16))).px(R_((10.6, 16))[0][0], R_((10.6, 16))[0][1] - 1, "k"))
    return P_, R_


g = G(16); crab(g, .56, 0, -.2)
front(g, lambda t: t.rows(4, 2, "..bbbb..\n.bbbbbb.\nbbbbbbbb\nbbbbbbbb\nbkkbbkkb\nbkkbbkkb\n.bbkkbb.\n..kbbk.."))
add("skull_crab", g, CRB)
g = G(24); crab(g, .86, 0, .4)
front(g, lambda t: t.rows(5, 2, "..WWWWWWWWWW..\n.WWWWWWWWWWWW.\n.iWWWWWWWWWWi.\n.iWWWWWWWWWWi.\niiiiiiggiiiiii\n.vvvvvgkvvvvv.\n.iWWWWggWWWWi.\n.iWWWWWWWWWWi.\n.iWWWWWWWWWWi.\n.iiiiiiiiiiii."))
g.dots("g", (4, 14), (20, 15)).dots("y", (3, 23), (18, 23))
add("chest_crab", g, CRB)
g = G(28); crab(g, 1, 0, .4, 1.1)
front(g, lambda t: t.rect(6, 9, 16, 8, "t").poly([(3.6, 9.4), (8, 1), (20, 1), (24.4, 9.4)], "R"))
for y in (3, 5, 7): g.path("u", (6, y), (22, y))
g.path("r", (8, 1), (19, 1)).rect(6, 9, 1, 8, "v").rect(21, 9, 1, 8, "v").rect(6, 13, 16, 1, "v").rect(12, 11, 4, 6, "W").px(15, 14, "g")
for x in (8, 18): g.rect(x, 10, 3, 3, "v").rect(x, 10, 2, 2, "N")
g.rect(18, 0, 3, 3, "O").dots("M", (6, 16), (7, 16), (20, 16), (10, 16))
add("house_crab", g, CRB)
g = G(32); crab(g, 1.14, .1, .8, 1.2)
front(g, lambda t: t.rect(8, 7, 16, 12, "o").rect(5, 3, 6, 15, "o").rect(21, 3, 6, 15, "o").rect(13, 0, 6, 10, "o"))
for y in range(3, 19, 3):
    for x in range(5, 27, 4):
        if g.a[y][x + (y % 2) * 2] == "o": g.px(x + (y % 2) * 2, y, "O").px(x + 1 + (y % 2) * 2, y, "O")
for x in (5, 9, 21, 25): g.rect(x, 1, 2, 3, "Q")
for x in (13, 17): g.rect(x, 0, 2, 2, "Q")
for x in (11, 14, 17, 20): g.rect(x, 6, 2, 2, "Q")
g.rect(14, 12, 4, 7, "v").rect(13, 11, 6, 1, "O").rect(7, 8, 2, 3, "N").rect(23, 8, 2, 3, "N").rect(15, 3, 2, 3, "N").rect(7, 13, 2, 2, "N").rect(4, 0, 1, 3, "v").rect(1, 0, 3, 2, "R").rect(27, 0, 1, 3, "v").rect(28, 0, 3, 2, "R").dots("M", (6, 17), (7, 17), (25, 16), (10, 18), (22, 18), (21, 18)).dots("g", (15, 15))
add("keep_crab", g, CRB)

# ---- people of the deep: pale, with wide dark eyes that have never seen the sun
person("deepborn", """
.....SSSSSS.....
.....SSSSSS.....
....SSSSSSSS....
..e.SooSSooSe...
...eSooSSooS....
.....SSssSS.....
......NNNN......
....AUUUUUUA....
....A.UUUU.A....
....A.UUUU.A....
....AUUUUUUA....
....HPPPPPPH....
.....PP..PP.....
.....SS..SS.....
""", 4, {k: NOBEARD[k] for k in ("short", "long", "braid", "bun", "bob")}, 2, legend=BODY.replace(":skin", ":deep_skin").replace("U:linen", "U:earth+1").replace("o:#1a1420", "o:#241c30"), body="deepborn", hand=[13, 14])
for l in SPRITES["deepborn"]["layers"]:
    if l.get("tint") == "hair": l["tint"] = "pale_hair"

# ---- the choir of the pools
CHO = "S:tide_skin s:tide_skin=1 h:tide_skin=4 D:tide_skin-1 F:tide_skin=4@0.75 f:tide_skin=1 k:#17131f o:#101c30 w:white=4 p:pink=3 g:gold G:gold=1 E:element=4 e:element=3 q:element=3@0.35~ x:#ffffff b:blue=4@0.8~ B:blue=3@0.6~ 0:#1d1a24 c:cloth C:cloth-1 W:white y:gold=4 "
add("choir_singer", """
......SSSS......
..F..SSSSSS..F..
..FF.SSSSSS.FF..
...FFoSSSoSFF...
....SSSSSSSS....
.....SSooSS.....
......SooS......
....SSSSSSSS....
...SSShhhhSSS...
...SS.hhhh.SS...
...S..hhhh..S...
....SSShhSSS....
.....DDDDDD.....
....DDDDDDDD....
...FFF.DD.FFF...
..FF...FF...FF..
""", CHO, hand=[12, 10])
g = G(24)
g.twin(lambda t: t.poly([(9, 6), (3, 1), (4, 6), (1, 8), (5, 11), (9, 10)], "F"))
front(g, lambda t: t.poly([(8, 11), (6, 19), (9, 22.6), (14, 22.6), (17, 19), (15, 11)], "S").poly([(10, 12), (9, 21), (14, 21), (13, 12)], "h").tube("S", [(8, 12), (4, 14), (2, 10)], 1.5, 1.1).tube("S", [(15, 12), (19, 14), (21, 10)], 1.5, 1.1).ell(11.5, 7, 3.8, 4, "S"))
g.dots("o", (9, 6), (10, 6), (13, 6), (14, 6)).ell(11.5, 9.4, 1.4, 1.6, "o").poly([(6, 20), (1, 23.6), (9, 23.6)], "F").poly([(17, 20), (22, 23.6), (14, 23.6)], "F").rows(9, 1, ".EE.\nExxE").path("e", (9, 15), (11, 17), (14, 15))
for x, y in ((1, 5), (21, 5), (0, 15), (22, 16)): g.rows(x, y, "bb\nb.\nb.")
add("choir_soloist", g, CHO)
g = G(28)
g.twin(lambda t: t.poly([(11, 6), (5, 0), (5, 5), (1, 6), (5, 11), (11, 11)], "F"))
front(g, lambda t: t.poly([(10, 12), (7, 20), (3, 27), (24, 27), (20, 20), (17, 12)], "C").poly([(12, 13), (10, 27), (17, 27), (15, 13)], "h").tube("C", [(9, 13), (5, 16), (3, 12)], 1.9, 1.5).tube("C", [(18, 13), (22, 15), (24, 10)], 1.9, 1.5).ell(13.5, 7.6, 4.2, 4.4, "S").ell(3, 10.6, 1.3, 1.5, "S").ell(24.2, 8.6, 1.3, 1.5, "S"))
g.dots("o", (11, 7), (12, 7), (15, 7), (16, 7), (13, 10), (14, 10)).path("w", (25, 7), (27, 1)).path("g", (10, 13), (13, 16), (14, 16), (17, 13)).rows(10, 1, "g..gg..g\ngggEEggg").path("g", (4, 26), (23, 26)).dots("e", (13, 18), (14, 20), (13, 22), (14, 24))
for i in range(12): g.px(3 + i * 2, round(4 + 2 * math.sin(i * .9)) if not 7 < 3 + i * 2 < 20 else 0, "B")
add("choir_conductor", g, CHO, hand=[24, 9])
g = G(32)                                                   # her dress is the sea; small singers swim in it
g.poly([(15.5, 12), (4, 22), (0, 31), (31, 31), (27, 22)], "D").twin(lambda t: t.poly([(12, 8), (4, 1), (5, 7), (1, 9), (5, 13), (12, 13)], "F").poly([(12, 15), (6, 24), (4, 31), (10, 31), (13, 22)], "S"))
front(g, lambda t: t.poly([(12, 12), (11, 20), (20, 20), (19, 12)], "S").tube("S", [(11, 13), (6, 16), (3, 13)], 1.9, 1.5).tube("S", [(20, 13), (25, 16), (28, 13)], 1.9, 1.5).ell(15.5, 8, 4.4, 4.6, "S"))
g.dots("o", (12, 7), (13, 7), (18, 7), (19, 7)).path("o", (15, 10), (16, 10)).rows(10, 0, "h..h.hh.h..h\nhh.hhEEhh.hh\n.hhhExxEhhh.\n...hhhhhh...").path("h", (12, 14), (15, 17), (16, 17), (19, 14)).ell(15.5, 15, 1.2, 1.2, "E")
for y, a_ in ((21, 1), (24, 2.4), (27, .4), (30, 1.8)):
    for x in range(2, 30):
        if g.a[y][x] in "DS" and math.sin(x * .8 + a_) > .1: g.px(x, y + (math.sin(x * .8 + a_) > .8), "F")
for x, y in ((8, 26), (20, 25), (14, 28), (24, 29)): g.rows(x, y, "hh.\nohf\n.hh")
g.dots("b", (1, 18), (30, 18), (3, 5), (28, 4), (0, 24), (31, 24))
add("tidemother", g, CHO, hand=[28, 13])

# ---- coins with legs. At rest a coin beetle shares its picture with the coin.
COIN = """
................
................
.....gggggg.....
....gyyyyyyG....
...gyyxyyyygG...
..gyyxGGGGyygG..
..gyyGgyyyGygG..
..gyyGyGGyGygG..
..gyyGyGGyGygG..
..gyyGgyygGygG..
..gyyyGGGGyggG..
...gyyyyyygGG...
....ggggggGG....
.....GGGGGG.....
................
"""
SECTION[0] = "items"
add("item_gold_coin", G(16).rows(0, 0, COIN), "g:gold=3 y:gold=4 G:gold=2 x:#ffffff ")
SECTION[0] = "strange"
SPRITES["coin_beetle"] = {"layers": SPRITES["item_gold_coin"]["layers"]}
g = G(16)
g.twin(lambda t: t.path("k", (4, 9), (1, 7)).path("k", (4, 11), (1, 11)).path("k", (5, 12), (3, 15)).poly([(7, 4), (2, 1), (1, 7), (4, 11), (7, 11)], "y").path("G", (3, 3), (3, 8)).path("g", (5, 4), (5, 10)))
g.ell(7.5, 8.4, 2.4, 4.4, "K").ell(7.5, 4.2, 1.9, 1.7, "K").dots("r", (6, 4), (9, 4)).path("j", (6, 7), (9, 7)).path("j", (6, 9), (9, 9)).path("j", (6, 11), (9, 11)).path("k", (6, 2), (5, 0)).path("k", (9, 2), (10, 0))
add("coin_beetle_open", g, STR + "y:gold G:gold=1 ")
g = G(24); beetle(g, .98, 0, 1.4, shell="g", body="G", head="G")
g.ell(9.4, 11.4, 4.6, 3.8, "0", only="g").ell(9.4, 11.4, 4, 3.2, "y").rows(7, 9, ".GGG.\nGyyyG\nGyGyG\n.GGG.").dots("x", (6, 9), (15, 9)).path("m", (22, 16), (23, 18), (22, 19)).dots("g", (1, 22), (2, 22), (17, 23), (18, 23))
add("gold_beetle", g, INS + "y:gold=4 ")
g = G(28)
g.ell(12, 24, 12, 3.4, "g")
beetle(g, 1.16, 0, .6, shell="g", body="G", head="G")
for x, y in ((6, 12), (11, 9), (12, 15), (17, 12), (6, 17)): g.ell(x, y, 2.3, 2.1, "0", only="g").ell(x, y, 1.8, 1.6, "y").px(x, y, "G")
for x, y in ((2, 24), (6, 26), (11, 25), (16, 26), (20, 25), (9, 23)): g.rect(x, y, 3, 1, "y").rect(x, y + 1, 3, 1, "G")
g.rows(18, 8, "y..y..y\nyy.y.yy\nygErEgy\nggggggg").path("m", (25, 19), (27, 20), (26, 23)).dots("x", (9, 8), (3, 25), (17, 26))
add("mint_queen", g, INS + "y:gold=4 E:ember=4 ")

# ---- weapons that woke up
WPN = "t:steel=4 T:steel=3 d:steel=2 D:steel=1 g:gold G:gold=1 y:gold=4 l:leather L:leather=1 w:#f8f2e0 k:#17131f E:ember=4 e:ember=3 q:ember=3@0.3~ r:red=3 R:red=1 j:iron=1 c:cloth-1 C:cloth=1 S:skin s:skin=1 0:#1d1a24 K:dark P:purple-1 v:#120c1c "
g = G(24)
g.poly([(9.6, 13), (13.6, 13), (13, 21), (11.6, 23.8), (10.2, 21)], "T").path("t", (10, 13), (10, 20)).path("d", (12, 13), (12, 21)).dots("D", (13, 15), (10, 18), (12, 19)).poly([(3, 9), (20, 9), (17, 13), (6, 13)], "g").dots("y", (3, 8), (20, 8), (4, 9), (19, 9)).ell(11.5, 10.8, 3, 2, "w").ell(12, 10.8, 1.3, 1.6, "E").px(12, 10, "k").px(12, 11, "k").path("G", (8, 9), (11, 8), (12, 8), (15, 9)).rect(11, 3, 2, 5, "l").dots("L", (11, 4), (12, 6), (11, 7)).ell(11.5, 2, 1.6, 1.5, "g")
for x, y in ((5, 16), (7, 19), (17, 17), (16, 20), (3, 13), (20, 14), (8, 5), (16, 4)): g.rows(x, y, "q\nq")
g.dots("e", (6, 18), (17, 16), (15, 5))
add("whispering_thing", g, WPN)
g = G(28)                                                   # the blade walks, the servant only carries it
front(g, lambda t: t.poly([(8, 11), (4, 26), (17, 26), (14, 11)], "c").ell(10.5, 8.6, 4, 4.2, "c").rect(6, 25, 4, 2, "L").rect(12, 25, 4, 2, "L"))
g.ell(11.4, 9.2, 2.4, 2.8, "v").dots("s", (11, 9), (13, 9)).path("C", (9, 14), (8, 24)).path("C", (13, 14), (13, 24)).tube("c", [(9, 14), (15, 16), (19, 15)], 1.6, 1.3)
g.poly([(17, 13), (18.6, 0), (22, -2), (25.4, 0), (25, 13)], "T").path("t", (18, 12), (19, 2), (21, 0)).path("d", (24, 12), (24, 2)).path("R", (21, 11), (21, 3)).dots("D", (18, 6), (25, 8), (18, 10)).poly([(12, 11), (28, 11), (26, 16), (15, 16)], "g").dots("y", (13, 11), (27, 11)).ell(20.6, 13.4, 3.4, 2.2, "w").ell(20.2, 13.4, 1.6, 1.9, "r").path("k", (20, 12), (20, 14)).rect(20, 16, 2, 6, "l").ell(20.6, 23, 1.6, 1.5, "g").ell(20, 17.4, 1.7, 1.4, "S").dots("q", (15, 4), (15, 8), (27, 4), (26, 18), (17, 20), (24, 21))
add("walking_weapon", g, WPN)

# ---- the one bird that cannot stay dead
def great_bird(g, body, wing, tip, crest, eye="k"):
    """Wings raised, seen from the front, for a canvas of 32 pixels."""
    feathers(g, (13, 15), (6, 6), [(4, -1), (0, 2), (-1, 8), (0, 14), (3, 19), (7, 21)], wing, tip, 1.15)
    for x, y in ((9, 31), (12, 32), (15.5, 32.6), (19, 32), (22, 31)): g.poly([(15.5 + (x - 15.5) * .3, 19), (x - 1.6, y - 2), (x, y), (x + 1.6, y - 2)], tip if x in (12, 19) else wing)
    front(g, lambda t: t.ell(15.5, 16, 4.2, 6.2, body).tube(body, [(15.5, 12), (15, 8), (17, 5.4)], 2.4, 2).ell(17, 5, 2.7, 2.5, body))
    g.poly([(19, 4), (23, 5.6), (19, 6.8)], "g").px(18, 4, eye).dots("G", (22, 6)).path("g", (14, 22), (13, 24)).path("g", (17, 22), (18, 24))
    for p, q in (((15, 3), (12, -1)), ((16, 3), (15, -1)), ((17, 3), (18, -1))): g.path(crest, p, q)
    return g


BIR = "A:stone B:stone-1 b:stone+1 g:gold G:gold=1 k:#17131f E:ember=4 e:ember=3 o:flame=4 O:flame=3 f:flame=2 F:flame=1 x:#ffffff q:flame=3@0.35~ Q:flame=4@0.5~ 0:#1d1a24 K:dark "
g = G(32); great_bird(g, "A", "A", "B", "e")
for x, y in ((6, 8), (25, 8), (3, 14), (28, 14), (13, 17), (17, 14), (12, 29), (19, 29), (9, 13), (22, 13)): g.px(x, y, "e").px(x, y + 1, "f")
g.dots("b", (1, 24), (4, 27), (29, 25), (27, 28), (2, 3), (30, 21)).px(18, 4, "E")
add("ashbird", g, BIR)
g = G(32); great_bird(g, "O", "O", "f", "o", "x")
g.twin(lambda t: t.path("o", (12, 13), (6, 6), (3, 2)).path("o", (10, 15), (2, 13)).dots("Q", (1, 21), (0, 5), (5, 24), (9, 26), (8, 1))).ell(15.5, 15, 2, 3, "o").dots("x", (15, 14), (16, 14)).path("o", (15, 22), (15, 31))
add("sunbird", g, BIR)
g = G(32); great_bird(g, "K", "K", "N", "m", "m")
g.twin(lambda t: t.dots("x", (4, 5), (2, 10), (7, 9), (5, 15), (9, 18), (3, 2), (10, 12)).dots("m", (6, 12), (1, 6), (8, 4)).dots("u", (0, 20), (2, 24), (6, 26))).ell(15.5, 15, 1.7, 2, "m").ell(16.2, 14.6, 1.4, 1.6, "K").dots("x", (13, 28), (18, 29), (15, 25), (16, 19))
add("nightbird", g, BIR + "K:shade-1 N:shade=1 m:white=4 u:shade=4@0.6~ ")
g = G(32); great_bird(g, "R", "R", "r", "y")
g.twin(lambda t: t.path("y", (12, 14), (6, 7), (4, 2)).path("y", (11, 17), (3, 16)).dots("y", (3, 6), (2, 11), (6, 18))).ell(15.5, 16, 2.6, 3.8, "t").dots("T", (15, 14), (16, 16), (15, 18)).path("y", (13, 11), (18, 11)).dots("Q", (2, 24), (29, 24), (10, 28), (21, 28)).path("y", (15, 23), (15, 30))
add("hearthbird", g, BIR + "R:leather+1 r:leather t:tan=4 T:tan=2 y:gold=3 ")
SECTION[0] = "items"
add("item_ash", """
................
.......s........
......s.........
.......s........
................
.......S........
.....SSSSS......
....SSsSSSS.....
...SSSSeSSSS....
..SSsSeoeSSsS...
.SSSSSSeSSSSSS..
SSSsSSSSSsSSSSS.
.SSSSsSSSSSSSS..
""", ITEM + "S:stone+1 s:stone=3 e:flame=2 o:flame=4 ")
SECTION[0] = "strange"

# ---- those who eat dreams
DRM = "K:dark k:#17131f W:linen+1 w:linen=2 s:dark=1 P:pink=2 E:element=4 e:element=3 q:shade=4@0.55~ Q:shade=3@0.3~ m:shade=4~ n:shade=2 x:#ffffff N:shade-1 D:shade=1 g:gold L:pelt+1 l:pelt d:pelt=1 M:green=3 a:#e8a0b0 y:gold=4 0:#1d1a24 j:iron=2 i:iron=3 "
def tapir(g, k=1.0, dx=0, dy=0, front_="K", back="W", head="K", belly=1.0):
    """A heavy, quiet animal with a short trunk, for a canvas of 24 pixels."""
    P_, R_ = places(k, dx, dy)
    E_ = lambda x, y, rx, ry, c: g.ell(dx + x * k, dy + y * k, rx * k, ry * k, c)
    g.tube("s", P_((9, 16), (9, 20.4)), 1.6 * k, 1.4 * k).tube("s", P_((16, 15), (16, 20.4)), 1.6 * k, 1.4 * k)
    E_(9.6, 13, 7 * belly, 5.4 * belly, back); E_(15.4, 12.6, 4, 4.8, front_)
    g.tube(back, P_((6, 16), (5.6, 20.4)), 1.9 * k, 1.5 * k).tube(front_, P_((14, 16), (13.4, 20.4)), 1.8 * k, 1.5 * k)
    E_(18.6, 9.4, 3.4, 3.2, head); g.tube(head, P_((20.4, 10), (22.6, 12), (22, 14.4)), 1.4 * k, .9 * k).ell(dx + 16.6 * k, dy + 6.2 * k, 1.3 * k, 1.5 * k, head).ell(dx + 19.4 * k, dy + 5.8 * k, 1.2 * k, 1.4 * k, head)
    return P_, R_


g = G(24); tapir(g)
g.path("k", (18, 9), (20, 9)).dots("P", (16, 6), (19, 6)).path("w", (5, 11), (9, 9), (13, 10))
for x, y in ((3, 5), (9, 2), (13, 5), (21, 3)): g.rows(x, y, ".m.\nmxm\n.m.") if (x + y) % 2 == 0 else g.rows(x, y, "mm\nm.")
g.path("q", (22, 16), (20, 18), (22, 20), (20, 22)).dots("q", (1, 9), (6, 3), (17, 2), (23, 7))
add("dream_tapir", g, DRM)
g = G(28); tapir(g, 1.14, -.4, 1.4, front_="N", back="D", head="N", belly=1.06)
g.dots("E", (21, 11), (22, 11)).path("n", (4, 12), (9, 10), (15, 11))
for x, y in ((4, 14), (8, 13), (12, 15), (8, 18)): g.ell(x, y, 1.7, 1.6, "k").dots("x", (x - 1, y), (x + 1, y)).px(x, y + 1, "P")
for x, y0, y in ((5, 9, 3), (11, 8, 1), (16, 8, 3)): g.path("j", (x, y0), (x, y + 4)).ell(x, y + 2, 2, 2.1, "q").px(x, y + 2, "E").rect(x - 1, y, 3, 1, "i").rect(x - 1, y + 4, 3, 1, "i")
g.dots("q", (26, 19), (25, 21), (27, 23), (1, 20), (2, 24), (24, 5), (26, 7))
add("nightmare_keeper", g, DRM)
g = G(28); tapir(g, 1.14, -.4, 1.4, front_="L", back="L", head="L", belly=1.08)
g.path("d", (20, 11), (22, 12)).path("d", (21, 12), (22, 12)).dots("P", (18, 8), (21, 8)).ell(9, 10, 4.6, 1.8, "M").dots("a", (6, 9), (10, 8), (13, 10)).dots("y", (8, 9), (12, 9)).dots("x", (7, 10), (11, 10)).path("l", (5, 16), (9, 18), (13, 17)).dots("a", (19, 6), (17, 8)).px(18, 6, "y")
for x, y in ((2, 4), (9, 2), (16, 1), (24, 5), (23, 20), (1, 22)): g.rows(x, y, ".m.\nmxm\n.m.")
add("gentle_forgetter", g, DRM)

# ---- whales of stone
WHL = "S:stone+1 s:stone=1 z:stone=0 T:stone b:stone=4 B:stone=3 E:element=4 e:element=3 k:#17131f m:green=2 M:green=3 n:green=1 v:green-1 W:wood w:wood=1 R:red u:red=1 N:#ffd98a t:linen q:element=3@0.3~ d:earth D:earth=1 x:#ffffff g:gold o:blue=3 O:blue=4 0:#1d1a24 "
def whale(g, k=1.0, dx=0, dy=0):
    """It swims to the right, for a canvas of 28 pixels."""
    P_, R_ = places(k, dx, dy)
    g.tube("S", P_((10, 17), (5, 15), (3, 11)), 3.4 * k, 1.3 * k).poly(P_((3.6, 12), (-.4, 6), (3, 7), (5, 5), (6, 10)), "S")
    g.ell(dx + 16 * k, dy + 16 * k, 11 * k, 7.2 * k, "S")
    g.poly(P_((8, 19), (14, 23), (22, 22.6), (26.6, 18), (18, 19.6)), "b")
    for x in (12, 15, 18, 21): g.path("B", *R_((x, 20), (x + 1, 22.4)))
    g.path("z", *R_((26, 17), (21, 18.4), (17, 18))).poly(P_((13, 19), (8, 25), (12, 25.4), (17, 20)), "T")
    x, y = R_((22, 15))[0]
    g.dots("k", (x, y), (x + 1, y)).px(x, y - 1, "s")
    g.path("s", *R_((9, 13), (13, 10.6))).path("s", *R_((12, 15), (15, 13), (14, 11))).path("s", *R_((19, 11), (20, 13)))
    return P_, R_


g = G(24); whale(g, .84, .2, -.8)
g.dots("E", (8, 11), (12, 9), (15, 12), (11, 13)).dots("M", (12, 7), (13, 7), (16, 7)).dots("x", (19, 11)).dots("B", (1, 19), (3, 21), (20, 21), (22, 19), (6, 22))
add("stone_calf", g, WHL)
g = G(36); whale(g, 1.28, 0, -1)
g.path("E", (10, 15), (14, 13), (18, 14)).path("E", (22, 13), (24, 16)).path("e", (12, 19), (16, 18)).dots("x", (14, 13), (23, 14)).path("M", (13, 11), (18, 10), (25, 10)).dots("m", (12, 12), (16, 11), (21, 11), (26, 11), (10, 13))
for x, y, h in ((15, 11, 5), (20, 10, 6), (25, 11, 4)): crystal(g, x, y, h, 1.4, -1, "e", "o", "E")
for x, y in ((1, 24), (4, 28), (9, 31), (28, 30), (33, 26), (31, 9), (3, 5)): g.ell(x, y, 1.2, 1, "T").px(x, y, "B")
add("stone_whale", g, WHL)
g = G(48); whale(g, 1.7, .2, 2)                              # it has stopped swimming, and somebody has moved in
g.poly([(9, 21), (14, 15), (24, 13), (36, 14), (43, 20), (36, 21), (24, 19), (14, 21)], "d").path("M", (9, 20), (14, 15), (24, 13), (36, 14), (42, 19)).path("m", (10, 21), (15, 16), (24, 14), (36, 15), (41, 20))
g.rect(26, 7, 8, 7, "t").poly([(24.4, 7.4), (30, 1), (35.6, 7.4)], "R").path("u", (27, 5), (33, 5)).rect(29, 10, 2, 4, "w").rect(27, 9, 1, 2, "N").rect(32, 9, 1, 2, "N").rect(32, 1, 2, 3, "s")
for x, y, r in ((13, 10, 3.6), (18, 7, 4.4), (22, 10, 3), (39, 12, 3)): g.rect(x, y + 1, 2, 6, "w").ell(x + .5, y, r, r * .9, "v").ell(x - .4, y - .8, r * .6, r * .5, "m")
g.path("O", (36, 15), (37, 19), (37, 26)).path("o", (37, 15), (38, 19), (38, 26)).ell(36, 14.6, 1.6, .9, "O").path("E", (14, 25), (20, 23), (26, 25)).path("E", (30, 23), (33, 27)).path("e", (17, 29), (23, 27)).dots("x", (20, 23), (31, 24))
for x, y in ((1, 36), (5, 41), (12, 45), (40, 43), (46, 37), (44, 8), (3, 8)): g.ell(x, y, 1.6, 1.2, "T").px(x, y, "B")
add("island_whale", g, WHL)

# ---- books
BOK = "C:cloth c:cloth=1 D:cloth+1 g:gold G:gold=1 y:gold=4 t:linen=4 T:linen=2 w:white=4 k:#17131f l:leather L:leather=1 i:iron j:iron=1 r:red=3 R:red=1 E:element=4 e:element=3 q:element=3@0.35~ K:dark s:dark=1 P:purple-1 p:purple=1 N:#ffd98a W:wood v:wood=1 x:#ffffff M:green=2 b:blue o:pink=2 0:#1d1a24 S:townstone z:townstone=1 "
g = G(20)
g.path("l", (6, 14), (5, 18), (7, 18)).path("l", (12, 14), (13, 18), (15, 18)).path("l", (3, 9), (1, 12)).path("l", (16, 9), (18, 6))
g.rect(4, 3, 12, 12, "C").rect(4, 3, 2, 12, "c").rect(15, 4, 2, 11, "t").rect(6, 14, 11, 1, "t").path("T", (15, 6), (16, 6)).path("T", (15, 9), (16, 9)).path("T", (15, 12), (16, 12)).rect(6, 4, 9, 1, "D").dots("g", (6, 4), (14, 4), (6, 13), (14, 13), (4, 6), (4, 11)).ell(9, 8, 1.7, 1.7, "w").ell(13, 8, 1.5, 1.7, "w").dots("k", (9, 8), (13, 8), (9, 9), (13, 9)).path("G", (9, 11), (12, 11)).path("r", (12, 15), (12, 17)).dots("E", (2, 2), (18, 2), (1, 5)).dots("q", (4, 0), (15, 1), (17, 4))
add("walking_grimoire", g, BOK)
g = G(28)                                                   # it lies open, and it reads you
g.ell(13.5, 15, 13.4, 11, "q")
front(g, lambda t: t.poly([(13.5, 8), (4, 4), (0, 6), (1, 21), (5, 20), (13.5, 24)], "P").poly([(13.5, 8), (23, 4), (27, 6), (26, 21), (22, 20), (13.5, 24)], "P"))
g.poly([(13, 9), (5, 6), (2, 7.4), (3, 19), (6, 18.6), (13, 22)], "T").poly([(14, 9), (22, 6), (25, 7.4), (24, 19), (21, 18.6), (14, 22)], "T").rect(13, 9, 1, 13, "p")
for y in (9, 11, 17): g.path("L", (4, y), (7, y), (11, y + 2)).path("L", (23, y), (20, y), (16, y + 2))
g.ell(13.5, 14.4, 6.4, 3.8, "k").ell(13.5, 14.4, 5.4, 2.9, "w").ell(13.5, 14.4, 2.5, 2.8, "r").ell(13.5, 14.4, 1.1, 2.2, "k").px(12, 13, "x").twin(lambda t: t.dots("w", (2, 22), (4, 21), (6, 21), (8, 22), (10, 23)).path("i", (0, 12), (3, 14), (1, 17)).dots("j", (1, 13), (2, 16)))
for x, y in ((3, 1), (10, 3), (18, 2), (24, 1)): g.rows(x, y, "e.\nee\n.e")
add("forbidden_volume", g, BOK + "q:purple=3@0.22~ e:purple=4~ ")
g = G(32)                                                   # a quiet hall that walks very slowly
g.poly([(15.5, -1), (30, 7), (1, 7)], "b").rect(3, 6, 26, 2, "S").rect(4, 8, 24, 20, "W").rect(3, 27, 26, 3, "S").rect(2, 29, 28, 2, "z").path("g", (4, 5), (15, 0)).path("g", (27, 5), (16, 0))
for x in (3, 11, 19, 27): g.rect(x, 8, 2, 19, "S").rect(x + 1, 9, 1, 18, "z")
cols = "CRMPbLCRPMb"
for row in range(3):
    y = 9 + row * 6
    for col in range(3):
        if col == 1 and row > 0: continue
        x0 = 5 + col * 8
        g.rect(x0, y, 6, 5, "v")
        for i in range(6):
            if (i * 3 + row + col) % 7: g.rect(x0 + i, y + (i + row) % 2, 1, 5 - (i + row) % 2, cols[(i * 5 + row * 3 + col * 2) % len(cols)])
        g.rect(x0, y + 5, 6, 1, "W")
g.rect(13, 15, 6, 12, "N").ell(15.5, 15.6, 3, 2.6, "N").rect(14, 19, 4, 8, "x").path("G", (12, 14), (15, 12), (16, 12), (19, 14)).twin(lambda t: t.path("L", (5, 30), (4, 31)).rect(1, 9, 1, 3, "j").rect(0, 12, 3, 3, "N").px(1, 13, "x")).ell(15.5, 3.6, 1.6, 1.5, "g").dots("e", (13, 4), (18, 4)).dots("M", (4, 28), (26, 28), (9, 28))
add("living_library", g, BOK)

# ---- the Unlisted: no outline, no light, no material. Parts of the picture are simply not there.
g = G(28)
body = """
...##...
..####..
..####..
...##...
.######.
########
#.####.#
#.####.#
#.####.#
#..##..#
...##...
..#..#..
..#..#..
.##..##.
"""
for j, row in enumerate(body.strip("\n").split("\n")):
    for i, ch in enumerate(row):
        if ch == "#": g.rect(6 + i * 2, j * 2, 2, 2, "a")
for x, y, w, h in ((14, 2, 4, 2), (8, 12, 4, 4), (16, 16, 2, 4), (12, 24, 2, 2), (18, 8, 4, 2)): g.rect(x, y, w, h, ".")
for x, y, w, h, c in ((22, 2, 4, 2, "a"), (2, 14, 4, 4, "a"), (22, 18, 2, 4, "a"), (8, 6, 2, 2, "b"), (14, 10, 2, 2, "b"), (10, 18, 2, 2, "b"), (24, 8, 2, 2, "b"), (0, 22, 2, 2, "a"), (4, 26, 2, 2, "c"), (20, 26, 2, 2, "c"), (12, 4, 2, 2, "w")): g.rect(x, y, w, h, c)
add("the_unlisted", g, "a:#0b0b0d b:#8f8f93 c:#3c3c40 w:#e6e6e8 ", outline=None)

# ---- somebody who only wants to compare the numbers
VIS = "0:#2c2c32 A:visitor B:visitor-1 a:visitor=1 z:visitor=0 h:visitor=4 f:visitor+1 t:linen=4 T:linen=2 k:#24242a L:visitor=1 q:white=4@0.22~ Q:white=4@0.12~ r:#8c4a48 "
g = G(40)
g.ell(19.5, 16, 15, 16, "Q").ell(19.5, 14, 11, 12, "q")
g.poly([(19.5, 10), (11, 16), (7, 39), (32, 39), (28, 16)], "B")
front(g, lambda t: t.poly([(19.5, 12), (13, 15), (11, 39), (28, 39), (26, 15)], "A").tube("A", [(13, 16), (10, 22), (14, 26)], 2.6, 2).tube("A", [(26, 16), (29, 22), (25, 25)], 2.6, 2))
g.path("a", (19, 17), (19, 38)).path("a", (20, 17), (20, 38)).path("h", (15, 15), (19, 19)).path("h", (24, 15), (20, 19)).dots("h", (18, 22), (18, 27), (18, 32))
front(g, lambda t: t.ell(19.5, 8.4, 4.2, 5.2, "f"))
g.path("a", (17, 8), (18, 8)).path("a", (21, 8), (22, 8)).rect(11, 3, 18, 2, "B").rect(14, -1, 12, 5, "B").rect(14, 2, 12, 1, "a").rect(12, 3, 16, 1, "h")
front(g, lambda t: t.poly([(12, 24), (19.4, 26), (27, 24), (27, 31), (19.6, 33), (12, 31)], "t"))
g.path("T", (19, 26), (19, 32)).path("T", (20, 26), (20, 32))
for y in (27, 29): g.path("T", (13, y), (17, y + 1)).path("T", (22, y + 1), (25, y))
g.path("z", (12, 31), (19, 33), (20, 33), (27, 31)).path("z", (12, 32), (19, 34), (20, 34), (27, 32)).path("r", (13, 28), (15, 28)).ell(12.6, 27, 1.6, 1.6, "f").ell(26.6, 26, 1.6, 1.6, "f").path("h", (26, 25), (30, 17)).path("t", (29, 19), (31, 15)).path("z", (13, 38), (26, 38))
add("grey_visitor", g, VIS, hand=[27, 26])

SECTION[0] = "items"
add("item_heavy_crown", """
................
.K.....K.....K..
.Ks...KKs...Ks..
.Kj...KKs...Kj..
.KKs.KKKKs.KKs..
.KKs.KKKKs.KKs..
.KKKsKKRKKsKKs..
.KKKKKRrRKKKKs..
.KKjKKKRKKKjKs..
.KKKKKKKKKKKKs..
.jjjjjjjjjjjjj..
.KRKKjKRKjKKRs..
.sssssssssssss..
..k..k....k.....
""", ITEM + "K:dark s:dark=1 j:dark=3 R:red=1 r:red=3 ")
SECTION[0] = "effects"

# ================================================================ animals: rabbits, boars, deer, foxes, bats
SECTION[0] = "animals"
WLD = ("l:@+1 L:@=4 d:@=1 s:@=0 D:@-1 F:@ G:@ H:@ w:white=4 W:white=2 e:pink=3 k:#17131f n:#3a2428 b:bone=4 B:bone=2 h:bone=3 j:bone=1 r:red=4 R:red g:gold G2: y:gold=4 i:iron I:iron-1 J:iron=1 E:element=4 a:element=3 A:element=2 q:element=3@0.35~ x:#ffffff "
       "m:green=2 M:green=3 v:green-1 V:green=1 c:cloth C:cloth-1 o:flame=4~ O:flame=3~ f:flame=2~ 0:#1d1a24 p:pink=2 t:tan T:tan=1 S:stone Q:stone=4 u:white=3@0.5~ U:white=3@0.28~ K:dark N:dark=1 ").replace("G2: ", "")
def coat(name): return WLD.replace("@+", name + "+").replace("@-", name + "-").replace("@=", name + "=").replace(":@ ", f":{name} ")


# ---- rabbits: a round body, long ears, a white tail
RAB = coat("coney")
add("rabbit", """
.........FF..FF.
........FFeFFeF.
........FFeFFeF.
.........FeFFe..
.........FFFFF..
.........FFFFFF.
....FFFFFFFFkFF.
..FFFFFFFFFFFFFn
.FFGGGFFFFFFFLL.
wwGGGGGFFFFFLL..
wwGGGGGFFFFF....
.wGGGGGGLLFF....
..GGGGGGL.FF....
..GGLLL...LLL...
""", RAB)


def hare(g, k=1.0, dx=0, dy=0, ear=1.0):
    """A sitting rabbit for a canvas of 24 pixels."""
    P_, R_ = places(k, dx, dy)
    E_ = lambda x, y, rx, ry, c: g.ell(dx + x * k, dy + y * k, rx * k, ry * k, c)
    E_(2.6, 15.6, 2.3, 2.1, "w")
    g.tube("D", P_((16.6, 8), (17.4, 5 - 3 * ear), (15.4, 3.6 - 4 * ear)), 1.5 * k, .9 * k)
    E_(10.6, 14, 7.2, 5.4, "F"); E_(15.4, 13, 4, 4.8, "F"); E_(7.6, 16, 5, 4.8, "G")
    g.tube("F", P_((15.6, 16), (16.6, 20.6)), 1.5 * k, 1.2 * k).tube("G", P_((6, 20.6), (11, 20.8)), 1.3 * k, 1.1 * k)
    E_(18, 9.6, 3.9, 3.5, "H"); E_(20, 11, 2.2, 1.9, "l")
    g.tube("H", P_((18, 7.4), (19.4, 4.6 - 3 * ear), (18.4, 2.6 - 4 * ear)), 1.6 * k, 1 * k).path("e", *R_((18.4, 6), (19.2, 4.4 - 3 * ear)))
    E_(14.6, 15.4, 2, 2.6, "l")
    x, y = R_((19.4, 8.8))[0]
    g.dots("k", (x, y), (x, y + 1)).px(*R_((21.8, 10.4))[0], "e").px(R_((16, 21))[0][0] + 1, R_((16, 21))[0][1], "l")
    return P_, R_


g = G(20); hare(g, .8, 0, 1.6, .8)
g.poly([(15, 6.4), (18.6, -1), (17.4, 7)], "b").dots("B", (17, 4), (16, 6))
add("horned_rabbit", g, RAB)
g = G(20); hare(g, .8, 0, 1.6, .9)
g.swap("G", "F").ell(6, 13, 2.6, 2.6, "y").ell(7, 12.4, 2.1, 2.2, "F").dots("y", (15, 8)).dots("E", (1, 6), (5, 3), (18, 15), (10, 5), (2, 18)).dots("q", (3, 4), (18, 3), (8, 7))
add("moon_rabbit", g, RAB.replace(":coney", ":white").replace("d:white=1", "d:white=1") + "y:#ffe898 E:#ffe898~ q:#ffe898@0.5~ k:#7048a8 ")
g = G(28); hare(g, 1.12, .2, 2, .9)
front(g, lambda t: t.ell(13, 16, 5.6, 4.6, "i").ell(17.4, 15.6, 3.4, 4, "I"))
g.path("g", (8, 18), (12, 20), (17, 19)).path("J", (13, 12), (13, 20)).poly([(17, 9), (22, 7), (25, 11), (20, 11)], "i").path("g", (17, 10), (22, 9)).poly([(12, 13), (3, 8), (0, 14), (3, 15), (7, 18)], "c").path("C", (3, 11), (10, 15)).dots("r", (22, 12), (22, 13)).path("k", (20, 11), (23, 12)).path("i", (15, 21), (26, 24)).path("x", (16, 20), (27, 23)).rect(14, 20, 2, 3, "g")
add("war_hare", g, RAB, hand=[17, 21])
g = G(28)
g.ell(13.5, 24.4, 13, 3.4, "t").ell(4, 23, 3.4, 2.6, "t").dots("T", (3, 24), (8, 26), (15, 25), (22, 25), (25, 24))
hare(g, 1.14, 0, 1.4, .72)
g.ell(16, 19, 4.6, 3.6, "l").poly([(13, 13), (4, 14), (1, 23), (8, 24), (12, 18)], "R").path("w", (12, 13), (8, 15), (4, 14)).path("w", (1, 23), (8, 24)).rows(17, 5, "g..g..g\ngg.g.gg\nggrgrgg").rows(16, 20, ".OO\nOOO.\n.fO").dots("m", (18, 19), (19, 18), (17, 19))
add("burrow_king", g, RAB + "O:flame=3 f:flame=2 ")
g = G(32); hare(g, 1.3, .2, 3.6, .95)
g.path("L", (6, 19), (10, 16), (15, 18)).path("L", (9, 22), (13, 20)).path("g", (18, 24), (22, 24)).path("g", (20, 18), (24, 19)).ell(20.6, 21, 1.5, 1.6, "g").px(20, 21, "x").path("g", (24, 10), (28, 11)).dots("x", (23, 11), (8, 17), (12, 14), (25, 3), (20, 2)).path("L", (24, 8), (26, 3)).swap("w", "x")
for x, y in ((3, 8), (10, 4), (29, 22), (1, 28), (15, 9), (30, 6)): g.rows(x, y, ".u.\nuxu\n.u.")
add("jade_hare", g, RAB.replace(":coney", ":jade").replace("k:#17131f", "k:#1c4438"))

# ---- boars: heavy shoulders, a long wedge of a head, bristles
def boar(g, k=1.0, dx=0, dy=0, tusk=1.0, bristle="D"):
    """For a canvas of 24 pixels."""
    P_, R_ = places(k, dx, dy)
    E_ = lambda x, y, rx, ry, c: g.ell(dx + x * k, dy + y * k, rx * k, ry * k, c)
    for q in (((9, 16), (9.6, 20)), ((16.4, 16), (16.8, 20))): g.tube("s", P_(*q), 1.5 * k, 1 * k)
    for x, y in ((4, 9), (7, 7), (10, 5.6), (13, 5), (16, 5.6)): g.poly(P_((x - 1.8, y + 2), (x - 2, y - 2.4), (x + 1.6, y + 1.4)), bristle)
    E_(9, 12.4, 7.4, 5.2, "F"); E_(14.4, 11.4, 5.2, 6, "F"); E_(6.4, 13.6, 4.2, 4.4, "G")
    g.tube("G", P_((5.6, 16), (5, 20)), 1.8 * k, 1.1 * k).tube("F", P_((13.4, 16), (13.4, 20)), 1.8 * k, 1.1 * k)
    g.poly(P_((15, 7.6), (19, 8), (23.8, 12.6), (23.4, 15.6), (18, 16.4), (14.6, 15.6)), "H")
    g.poly(P_((16, 8), (15.6, 4), (19, 7.4)), "D").rect(*R_((22.4, 12.6))[0], max(1, round(1.6 * k)), round(3 * k), "p")
    x, y = R_((18.6, 10.4))[0]
    g.px(x, y, "k").px(x, y - 1, "d").path("s", *R_((18, 15.4), (21.4, 14.8)))
    g.poly(P_((20.6, 16), (21.6, 15), (22.6 + .6 * tusk, 11.6 - 1.6 * tusk), (22, 15.6)), "b")
    g.path("d", *R_((1.6, 11), (.4, 13), (1.4, 14.6)))
    for fx in (4, 12.4, 9, 16): x, y = R_((fx, 20.6))[0]; g.rect(x, y, max(2, round(2.4 * k)), 1, "n")
    return P_, R_


BOA = coat("swine")
g = G(20); boar(g, .82, .2, .6, .6)
add("boar", g, BOA)
g = G(24); boar(g, .98, 0, .6, 2.2)
g.poly([(18, 17), (20, 16), (22.6, 9), (20.4, 16.6)], "b").path("B", (20, 16), (22, 12)).path("s", (8, 11), (11, 13)).path("s", (7, 13), (10, 15))
add("tusker", g, BOA)
g = G(24); boar(g, .96, .2, 1.4, .9)
for x, y, h, l in ((2, 12, 4, -2), (4, 9, 6, -2), (7, 7, 7, -1.6), (10, 6, 7, -1), (13, 6, 7, -.4), (16, 6, 5, .4), (5, 12, 4, -2), (9, 10, 5, -1.4), (13, 9, 5, -.8)): g.path("b", (round(x), y), (round(x + l), round(y - h))).px(round(x), y, "j")
g.dots("r", (18, 11))
add("bristleback", g, BOA)
g = G(28); boar(g, 1.14, 0, 1.4, 1.4)
g.poly([(3, 12), (8, 8), (14, 7), (14, 16), (8, 18), (3, 17)], "i").poly([(13, 7), (18, 7), (20, 11), (18, 18), (13, 17)], "I").path("0", (13, 7), (13, 17)).path("0", (8, 8), (8, 18)).path("g", (3, 17), (8, 18), (13, 17), (18, 18)).dots("g", (5, 13), (11, 10), (16, 11)).poly([(17, 9), (22, 10), (26, 14.6), (22, 14.4), (18, 13)], "i").dots("r", (21, 13)).rect(4, 20, 4, 3, "i").rect(14, 20, 4, 3, "i").path("x", (23, 17), (25, 11)).path("x", (24, 17), (26, 12))
for x, y in ((6, 8), (11, 6), (16, 6)): g.poly([(x - 1.4, y + 2), (x, y - 3), (x + 1.6, y + 2)], "i")
add("iron_boar", g, BOA)
g = G(28); boar(g, 1.12, .2, 2, 1.4, bristle="f")
for x, y, h in ((5, 10, 6), (8, 8, 7), (11, 7, 8), (15, 6, 7), (18, 7, 5)): g.poly([(x - 2, y + 2), (x - 1.6, y - h), (x + .6, y - h * .4), (x + 2, y + 2)], "f").poly([(x - 1, y + 2), (x - .8, y - h * .5), (x + 1, y + 2)], "O")
g.path("O", (6, 14), (9, 17), (13, 15)).path("f", (9, 17), (10, 20)).path("O", (16, 13), (18, 17)).dots("o", (7, 15), (17, 15), (21, 13), (22, 13)).dots("o", (26, 18), (27, 17), (27, 20)).dots("f", (2, 5), (22, 3), (13, 1), (25, 7)).path("o", (24, 18), (26, 12))
add("ember_boar", g, BOA.replace(":swine", ":dark"))
g = G(32); boar(g, 1.32, 0, 3, 2.2)
for x, y, rx, ry in ((8, 13, 7, 3), (16, 10, 6, 3), (4, 16, 3, 2.4)): g.ell(x, y, rx, ry, "m")
g.dots("M", (4, 13), (7, 11), (10, 11), (14, 8), (18, 8), (12, 12), (16, 10), (3, 16), (20, 10)).dots("V", (6, 15), (11, 15), (19, 12), (2, 18))
for x, y, s in ((6, 10, 1), (12, 7, 1.4), (17, 7, 1)): g.rect(round(x), round(y - 3 * s), 2, round(4 * s), "w").ell(x + .5, y - 3.4 * s, 2.6 * s, 1.7 * s, "R").px(round(x), round(y - 4 * s), "x").px(round(x + 1.4 * s), round(y - 3.4 * s), "x")
g.rows(20, 3, "..v..\n.vvv.\n.vvv.\nvvvvv\n..T..").path("b", (24, 21), (28, 19), (30, 12)).path("b", (23, 21), (27, 20), (29, 13)).path("B", (24, 22), (28, 20)).dots("E", (24, 16), (25, 16)).path("a", (9, 20), (12, 22), (11, 25)).path("a", (18, 18), (20, 22)).dots("y", (9, 12), (15, 11), (3, 14))
add("forest_lord", g, BOA)


# ---- deer: long thin legs, a high neck
def deer(g, k=1.0, dx=0, dy=0, legc="F", far="D"):
    """For a canvas of 24 pixels; the antlers are added afterwards, from about (16, 4)."""
    P_, R_ = places(k, dx, dy)
    E_ = lambda x, y, rx, ry, c: g.ell(dx + x * k, dy + y * k, rx * k, ry * k, c)
    for q in (((7.6, 14), (6.8, 17), (8, 21.4)), ((14.6, 14), (15.6, 17.6), (15, 21.4))): g.tube(far, P_(*q), 1 * k, .6 * k)
    E_(9.2, 12, 6.4, 3.5, "F"); E_(5.6, 12, 3.4, 3.4, "G"); E_(13, 11.8, 3.2, 3.7, "F")
    for q in (((4.8, 14), (3.4, 17), (4.6, 21.4)), ((12.4, 14), (12.6, 21.4))): g.tube(legc, P_(*q), 1.3 * k, .65 * k)
    g.tube("F", P_((13.6, 11), (16, 7.6), (16.6, 5.6)), 2.2 * k, 1.5 * k)
    E_(17.2, 5.4, 2.1, 1.8, "H"); g.poly(P_((17, 4), (21.6, 6), (21.4, 7.6), (17, 7.4)), "H")
    g.poly(P_((16, 5), (12.6, 3.8), (15.4, 6.6)), "D").poly(P_((1.4, 10), (4, 9.6), (3, 13)), "w")
    x, y = R_((18.2, 5.2))[0]
    g.px(x, y, "k").px(*R_((21.4, 6.4))[0], "n").path("l", *R_((14.6, 11.6), (13.8, 14)))
    for fx in (4.6, 12.6, 8, 15): x, y = R_((fx, 21.8))[0]; g.rect(x, y, max(1, round(1.6 * k)), 1, "n")
    return P_, R_


def antlers(g, x, y, c="b", d="B", tall=1.0):
    """Wide antlers: one side sweeps back, the other forwards, with four points each."""
    at = lambda dx, dy: (round(x + dx), round(y - dy * tall))
    for s_, ch in ((1, d), (-1, c)):
        g.path(ch, at(0, 0), at(s_ * 2, 2), at(s_ * 4, 4), at(s_ * 4.6, 8))
        for a, b in (((2, 2), (4.6, 1.6)), ((4, 4), (7, 4)), ((4.4, 6), (7, 7.4)), ((3.4, 4), (1.8, 7))): g.path(ch, at(s_ * a[0], a[1]), at(s_ * b[0], b[1]))
    return g


DEE = coat("deerhide")
g = G(20); deer(g, .84, .4, .6)
g.dots("l", (4, 9), (6, 10), (8, 9), (5, 11), (9, 11))
add("deer", g, DEE)
g = G(24); deer(g, .82, .6, 5.6)
antlers(g, 14, 8)
g.dots("l", (5, 14), (8, 14), (10, 15))
add("great_stag", g, DEE)
g = G(28); deer(g, 1.06, .6, 4.6)
for x, y, h, w, l in ((17, 9, 8, 1.3, -4), (18, 8, 9, 1.4, -1), (19, 8, 7, 1.2, 2.4), (13, 12, 5, 1.1, -1.4), (10, 13, 5, 1.2, -1), (7, 14, 4, 1.1, -1.4)): crystal(g, x, y, h, w, l, "a", "A", "E")
g.path("a", (5, 17), (8, 18), (11, 17)).path("a", (14, 15), (16, 17)).dots("E", (6, 24), (14, 24), (20, 10)).dots("q", (3, 8), (24, 4), (2, 22), (25, 15), (8, 5))
add("crystal_stag", g, DEE)
g = G(36)                                                   # every branch of its antlers stands in another season
deer(g, 1.34, 1, 6.4)
front(g, lambda t: (t.tube("T", [(23, 13), (17, 9), (15, 4)], 1.1, .7), t.tube("T", [(24, 13), (28, 9), (31, 4)], 1.1, .7), t.path("T", (18, 9), (12, 9)), t.path("T", (17, 7), (20, 4)), t.path("T", (28, 9), (33, 10)), t.path("T", (29, 7), (26, 4))))
for x, y, r, c, d in ((12, 8, 2.6, "e", "x"), (15, 3.4, 3, "e", "x"), (20.4, 3.4, 2.4, "m", "M"), (26, 3.4, 2.4, "O", "o"), (31.4, 3.6, 2.8, "f", "O"), (33, 10, 2.2, "w", "x")): g.ell(x, y, r, r * .85, c).dots(d, (round(x - .6), round(y - .8)), (round(x + 1), round(y + .3)))
g.ell(9, 17, 5, 1.6, "m").dots("M", (7, 16), (10, 16)).dots("e", (6, 17), (12, 17)).dots("e", (8, 6), (5, 11), (10, 13)).dots("f", (34, 15), (31, 19), (29, 14)).dots("x", (34, 21), (32, 26), (35, 6)).path("y", (18, 21), (21, 19)).dots("y", (26, 13)).dots("M", (6, 34), (17, 34), (11, 34), (22, 34))
add("stag_of_seasons", g, DEE)


# ---- foxes: narrow muzzle, black feet, a tail as large as the body
def brush(g, pts, r, c="T", tip="w"):
    """A bushy tail that is thickest in the middle and ends in a pale tip."""
    line_ = [(x0 + (x1 - x0) * i / 14, y0 + (y1 - y0) * i / 14) for (x0, y0), (x1, y1) in zip(pts, pts[1:]) for i in range(15)]
    for i, (x, y) in enumerate(line_):
        t = i / (len(line_) - 1)
        rr = r * (.45 + .55 * math.sin(min(1, t * 1.25) * math.pi * .72)) * (1 if t < .8 else 1 - (t - .8) * 3)
        g.ell(x, y, max(.6, rr), max(.6, rr), tip if t > .74 else c)
    return g


def vulpine(g, k=1.0, dx=0, dy=0, tails=1):
    """For a canvas of 24 pixels."""
    P_, R_ = places(k, dx, dy)
    E_ = lambda x, y, rx, ry, c: g.ell(dx + x * k, dy + y * k, rx * k, ry * k, c)
    if tails == 1: brush(g, P_((7, 14), (3, 13), (1.6, 8), (3.6, 3)), 2.9 * k)
    for q in (((9, 15), (8.6, 20)), ((16.4, 14), (17, 20))): g.tube("n", P_(*q), .9 * k, .7 * k)
    E_(11, 13.4, 5.8, 3, "F"); E_(7.8, 13.8, 3.2, 3.1, "G"); E_(15, 12.8, 2.9, 3.3, "F")
    g.tube("G", P_((7, 15), (6, 17.4)), 1.4 * k, 1 * k).tube("n", P_((6, 17.4), (6.6, 20)), .9 * k, .7 * k).tube("F", P_((14.4, 15), (14.4, 17)), 1.2 * k, .9 * k).tube("n", P_((14.4, 17), (14.4, 20)), .8 * k, .7 * k)
    E_(16, 13.6, 1.7, 2.6, "w")
    g.poly(P_((14.6, 8), (15, 2.4), (18, 6)), "D").poly(P_((17.6, 7), (19, 1.8), (20.6, 7)), "H").poly(P_((18.4, 6), (19, 3.6), (19.6, 6)), "k")
    E_(17.6, 8.8, 3.1, 2.7, "H"); g.poly(P_((19, 7.4), (23.8, 10.2), (19, 11.6)), "H").poly(P_((17.6, 10.2), (23, 10.6), (18.6, 12)), "w")
    x, y = R_((19.2, 8.6))[0]
    g.px(x, y, "k").px(*R_((23.4, 10))[0], "k")
    return P_, R_


FOX = coat("foxfur").replace("F:foxfur", "F:foxfur T:foxfur").replace("T:tan=1", "")
g = G(20); vulpine(g, .83, 0, 1)
add("fox", g, FOX)
g = G(24); vulpine(g, 1, 0, 1.4, tails=0)
brush(g, [(7, 15), (3, 14), (1.8, 9), (4, 3)], 3.2, "f", "O")
g.path("O", (3, 13), (2, 9), (4, 5)).dots("o", (4, 4), (4, 3), (3, 6)).dots("f", (1, 3), (7, 2), (6, 6), (0, 6)).dots("o", (19, 10)).path("O", (18, 4), (18, 6)).dots("O", (6, 19), (14, 19), (17, 19), (9, 19))
add("ember_fox", g, FOX)
g = G(24); vulpine(g, 1, 0, 1)
g.swap("n", "u").swap("T", "u").swap("G", "D")
for x, y in ((2, 21), (6, 22), (11, 21), (16, 22), (21, 21), (0, 16), (22, 17), (9, 8)): g.ell(x, y, 2, 1, "U", only=".")
g.dots("E", (19, 10)).dots("u", (1, 3), (6, 4), (0, 10), (12, 8), (22, 5))
add("mist_fox", g, FOX.replace(":foxfur", ":white"))
g = G(28)
for pts in ([(9, 17), (4, 17), (1.6, 13), (2, 7)], [(9, 17), (6, 13), (6, 8), (8.4, 2)], [(9, 18), (5, 22), (1, 20), (1, 15)]): front(g, lambda t: brush(t, pts, 2.6))
vulpine(g, 1.06, 2, 4.4, tails=0)
g.path("g", (17, 17), (20, 18)).dots("r", (19, 19), (20, 19)).path("r", (20, 12), (20, 13)).path("r", (24, 13), (22, 15))
add("three_tailed_fox", g, FOX)
g = G(36)
for i in (0, 8, 1, 7, 2, 6, 3, 5, 4):                       # the outer tails lie behind the inner ones
    a = math.pi * (.93 + i * .085)
    end = (14 + 13.6 * math.cos(a), 25 + 22 * math.sin(a))
    front(g, lambda t: brush(t, [(14, 25), (14 + (end[0] - 14) * .55, 25 + (end[1] - 25) * .5), end], 2.1, "T" if i % 2 else "l"))
front(g, lambda t: vulpine(t, 1.22, 6.4, 9.6, tails=0))
g.dots("r", (29, 19), (28, 18)).path("r", (32, 20), (30, 23)).path("g", (22, 28), (27, 29)).ell(25, 30, 1.2, 1.3, "g").dots("y", (24, 14), (30, 13)).rows(25, 14, ".r.\nryr\n.r.")
for x, y in ((3, 28), (20, 3), (33, 8), (31, 32)): g.rows(x, y, "O.\noO\nO.")
add("nine_tailed_fox", g, FOX.replace("w:white=4", "w:white"))


# ---- bats, seen from the front with open wings
def bat(g, k=1.0, dx=0, dy=0, span=1.0, wing="W", bone="B", body="F"):
    """For a canvas of 24 pixels."""
    P_, R_ = places(k, dx, dy)
    c = 11.5
    X = lambda x: c - (c - x) * span
    g.twin(lambda t: t.poly(P_((9.6, 10), (X(5.6), 4), (X(1), 6), (X(-.4), 13), (X(3), 11.6), (X(4.6), 15.6), (X(7), 13), (9, 16.4), (11, 14)), wing)
           .path(bone, *R_((9.6, 10), (X(5.6), 4), (X(1), 6))).path(bone, *R_((X(5.6), 4), (X(.4), 12))).path(bone, *R_((X(5.6), 4), (X(4.6), 14.6))).path(bone, *R_((X(5.6), 4), (8.8, 15))).px(*R_((X(5.6), 3))[0], "b"))
    front(g, lambda t: t.ell((g.w - 1) / 2, dy + 13 * k, 2.7 * k, 3.7 * k, body).ell((g.w - 1) / 2, dy + 8.6 * k, 2.9 * k, 2.6 * k, body).twin(lambda u: u.poly(P_((9, 8), (8.2, 2.6), (11, 6.4)), body)))
    g.twin(lambda t: t.px(*R_((10.2, 8.2))[0], "r").px(*R_((10.6, 10.6))[0], "w").path("n", *R_((10.4, 16.4), (10, 18))).px(*R_((9.2, 5.4))[0], "e"))
    return P_, R_


BAT = coat("batfur").replace("W:white=2", "W:batfur=1").replace("B:bone=2", "B:batfur=3")
add("bat", """
................
..F..........F..
..FFF.F..F.FFF..
.WWBFFFFFFFFBWW.
.WWWBFFFFFFBWWW.
WWWWBFrFFrFBWWWW
WWBWWBFFFFBWWBWW
WWBWWBFwwFBWWBWW
WB.WWBFFFFBWW.BW
W...WWFllFWW...W
.....WFllFW.....
......FFFF......
......n..n......
""", BAT)
g = G(20); bat(g, .84, 0, 1.4)
g.dots("w", (8, 11), (11, 11), (8, 10), (11, 10)).dots("r", (8, 12), (11, 13), (8, 14)).ell(9.5, 13, 1.6, 1.6, "R")
add("blood_bat", g, BAT)
g = G(24); bat(g, .9, 1.15, 5, .92)
g.twin(lambda t: t.poly([(9, 13), (4, 3), (6, 2), (11, 10)], "F").path("e", (6, 4), (9, 11)))
for r in (3, 5.4, 7.8): arc(g, 11.5, 19, r * 1.2, r * .5, "q", .12, .88)
g.dots("k", (10, 12), (13, 12))
add("echo_bat", g, BAT)
g = G(28); bat(g, 1.14, .4, 2.6, wing="N", bone="K")
front(g, lambda t: t.poly([(13.5, 14), (9, 17), (8, 26), (13.5, 23.6), (19, 26), (18, 17)], "R"))
g.path("w", (12, 16), (13, 18), (14, 18), (15, 16)).rect(13, 19, 2, 2, "g").px(13, 19, "x").poly([(8, 13), (6.4, 9), (11, 13)], "R").poly([(19, 13), (20.6, 9), (16, 13)], "R").rows(11, 4, "g.gg.g\ngggggg").dots("x", (12, 14), (15, 14))
add("night_duke", g, BAT)
g = G(28); bat(g, 1.14, .4, 2)
g.twin(lambda t: t.path("E", (10, 13), (6, 9), (7, 13), (2, 9), (3, 14)).path("x", (8, 11), (6, 9)).path("E", (3, 16), (1, 19), (3, 20), (1, 24)).dots("a", (5, 19), (0, 5), (4, 3))).dots("E", (11, 11), (16, 11)).path("E", (13, 14), (14, 17), (13, 20))
add("storm_wing", g, BAT.replace("F:batfur", "F:dark").replace("W:batfur=1", "W:blue=1").replace("B:batfur=3", "B:blue=2"))
g = G(36); bat(g, 1.5, .2, 3, 1)
g.twin(lambda t: t.path("g", (9, 9), (2, 12)).dots("g", (8, 7), (2, 11)).tube("b", [(13, 9), (10, 5), (11, 1)], 1, .5)).rows(14, 6, "g..gg..g\ngg.gg.gg\nggrEErgg")
front(g, lambda t: t.poly([(17.5, 19), (13, 22), (11, 34), (17.5, 31), (24, 34), (22, 22)], "K"))
g.path("g", (13, 23), (17, 26), (18, 26), (22, 23)).ell(17.5, 24, 1.6, 1.7, "r").px(17, 23, "x").dots("w", (16, 18), (19, 18), (16, 19), (19, 19))
for x, y in ((3, 27), (30, 28), (7, 31), (26, 32), (1, 3), (33, 4)): g.rows(x, y, "N.N\nNNN\n.N.")
add("lord_of_the_roost", g, BAT)

# ================================================================ the dead
SECTION[0] = "undead"
DEATH = ("B:bones b:bones=4 c:bones=1 K:bones-1 k:#17131f E:soul=4 D:soul=2 I:dark+1 J:dark i:iron-1 g:gold G:gold=1 C:cloth-1 "
         "R:rot r:rot=1 Q:rot+1 q:rot=0 m:gore=2 M:gore=0 n:gore=3 s:linen=3 L:leather l:leather=1 V:purple-1 v:#120c1c w:bone=4 x:#ffffff 0:#1d1a24 ")
BSKULL = """
...BBBBBBBB...
..BBBBBBBBBB..
.BBBBBBBBBBBB.
.BBBBBBBBBBBB.
.BkkkkBBkkkkB.
.BkEEkBBkEEkB.
.BkkkkBBkkkkB.
..BBBBkkBBBB..
...BBBkkBBB...
...BkBkBkBk...
....BkBkBkB...
"""


def ribs(g, cx, y, n, w, c="B", hollow="k"):
    """A ribcage seen from the front."""
    for i in range(n):
        k = w - abs(i - n * .35) * .7
        if hollow: g.rect(round(cx - k), y + i * 2, round(2 * k) + 1, 2, hollow)
        g.path(c, (round(cx - k), y + i * 2 + 1), (round(cx - k), y + i * 2), (round(cx + k), y + i * 2), (round(cx + k), y + i * 2 + 1))
    g.path(c, (round(cx), y - 1), (round(cx), y + n * 2 + 1))


# ---- species that rose again
add("rat_skeleton", """
K..........BB...
.K........BkkB..
.K..B.B.B.BBBB..
K..BKBKBKBBBBBB.
K..BkBkBkBBEkBBB
.KBBkBkBkB.BBBBk
..BBkBkBk...wBw.
..BkBk.k.B......
..B..B..B.B.....
..BB.BB.BB.BB...
""", DEATH)

add("rat_zombie", """
t..........ee...
.t........eMEe..
.t..FFFF..dFFF..
t.FFFmmFFdFFwwF.
t.FFMbMMFFFFwoFF
.tGFMbMbFFFFFFFn
..GGMMbMFFdLwLw.
..dGGmmFFF..m...
..F..F...F.F....
..cc.c...c.cc...
""", FUR.replace(":fur", ":dead_fur").replace("t:pink=2", "t:pink=1").replace("c:pink=3", "c:pink=2") + "m:gore=2 M:gore=0 b:bone=3 w:bone=4 ")

add("goblin_skeleton", """
......BBBB......
.....BBBBBB.....
B...BBBBBBBB...B
KBB.BBBBBBBB.BBK
..KBBkkBBkkBBK..
....BkEBBkEB....
.....BBkkBB.....
.....BkBkBkB....
......wBBw......
...BBBBBBBBBB...
...B.kBkkBk.B...
...B.BBBBBB.B...
...K..kBBk..K...
...BBlllgllBB...
.....B....B.....
.....BB...BB....
""", DEATH, hand=[12, 12])

DGOB = GOB.replace(":goblin", ":dead_goblin") + "m:gore=2 M:gore=0 n:gore=3 l:leather=1 b:bone=4 w:bone=4 L:leather-1 t:dark P:iron-1 "
add("goblin_zombie", """
......GGGG......
.....GGGmGG.....
G...GGGmMmGG....
GGG.GGGGmGGG.GGG
.GeGGwoGGwoGGeG.
..GGGoGGGGGGG.G.
.....GGMMMGG....
......GwMGw.....
...AALLLLLAAAAA.
...AALLmbLAAAdAA
...A.LMbMb......
...A.LLMbL......
...H.lLL.L......
.....GG..GG.....
.....GGG.GG.....
""", DGOB, hand=[13, 9])

add("hobgoblin_skeleton", """
........tt........
.......tt.........
......BBBBB.......
.....BBBBBBBB.....
.B..BBBBBBBBB..B..
.KBBBkkkBkkkBBBK..
....BkEkBkEkB.....
....BBBBkBBBB.....
..iiiBkBkBkBiii...
.iiiiiwBBBwiiiii..
.iiiBBBBBBBBBiii..
..BB.kkkBkkk.BB...
..B..BBBBBBB..B...
..B...BBBBB...B...
..K..lllgglll.K...
..BB.LL.L.LL.BB...
.....BB...BB......
.....BB...BB......
.....BBB..BBB.....
""", DEATH + "t:dark ", hand=[15, 17])

add("hobgoblin_zombie", """
........tt........
.......tt.........
......tGGGm.......
.....GGGmMGG......
.G..GGGGGMGGG..G..
.GGeGGwwGGwoGeGG..
..GGGGwoGGGGGGG...
....GGMMMMMMG.....
..PPGGwMMMMwGA....
.PPPPLGGGGLLAAAA..
.PPPLLLLLLLLAAAAA.
.AAALLMbMLLL.AAAA.
.AAA.LbMbMLL.AAAA.
.AAA.LMbMLLL..AAA.
.HHH.llBBlll..HHH.
.....LLLL.LL..HH..
.....GGG..LGG.....
.....GGG..GGG.....
....GGGG..GGGG....
""", DGOB, hand=[15, 16])

g = G(24)
g.rows(1, 1, """
.......BBBBBBB........
......BBBBBBBBB.......
......BkkkBkkkBB......
......BkEkBkEkBB......
......BBBBkBBBB.......
......wBkBkBkBw.......
..BBBBwBkBkBkBwBBBB...
.BBBBB.wBBBBBw.BBBBB..
.BBB.BBBBBBBBBBB.BBB..
""")
ribs(g, 11, 10, 4, 6)
for x in (2, 18): g.rect(x, 10, 3, 5, "B").rect(x + (x < 9), 15, 2, 4, "K").rows(x - (x < 9), 18, "BBBB\nBBBB\nB.BB")
g.rect(6, 18, 11, 2, "L").dots("g", (11, 18), (12, 18)).rows(7, 20, "BB.L..BB\nBB....BB\nBBB..BBB")
add("ogre_skeleton", g, DEATH, hand=[20, 19])

add("ogre_zombie", """
........GGGGG.........
.......GGGmGGG........
.....eGGGmMmGGGe......
.....GGwwGGGwoGG......
......GwoGGGGGG.......
...AAAGMMMMMMGGAAA....
..AAAAAwMMMMMwAAAAAA..
.AAAAAAGGGGGGGAAAAAAA.
.AAmAAGGGGGGGGGAAAAAA.
AAmMmGGGGGGGGGGGAAAAA.
AAAm.GGGMMMMGGGGG.AAAA
AAAA.GGMbMMbMGGGG.AAAA
AAAA.GGbMMbMMbGGG.mbmA
AAAA.GGMbMMbMGGmG.AbmA
.HHH.lllMMMlBllll.HHH.
.HHH.LLLLLnLLLL.L.HHH.
.....LLLL.LLLLLLL.....
.....LGGGG..GGGG......
......GGGG..GGbG......
.....GGGGG..GGbGG.....
.....wGwGw..wGwGw.....
""", DGOB, hand=[20, 16])

# People. Skin and hair stay their own, only without life.
DEADBODY = "S:dead_skin A:dead_skin H:dead_skin e:dead_skin N:dead_skin=1 s:dead_skin=1 n:dead_skin=2 U:trim-1 P:earth B:leather=1 o:#1a1420 w:#f0ecd0 M:gore=0 m:gore=2 b:bone=3 "


def rotten(text, seed):
    """Hair with tufts missing."""
    r = np.random.default_rng(seed)
    return "\n".join("".join("." if c in "Hd" and r.random() < .2 else c for c in row) for row in text.strip("\n").split("\n"))


def risen(id, rows, y, hairs, hair_y, hand, bones, bone_y, bone_hand):
    person(id + "_zombie", rows, y, {k: rotten(v, i) for i, (k, v) in enumerate(hairs.items())}, hair_y, legend=DEADBODY, hand=hand)
    add(id + "_skeleton", G(20).rows(2, bone_y, bones), DEATH + "U:cloth-1 u:cloth=1 H:hair-1 d:hair=1 ", hand=bone_hand)


risen("human", """
.....SSSSSS.....
.....SSSSSS.....
....SSSSSSSS....
....SwoSSwoS....
....SSSSSmSS....
.....SMMMSS.....
......NNNN......
...AAUUUUUAAAAAA
...A.UUUmUAAAAHH
...A.UUMMbU.....
...A.UUUUmU.....
...H.PPUPPP.....
.....PP..PS.....
.....PS..SS.....
.....BB..SSS....
""", 3, HAIR, 1, [17, 11], """
......BBBB......
.....BBBBBB.....
.....BBBBBB.....
.....BkkBkk.....
.....BkEBkE.....
.....BBBkBB.....
......BkBkB.....
....UUUBBuUU....
...BUUUBkBUUB...
...B.UUkBkBUB...
...B.kUBUB..B...
...K..UUUU..K...
...B.uUUuUU.B...
.....B....B.....
.....B....B.....
.....BB...BB....
""", 2, [14, 14])
risen("elf", """
.....SSSSSS.....
..e..SSSSSS..e..
..ee.SSSSSS.ee..
...eSwoSSwoSe...
....eSSSSmSS....
.....SMMMSS.....
......NNNN......
....AUUUUAAAAAA.
...A.UUUU...AAHH
...A.UUMb.......
...A.UUUmU......
...H.PUPPPP.....
.....PP..PS.....
.....SP..SS.....
.....SS..BB.....
""", 3, {k: v for k, v in HAIR.items() if "beard" not in k}, 1, [17, 12], """
.....HHHHH......
..B.HBBBBBH..B..
..BBHBBBBBH.BB..
...KBkkBkkBBK...
....BkEBkEB.....
....HBBkBBH.....
....H.BkBk......
....H.BBBB......
....gUUBBUUg....
...B.UkBkUU.B...
...B..BBBU..B...
...K..kBk...K...
...B.gUUUUg.B...
....BUUuUUUB....
.....B....B.....
.....B....B.....
.....BB...BB....
""", 1, [14, 14])
risen("dwarf", """
.....SSSSSS.....
....SSSSSSSS....
....SSSSSSSS....
....SwoSSwoS....
....SSSnnmSS....
....SSMMMSSS....
...UUNNNNNNUU...
..AAUUUUUUAAAAA.
..AAUUUmMUAAAAHH
..AAUUMMbMU.....
..HH.PPPPPPP....
....PPP..PPP....
...BBBB..SSSS...
""", 5, DWARF_HAIR, 3, [17, 13], """
.....BBBBBB.....
....BBBBBBBB....
...BBBBBBBBBB...
...BkkkBBkkkB...
...BkEkBBkEkB...
...BBBBkkBBBB...
...HHHBkBkHHH...
.BBHHHHHHHHHHBB.
.BUUHHHddHHHUUB.
.B.UkHHHHHHkU.B.
.B.UBBHHHHBBU.B.
.K..kkBHHBkk..K.
.BB.LLLLgLLL.BB.
....BBB..BBB....
....BBBB.BBBB...
""", 4, [16, 16])

# ---- higher undead
# Three rats, one knot: three large skulls look outwards from a ball of tangled tails.
g = G(24)
RATSKULL = "..BB....\n.BkkB...\n.BBBBBB.\nBBkkBBBB\nBBkEBBBk\n.BBBwBw."
g.ell(11.5, 13, 6.4, 5.6, "0")
for pts in (((7, 13), (9, 9), (14, 9), (16, 13), (13, 17), (8, 16)), ((9, 13), (12, 10), (15, 14), (11, 16))): g.path("t", *pts)
g.path("K", (8, 11), (12, 14), (16, 11)).rows(10, 11, "tKt\nKtK\ntKt")
g.rows(16, 10, RATSKULL).rows(0, 10, "\n".join(r.ljust(8, ".")[::-1] for r in RATSKULL.split("\n"))).rows(8, 1, "BB....BB\nBkB..BkB\n.BBBBBB.\n.BkBBkB.\n.BEBBEB.\n..BkkB..\n..wBBw..")
for pts in (((6, 17), (4, 20), (2, 20)), ((9, 18), (8, 21), (6, 21)), ((14, 18), (15, 21), (17, 21)), ((17, 17), (19, 20), (21, 20))): g.path("B", *pts)
for pts in (((3, 17), (1, 19)), ((20, 17), (22, 19)), ((6, 8), (4, 6)), ((17, 8), (19, 6))): g.path("K", *pts)
add("rat_king", g, DEATH + "t:pink=1 ")

g = G(28)                                                   # a rolling heap: few, large shapes, so that it stays readable
g.ell(13.5, 16.4, 11.4, 9.4, "0").ell(13.5, 12, 8, 7, "0")
for x0, y0, x1, y1 in ((4, 9, 1, 4), (22, 8, 26, 3), (8, 6, 6, 1), (19, 5, 20, 1), (2, 18, 0, 13), (25, 18, 27, 13), (5, 24, 1, 26), (22, 24, 26, 26)):
    g.path("B", (x0, y0), (x1, y1)).dots("B", (x1 - 1, y1), (x1 + 1, y1))
g.rows(7, 5, """
...BBBBBBB...
..BBBBBBBBB..
.BBBBBBBBBBB.
.BkkkBBBkkkB.
.BkEkBBBkEkB.
.BkkkBkBkkkB.
.BBBBBkBBBBB.
..wBwBBBwBw..
..kwkwkwkwk..
""")
SKULL6 = ".BBBB.\nBBBBBB\nBkBBkB\nBkBBkB\n.BBBB.\n.kBkB."
g.rows(1, 14, SKULL6).rows(20, 14, SKULL6).rows(7, 17, SKULL6).rows(14, 17, SKULL6).dots("E", (2, 17), (24, 17), (8, 20), (18, 20))
g.path("K", (3, 22), (9, 25), (13, 24)).path("K", (14, 24), (19, 25), (24, 22)).path("B", (6, 24), (6, 22)).path("B", (21, 24), (21, 21))
add("carrion_swarm", g, DEATH)

g = G(32)
g.ell(15, 24, 15.6, 7, "1").ell(17, 15, 14, 12, "2").ell(8, 26, 7, 4, "1")
g.path("K", (4, 20), (1, 17), (0, 11), (3, 6), (6, 5)).path("c", (4, 21), (2, 18), (1, 12), (4, 7))
g.ell(11, 16, 8, 7.4, "k").path("B", (4, 17), (6, 10), (12, 7), (18, 9), (21, 12))
for i, x in enumerate((6, 9, 12, 15, 18)):
    g.path("B", (x, 9 + abs(i - 2) // 2), (x - 2, 14), (x - 1, 20 - i // 2)).poly([(x - 1, 9), (x, 4 + abs(i - 2)), (x + 1.4, 9)], "B")
g.ell(11, 16, 2.4, 2.6, "D").ell(11, 16, 1.3, 1.4, "E")
g.poly([(18, 10), (21, 5), (26, 5), (31.4, 11), (31, 15), (24, 15.6), (19, 15)], "B").poly([(20, 16.4), (30, 17), (28, 19.4), (21, 19)], "K").rows(20, 7, ".kkk.\nkkEEk\nkkEEk\n.kkk.").rows(23, 14, "w.w.ww\nw.w.ww\n.....w").dots("k", (30, 11), (31, 12), (29, 12)).rows(17, 3, ".KK.\nKkkK\nKkkK\n.KK.")
g.tube("B", [(6, 20), (4, 24), (6, 28)], 1.6, 1.1).tube("K", [(9, 20), (11, 25), (10, 28)], 1.2, .9).tube("B", [(18, 18), (20, 23), (19, 28)], 1.5, 1).tube("K", [(21, 17), (24, 22), (24, 27)], 1.2, .9).path("B", (5, 29), (9, 29)).path("B", (18, 29), (22, 29)).path("K", (10, 28), (13, 28)).path("K", (24, 28), (27, 28))
g.path("3", (0, 27), (6, 29), (14, 28), (22, 30), (31, 28)).path("3", (24, 21), (29, 23), (31, 22)).path("3", (1, 23), (4, 25)).dots("3", (2, 3), (28, 3), (14, 2), (30, 19))
add("pestilence", g, DEATH + "1:venom=2@0.28~ 2:venom=1@0.24~ 3:venom=3@0.6~ E:venom=4 D:venom=2 ")

add("ghoul", """
..........QQQQ....
........QQQQQQQ...
..RRR..QQQQQQQQQ..
.RRRRRRQQkkQQkkQ..
RRRRRRRQQkEQQkEQ..
RRRRRRRRQQQQQQQQ..
RRqRqRRRQkkkkkkk..
RRqRqRR.QkwkwkwQ..
RRRRRRR..QkkkkQ...
.RRRRRAA..QQQQ....
.RRR.RAA...mm.....
.RRR..RAA...m.....
.RRR...AA...mm....
..RR...AA....m....
..RR....AA........
.RRR...wAAw.......
wRwR...w.w.w......
""", DEATH + "A:rot E:#ffd84a m:red=3 ", hand=[9, 15])

g = G(28)                                                   # parts of several bodies, sewn together
g.tube("R", [(6, 12), (3, 17), (4, 23)], 2.8, 2.2).ell(4, 24, 2.6, 2.2, "R").tube("Z", [(21, 12), (25, 16), (24.4, 22)], 3.2, 2.6).ell(24.4, 23.4, 3, 2.6, "Z").tube("P", [(20, 9), (24, 6), (23, 1.6)], 1.7, 1.2).rows(21, 0, "P.P.P\nPPPPP")
g.rect(8, 21, 4, 6, "Z").rect(16, 21, 4, 6, "R").rect(7, 26, 5, 1, "Z").rect(16, 26, 5, 1, "R")
g.ell(13.5, 16, 7.6, 7, "0").ell(13.5, 16, 6.8, 6.4, "R").ell(16, 14, 4.4, 5, "P", only="R").ell(11, 19, 4.4, 3.6, "Z", only="R")
g.ell(11.4, 6.6, 4.2, 4.2, "Q").ell(18, 8, 2.8, 2.8, "P").rows(8, 4, "wwQQkk\nwoQQkk\nQQQQQQ\nQkkkkQ\nQkwkwQ").rows(17, 7, "wo.k\n....\n.kk.")
g.path("S", (13, 11), (12, 14), (14, 17), (13, 22)).path("S", (8, 16), (17, 18)).path("S", (22, 14), (26, 15)).path("S", (2, 19), (6, 20)).path("S", (11, 2), (12, 5))
g.dots("o", (11, 13), (14, 14), (12, 16), (15, 16), (10, 17), (14, 19), (12, 20), (16, 19), (24, 14), (3, 20), (12, 3)).rect(8, 21, 12, 1, "L").path("i", (4, 21), (4, 23)).rect(2, 21, 5, 1, "i").dots("i", (3, 26), (3, 27), (5, 26))
add("abhorrent", g, DEATH + "Z:dead_goblin P:pink-1 S:#2a1620 o:#1a1420 ", hand=[24, 23])

g = G(32)                                                   # a commander on a dead horse
g.tube("K", [(3, 17), (1, 21), (2, 26)], 1.3, .7)
g.poly([(11, 8), (3, 13), (0, 22), (6, 21), (13, 19)], "V")
g.ell(12, 20, 8.6, 4.6, "k").path("B", (4, 18), (8, 16), (16, 16), (21, 15))
for x in (8, 10, 12, 14, 16): g.path("B", (x, 16), (x - 1, 20), (x, 23))
g.tube("B", [(5, 19), (4, 24), (3, 29)], 1.8, .9).tube("K", [(8, 21), (9, 25), (7, 29)], 1.3, .9).tube("B", [(18, 20), (20, 25), (19, 29)], 1.6, .9).tube("K", [(20, 19), (24, 22), (25, 27)], 1.3, .8)
for x, y in ((2, 29), (6, 29), (18, 29), (24, 27)): g.rect(x, y, 3, 2, "J")
g.tube("B", [(20, 17), (23, 12), (25, 9)], 2, 1.7).poly([(23, 6), (27, 6), (31.6, 12), (30.4, 15), (26.4, 13), (23, 11)], "B").dots("k", (26, 8), (27, 8), (26, 9), (30, 12), (28, 13), (30, 14)).dots("E", (27, 9)).path("V", (21, 13), (22, 8), (24, 4)).path("V", (20, 14), (21, 9)).path("J", (24, 12), (28, 9)).path("J", (18, 13), (25, 12))
g.poly([(15, 14), (18, 15), (17, 21), (14, 21)], "J").rect(14, 21, 4, 1, "J").poly([(9, 7), (18, 7), (17, 15), (9, 15)], "I").ell(9, 8.6, 2.6, 2.2, "I").ell(17.4, 8.6, 2.4, 2.2, "I").tube("J", [(17, 10), (20, 12)], 1.4, 1.2).dots("i", (21, 12), (21, 13)).dots("E", (13, 10), (13, 11), (14, 11)).rect(9, 14, 9, 1, "g")
g.ell(13.6, 4, 3.4, 3.2, "I").rows(11, 3, "kkkkkk\nkEEkEE\n.kkkkk").path("w", (10, 3), (8, 1), (8, 0)).path("w", (17, 2), (19, 1), (19, 0)).dots("w", (9, 2), (18, 2))
add("dread_lord", g, DEATH, hand=[21, 12])

g = G(40)                                                   # he has not left his throne since he died
g.poly([(9, 38), (9, 8), (12, 3), (15, 8), (19.5, 0), (24, 8), (27, 3), (30, 8), (30, 38)], "T").poly([(12, 30), (12, 10), (19.5, 5), (27, 10), (27, 30)], "V").rect(5, 34, 30, 5, "T").rect(2, 37, 36, 3, "T")
g.twin(lambda t: t.rect(5, 22, 5, 3, "T").rect(6, 25, 3, 10, "T").rows(4, 17, SKULL5.replace("b", "K")).dots("E", (5, 18), (7, 18)).rows(0, 32, SKULL5.replace("b", "K")).dots("E", (1, 33), (3, 33)).dots("u", (12, 5), (12, 6), (11, 9), (10, 14), (10, 28), (7, 29)))
g.poly([(12, 15), (9, 26), (10, 37), (15, 37), (15, 18)], "C").poly([(27, 15), (30, 26), (29, 37), (24, 37), (24, 18)], "C")
g.poly([(13, 15), (13, 26), (26, 26), (26, 15)], "I").rect(15, 19, 9, 1, "J").rect(15, 22, 9, 1, "J").rect(19, 16, 1, 10, "J").rows(17, 16, "gg..gg\n.gEEg.\n.gEEg.\n..gg..")
g.twin(lambda t: t.ell(12.4, 16.4, 3.4, 2.8, "I").poly([(10, 14), (8.6, 10), (13, 13.6)], "I").tube("J", [(11, 19), (9, 22)], 1.9, 1.7).rows(6, 21, "BBB\nB.B").rect(13, 26, 5, 3, "I").rect(13, 29, 4, 7, "J").rect(13, 29, 4, 2, "I").rect(12, 35, 5, 2, "I"))
g.rect(13, 25, 14, 1, "g").poly([(18, 26), (22, 26), (21, 35), (19, 35)], "C")
g.rows(13, 5, BSKULL).rows(14, 1, "g....gg....g\ngg..gEEg..gg\nggg.gEEg.ggg\ngggggggggggg\nGgGggggggGgG")
add("crypt_sovereign", g, DEATH + "T:stone-1 u:stone=4 C:red-1 ", hand=[32, 22])

g = G(40)
g.ell(19.5, 15, 15.4, 15, "1").ell(19.5, 15, 13.6, 13.2, ".")
for i in range(12):                                         # a ring of written mana
    a = i / 12 * math.tau
    x, y = 19.5 + 14.5 * math.cos(a), 15 + 14.1 * math.sin(a)
    if y < 27: g.rows(round(x) - 1, round(y) - 1, [".E.\nE.E\n.E.", "E.E\n.E.\nE.E"][i % 2])
g.poly([(13, 15), (7, 25), (3, 38), (36, 38), (32, 25), (26, 15)], "V").poly([(15, 17), (13, 28), (11, 38), (28, 38), (26, 28), (24, 17)], "W").rect(19, 17, 1, 21, "g").rect(20, 17, 1, 21, "g")
for x in range(3, 37, 4): g.poly([(x, 36), (x + 4.5, 36), (x + 2, 40)], "V")
g.twin(lambda t: t.poly([(16, 16), (7, 17), (4, 12), (9, 14), (10, 9), (14, 14)], "P").tube("V", [(9, 19), (5, 22), (3, 17.6)], 2.6, 2.4).rows(1, 12, "B.B.B\nB.B.B\n.BBB.\n.BBB.").path("g", (5, 38), (10, 25)))
g.ell(3, 9, 2.2, 2.4, "D").ell(3, 9, 1.2, 1.3, "E").ell(36, 9, 2.2, 2.4, "D").ell(36, 9, 1.2, 1.3, "E")
g.rows(13, 7, BSKULL).rows(12, 1, "..g....gg....g..\n..gg...gg...gg..\ng.gg.g.gg.g.gg.g\ngggggggggggggggg\n.gGggGgEEgGggGg.\n..gggggEEggggg..").rows(16, 18, "gBkBBkBg\n.BkBBkB.\n.kBkkBk.\n..EDDE..\n..EDDE..\n...EE...").dots("x", (3, 8), (36, 8))
add("arch_lich", g, DEATH + "P:purple+1 W:purple-1 V:purple 1:soul=3@0.4~ E:soul=4 ", hand=[36, 14])

g = G(32)
g.rows(8, 0, """
....BBBBBBB.....
...BBBBBBBBB....
..BBBBBBBBBBB...
..BkkkkBkkkkB...
..BkEEkBkEEkB...
..BBkkBkBkkBB...
...BBBkkkBBB....
...wBkBkBkBw....
..w.BkBkBkB.w...
""")
g.twin(lambda t: t.ell(5, 11, 4.2, 2.8, "B").tube("B", [(4.4, 13), (3.6, 19)], 1.9, 1.4).tube("K", [(3.4, 20), (3, 25)], 1.4, 1.2).ell(3.6, 26.6, 3, 1.9, "B").dots("k", (2, 27), (4, 27), (6, 27)).tube("B", [(12, 23), (11, 26)], 1.9, 1.5).rect(9, 27, 4, 2, "B").rect(8, 29, 6, 2, "B").dots("k", (9, 30), (11, 30)).poly([(2, 10), (1, 5), (5, 9)], "K"))
ribs(g, 15.4, 10, 5, 8)
g.rect(14, 9, 3, 13, "B").ell(15.5, 22, 5.4, 2.4, "B").dots("k", (12, 22), (19, 22), (13, 22), (18, 22)).ell(15.5, 15, 1.8, 2.2, "D").ell(15.5, 15, 1, 1.3, "E")
add("bone_giant", g, DEATH, hand=[28, 26])

g = G(40)                                                   # a giant made of the fallen
brute(g, 0.4, 2.6, 1.235, body="R", arm="Z", hand="Z", leg="R")
g.ell(19.5, 11, 6.4, 6.2, "0").ell(19.5, 10.6, 6, 5.8, "Q").rows(13, 7, """
..QQQQQQmmQQ..
.kkkQQQmmMkkk.
.kEEkQQQmkEEk.
.kkkQQkkQQkkk.
..QQQkkkkQQQ..
..wkwkwkwkwk..
..kwkwkwkwkw..
""")
g.ell(19.5, 24, 6.4, 6, "M")                                # its open chest is full of skulls
for x, y in ((14, 20), (20, 19), (17, 24), (22, 25)): g.rows(x, y, SKULL5.replace("b", "B"))
g.path("b", (12, 19), (14, 17), (17, 18)).path("b", (27, 19), (25, 17), (22, 18)).path("b", (12, 28), (14, 30), (17, 30)).path("b", (27, 28), (25, 30), (22, 30)).dots("E", (15, 21), (21, 20), (18, 25), (23, 26))
g.twin(lambda t: t.rows(2, 12, "R.R.R\nRRRRR\n.RRR.").rows(4, 14, SKULL5.replace("b", "B")).path("B", (6, 24), (4, 27), (5, 30)).path("m", (1, 21), (4, 23)).dots("w", (9, 38), (12, 38), (15, 38)))
g.rows(1, 6, "Q.Q.Q\nQQQQQ\n.QQQ.\n..Q..\n..Q..\n..Q..").rows(33, 8, "Q.Q.Q\nQQQQQ\n.QQQ.\n..Q..").path("S", (10, 33), (14, 35)).path("S", (24, 34), (28, 32)).path("S", (32, 25), (37, 26)).rect(12, 32, 16, 1, "L")
add("corpse_titan", g, DEATH + "Z:dead_goblin S:#2a1620 ", hand=[34, 33])

# ================================================================ outfits of advanced classes
# Canvas 28x28, the body stands in the middle: columns 10 to 17, eyes in row 11, shoulders in row 15, feet in row 21.
SECTION[0] = "classes"
HIGH = (WEAR + "K:dark k:dark=0 i:iron-1 J:steel S:stone g:gold V:white-1 w:bone=4 R:red r:red=3 U:purple u:purple=1 n:blue-1 N:blue F:tan f:tan=1 "
        "e:element=3 E:element=4 q:element=3@0.4~ Q:element=4@0.8~ H:gold=4@0.75~ h:gold=4@0.35~ x:#ffffff X:#ffffff@0.8~ z:soul=4 Z:soul=2 "
        "O:flame=2 o:flame=4 j:flame=1@0.6~ v:#120c1c s:dark=1@0.55~ m:gore=2 P:green p:green=1 a:iron=4 b:iron=1 y:gold=4 ")


def gear(id, *parts):
    g = G(28)
    for p in parts: p(g)
    SPRITES[id] = {"layers": layers_of(id, g, HIGH)}
    d = G(28)                                               # shorter and broader, see outfit()
    inner = {5: 6, 6: 7, 7: 8, 8: 8, 9: 9, 10: 10, 11: 11, 12: 11, 13: 12, 14: 13}
    for r in range(28):
        for x in range(28):
            rr, xx = r - 4, x - 4
            if rr <= 10: src, sx = rr - 1, xx
            else: src, sx = rr, inner.get(xx, xx + 2 if xx < 5 else xx - 2)
            if 0 <= src + 4 < 28 and 0 <= sx + 4 < 28: d.a[r][x] = g.a[src + 4][sx + 4]
    SPRITES[id + ".dwarf"] = {"layers": layers_of(id + ".dwarf", d, HIGH)}


def art(x, y, text): return lambda g: g.rows(x, y, text)
def pair(f): return lambda g: g.twin(f)
def cape(c, w=3, bottom=22, top=15): return pair(lambda t: t.poly([(11, top - 1.6), (9 - w * .3, top - 1.2), (8.2 - w * .5, top + 1), (9.5 - w, bottom - 1), (10.2 - w, bottom + .5), (10.8, bottom + .5)], c))
def plate(c, legs=None): return lambda g: g.rect(10, 15, 8, 4, c).rect(9, 16, 1, 2, c).rect(18, 16, 1, 2, c).rect(11, 19, 6, 1, c).rect(11, 20, 2, 2, legs or c).rect(15, 20, 2, 2, legs or c)
def robe(c, w=1, bottom=22): return lambda g: g.poly([(11, 14.6), (9.4, 18), (9.6 - w, bottom + .5), (17.6 + w, bottom + .5), (17.8, 18), (16.4, 14.6)], c).rect(8, 16, 2, 3, c).rect(18, 16, 2, 3, c).rect(9, 15, 10, 1, c)
def hem(c, y=22): return lambda g: [g.px(x, y, c) for x in range(28) if g.a[y][x] != "."]
def line(c, *pts): return lambda g: g.path(c, *pts)
def spots(c, *pts): return lambda g: g.dots(c, *pts)
def shoulders(c, r=2.2, y=15): return pair(lambda t: t.ell(8.8, y, r, r * .8, c))
def spikes(c, n=2, y=13): return pair(lambda t: [t.poly([(6.4 + i * 2, y + 1), (5.4 + i * 2.4, y - 2.6), (8.4 + i * 2, y + 1)], c) for i in range(n)])


def ring(c, cx, cy, rx, ry, every=1, clear=True):
    """A circle behind the head: nothing is drawn where the head and the hair are."""
    def run(g):
        for i in range(90):
            x, y = round(cx + rx * math.cos(i / 90 * math.tau)), round(cy + ry * math.sin(i / 90 * math.tau))
            if (x + y) % every == 0 and not (clear and 8 <= x <= 19 and y >= 6) and 0 <= x < 28 and 0 <= y < 28 and g.a[y][x] == ".": g.px(x, y, c)
    return run


HELM = """
...IIIIII...
..IIIIIIII..
..IIIIIIII..
..IIIIIIII..
..IbbbbbbI..
..IIIbIIII..
...IIbIII...
...IIIIII...
"""
HOOD = """
....CCCCC...
..CCCCCCCC..
.CCCCCCCCCC.
.CCCCCCCCCC.
.CCDDDDDDCC.
.CC......CC.
.CC......CC.
.CCC....CCC.
..CCCCCCCC..
"""
helm = lambda c: art(8, 6, HELM.replace("I", c))
hood = lambda c, d: art(8, 5, HOOD.replace("D", d).replace("C", c))

# ---- tier 2
gear("class_knight", cape("C", 2), plate("J"), shoulders("J", 2.6), helm("J"), art(12, 1, "..CC..\n.CCCC.\nCCCDC.\nCD.CC.\n....C."), art(12, 15, "CCCC\nCggC\nCggC\nCCCC\nCCCC\n.CC."), spots("g", (8, 14), (19, 14), (13, 13), (14, 13)))
gear("class_berserk", art(7, 13, ".FF........FF.\nFFFFF....FFFFF\nfFFFFFffFFFFFf\n.fFfFf..fFfFf."), line("r", (12, 17), (15, 19)), line("r", (15, 16), (13, 19)), art(8, 5, "w..........w\nww.IIIIII.ww\n.wIIIIIIIIw.\n..IIIbbIII..\n..bbbbbbbb.."), art(9, 18, "R........R\nR.LLggLL.R"), art(10, 19, "..LLLLLL\n.FLFLFLF.\n.f.FF.f."), spots("L", (11, 21), (12, 21), (15, 21), (16, 21)))
gear("class_swordmaster", line("a", (3, 9), (8, 14)), line("a", (4, 9), (9, 14)), line("g", (3, 12), (6, 9)), line("L", (1, 7), (3, 9)), robe("C", 1), line("T", (12, 15), (13, 18), (13, 22)), line("T", (15, 15), (14, 18), (14, 22)), spots(".", (13, 21), (14, 21), (13, 22), (14, 22), (13, 20)), art(9, 18, ".RRRRRRRR."), art(7, 18, "RR\nR.\nRR\n.R"), hem("T"), art(9, 9, "TTTTTTTTTT"), art(5, 9, "..TT\nTTT.\nT..."))
gear("class_spellblade", robe("C", 0), art(13, 15, "JJJJJJ\nJJJJJJ\nJJJJJ.\n.JJJJ."), lambda g: g.ell(18.6, 14.6, 2.8, 2.4, "J"), line("e", (15, 16), (16, 17), (15, 18)), spots("E", (18, 14), (19, 15), (18, 16)), art(10, 18, "gggggggg"), line("e", (10, 20), (11, 22)), line("e", (12, 19), (13, 22)), hem("e"), art(9, 9, "gg.ggEg.gg"), art(4, 12, ".E.\nEeE\n.E.\n...\ne.."), pair(lambda t: t.rect(9, 13, 2, 2, "D")))
gear("class_sharpshooter", art(4, 11, ".r.x.\nxr.xr\nxrrxr\nlllll\nLLLLL\n.LLLL\n.LlLL\n..LLL\n..LLL"), robe("C", 1), line("D", (13, 16), (13, 22)), line("L", (9, 15), (17, 19)), art(3, 4, "................x.....\n.........CCCCCC.xx....\n........CCCCCCCCrx....\n.......lllllllllr.....\n...CCCCCCCCCCCCCCCCC..\n.DDDDDDDDDDDDDDDDDDDD."), art(15, 11, "gg\ngE"), art(10, 18, "LLLggLLL"), hem("T"))
gear("class_warden", cape("P", 3), robe("L", 0), art(8, 14, "..PP....PP..\nPPPPPppPPPPP\npPPpPPPPpPPp\n.p.PpPPpP.p.\n....pPPp...."), art(5, 1, "w................w\nw.w............w.w\nwww............www\n..ww..........ww..\n...ww.PPPPPP.ww..."), art(8, 6, ".PPPPPPPPPP.\n.PPPPPPPPPP.\n.PPpppppPPP.\n.Pp......pP.\n.PP......PP.\n.PP......PP.\n..PP....PP.."), art(12, 15, ".EE.\n.EE."), art(10, 18, "wwwwwwww"), spots("P", (10, 20), (13, 21), (16, 20), (9, 22), (15, 22), (18, 22)))
gear("class_wizard", robe("C", 2), line("g", (13, 15), (13, 22)), line("g", (14, 15), (14, 22)), art(7, 14, "gCCCC....CCCCg\nggCCCC..CCCCgg\n.gggg....gggg."), hem("g"), art(5, 0, """
.........CCC......
.......CCCC.C.....
......CCCyC.......
......CCCCC.......
.....CCyCCCC......
.....CCCCCyC......
....CCCCCCCCC.....
....gggggggggg....
.CCCCCCCCCCCCCCCC.
DDDDDDDDDDDDDDDDDD
"""), art(17, 18, "RRR\nRgR\nRRR"), spots("y", (10, 19), (16, 20), (11, 21), (9, 17), (18, 17)))
gear("class_elementalist", robe("C", 2), lambda g: g.poly([(12.5, 15), (11, 22.5), (17, 22.5), (15.5, 15)], "e"), line("E", (13, 16), (14, 19), (13, 22)), pair(lambda t: t.poly([(9, 16), (6.4, 9.4), (11.6, 14.4)], "C").path("e", (6, 9), (8, 15))), hem("E"), art(9, 8, "g........g\ngggggEgggg\n.....e...."), art(3, 4, ".E.\nEeE\n.E."), art(22, 3, ".E.\nEeE\n.E."), art(2, 15, "EE\neE"), art(24, 14, ".E.\nEeE\n.E."), art(13, 0, "EE\nEE"), spots("q", (6, 2), (9, 1), (19, 1), (26, 9), (1, 11), (25, 19), (3, 20)), art(10, 18, "gggggggg"))
gear("class_gravecaller", robe("K", 2), pair(lambda t: t.dots(".", (9, 22), (12, 22), (7, 22))), hood("K", "k"), art(10, 3, "..wwwww.\n.wwwwwww\n.wkkwkkw\n..wwkww.\n..wkwkw."), pair(lambda t: t.rows(6, 13, ".ww..\nwwwww\nwkwkw\n.www.")), line("w", (13, 16), (14, 16)), line("w", (12, 17), (15, 17)), line("w", (13, 18), (14, 18)), art(3, 16, "bbb\n.b.\nbzb\nzxz\nzzz\nbbb"), spots("z", (11, 20), (16, 21), (13, 20)), spots("Z", (4, 14), (2, 17), (6, 20)))
gear("class_high_priest", robe("W", 2), line("C", (11, 15), (11, 22)), line("C", (12, 15), (12, 22)), line("C", (15, 15), (15, 22)), line("C", (16, 15), (16, 22)), hem("g"), art(8, 14, "gggg....gggg\nWWWggggggWWW\nVWWWWggWWWWV"), art(12, 16, "gyyg\nyxxy\ngyyg"), art(9, 1, "....WW....\n...WggW...\n..WWggWW..\n.WWggggWW.\n.WWWggWWW.\n.WWWggWWW.\n.gggggggg."), pair(lambda t: t.dots("g", (9, 9), (9, 10), (9, 8))), spots("H", (4, 5), (23, 5), (6, 3), (21, 3), (13, 0)))
gear("class_exorcist", cape("W", 2), plate("J", "K"), art(9, 15, "WWW....WWW\nWWWW..WWWW\nWWW....WWW\nVWW....WWV\n.WW....WW.\n.WW....WW.\n.VW....WV."), art(12, 15, "gJJg\n.gg.\nJggJ\n.gg."), art(6, 5, "....KKKKKKKK....\n....KKKKKKKK....\n....WWWWWWWW....\nKKKKKKKKKKKKKKKK\n.kkkkkkkkkkkkkk."), art(3, 11, "xxx\nxrx\nxrx\nxrx\nxxx"), art(22, 9, "xxx\nxrx\nxrx\nxxx"), art(22, 16, "xxx\nxrx\nxxx"), spots("H", (4, 9), (23, 7), (24, 14), (20, 21), (5, 18)))
gear("class_shadow", robe("K", 1), hood("K", "k"), art(9, 12, "UUUUUUUUUU\n.UUUUUUUU."), art(3, 12, "....UU\n.UUUU.\nUU....\nu....."), pair(lambda t: t.dots("s", (7, 21), (6, 22), (8, 23), (10, 24), (5, 20), (12, 23), (6, 18), (5, 17), (7, 24), (11, 25)).dots("k", (9, 22), (11, 22), (12, 21))), spots("E", (11, 11), (12, 11), (15, 11), (16, 11)), spots("s", (21, 15), (22, 13), (3, 16), (23, 18), (4, 9)))
gear("class_assassin", art(8, 14, "..KKKKKKKK..\n.KKKKKKKKKK.\n.KKLKKKKLKK.\n.kKKLKKLKKk.\n.k.KKLLKK.k.\n...RRRRRR...\n...KKKKKK...\n...KK..KK...\n..LL....LL.."), art(8, 3, ".....K......\n....KKK.....\n...KKKKKK...\n..KKKKKKKK..\n.KKKKKKKKKK.\n.KKKkkkkKKK.\n.KKk....kKK.\n.KK......KK."), art(10, 11, "........\nxxxxxxxx\nxbxxxxbx\n.xxxxxx."), art(16, 18, "RR.\n.RR\n..R\n..R\n.RR"), line("a", (8, 20), (6, 23)), line("a", (19, 20), (21, 23)), line("g", (7, 19), (9, 21)), line("g", (18, 21), (20, 19)), spots("L", (9, 18), (18, 18)))
gear("class_treasure_hunter", robe("L", 0), art(9, 15, "FFF....FFF\nFFFF..FFFF\nFFF.CC.FFF\nfF..CC..Ff\n.bbbggbbb.\n.FF....FF.\n.fF....Ff."), art(6, 5, "....LLLLLLLL....\n...LLLLLLLLLL...\n...LggggggggL...\n...gEEEggEEEg...\n...lggg..gggl..."), pair(lambda t: t.dots("L", (9, 10), (9, 11), (9, 12))), lambda g: g.ell(5.6, 18, 2.8, 3, "F").ell(5.6, 18, 1.2, 1.4, "f"), art(19, 10, "..Fw\n.FwF\nFwF.\nwF.."), art(19, 17, "LLLL\nLggL\nLLLL"), spots("y", (20, 16), (22, 16), (21, 15)))

# ---- tier 3
gear("class_paladin", cape("W", 4), pair(lambda t: t.path("C", (9, 17), (6, 22)).path("C", (8, 21), (8, 22))), plate("W"), shoulders("W", 3), pair(lambda t: t.path("g", (6, 16), (9, 17), (11, 16))), helm("W"), pair(lambda t: t.poly([(8.4, 9), (3, 3), (5, 8), (4, 8), (8.4, 12)], "W").path("g", (8, 9), (5, 5))), art(12, 5, "gggg\n.gg.\n.gg.\ngggg"), art(11, 14, "..g..g\n.gyyg.\ngyxxyg\n.gyyg.\n..gg..\n.CCCC.\n.CCCC."), ring("H", 13.5, 6, 8, 5.4), spots("g", (11, 21), (12, 21), (15, 21), (16, 21)))
gear("class_iron_bulwark", cape("K", 3), plate("i"), shoulders("i", 3.6, 14.6), art(8, 5, "..iiiiiiii..\n.iiiiiiiiii.\n.iiiiiiiiii.\n.iiiiggiiii.\n.ibbbggbbbi.\n.iiiiggiiii.\n.ibibggibii.\n.iiiiggiiii.\n..iiiiiiii.."), art(1, 11, """
iiiiiiiii
iCCCCCCCi
iCCCgCCCi
iCCgggCCi
iCCgygCCi
iCCgggCCi
iCCCgCCCi
iCCCgCCCi
iCCCgCCCi
iCCCCCCCi
.iCCCCCi.
..iiiii..
"""), spots("a", (1, 11), (9, 11), (2, 20), (8, 20)), art(12, 18, "gggggg"))
gear("class_warbringer", cape("R", 5, 23), pair(lambda t: t.dots(".", (5, 23), (7, 23), (6, 22), (9, 23))), plate("K"), shoulders("K", 3.4), spikes("a", 2, 13), helm("K"), pair(lambda t: t.poly([(9, 9), (4, 8), (3, 2), (6, 5.6), (9.6, 6)], "w")), spots("r", (10, 10), (11, 10), (12, 10), (14, 10), (15, 10), (16, 10), (17, 10)), art(11, 15, "r....r\n.r..r.\n..rr.."), art(11, 18, ".wwww.\nwkwwkw\n.wwww."), line("m", (10, 17), (12, 16)))
gear("class_blade_saint", line("a", (4, 14), (1, 3)), line("a", (23, 14), (26, 3)), line("I", (5, 14), (2, 3)), line("I", (22, 14), (25, 3)), line("g", (3, 14), (6, 13)), line("g", (21, 13), (24, 14)), line("C", (5, 15), (5, 17)), line("C", (22, 15), (22, 17)), robe("W", 2), line("C", (12, 15), (13, 17), (13, 22)), line("C", (15, 15), (14, 17), (14, 22)), art(9, 18, ".CCCCCCCC."), art(16, 19, "CC\n.C\n.C\n.CC"), hem("C"), pair(lambda t: t.rows(6, 15, ".WWW\nWWWW\nWWW.\nVVV.")), art(9, 9, "WWWWWWWWWW"), art(4, 8, "..WWW\nWWW..\n..WW.\nWW..."), spots("X", (13, 0), (3, 1), (24, 1), (8, 3), (19, 3)))
gear("class_rune_knight", cape("n", 4), plate("K"), shoulders("K", 3.2), helm("K"), art(10, 10, "EEEEEEEE"), art(12, 3, "..ee\n.eEe\n.eEe\n.eEe"), pair(lambda t: t.dots("E", (7, 14), (8, 15), (7, 16), (9, 16)).dots("e", (5, 21), (7, 20), (6, 18), (8, 22))), art(11, 15, "e.EE.e\n.eEEe.\n..EE..\n.e..e."), line("e", (11, 20), (12, 21)), line("e", (16, 20), (15, 21)), art(1, 9, ".e.\neEe\n.e.\n.e."), art(24, 9, "e.e\n.E.\ne.e"), art(1, 17, "ee.\n.E.\n.ee"), art(24, 16, ".ee\n.E.\nee."), spots("q", (3, 14), (24, 13)))
gear("class_archmage", robe("C", 3), pair(lambda t: t.poly([(9, 17), (4.4, 8.6), (7, 8), (11.6, 14.4)], "C").path("g", (4, 8), (8, 16)).path("g", (7, 17), (6, 22))), line("g", (13, 15), (13, 22)), line("g", (14, 15), (14, 22)), hem("g"), art(12, 15, "gEEg\nExxE\ngEEg"), art(3, 0, """
...........CCCC.......
.........CCCCCCC......
........CCCEC..C......
.......CCCCCC.........
......CCECCCCC........
......CCCCCECC........
.....gggggggggg.......
...CCCCCCCEECCCCCC....
.ggggggggggggggggggg..
"""), art(1, 13, "RRRR\nRwwR\nRwwR\nRRRR"), art(23, 11, "nnnn\nnwwn\nnwwn\nnnnn"), spots("Q", (2, 11), (25, 9), (3, 18), (24, 16), (1, 6), (26, 5), (2, 20), (25, 20)), spots("y", (10, 19), (17, 20), (9, 21), (16, 18), (11, 17)))
gear("class_saint", ring("H", 13.5, 7, 9.4, 7), ring("h", 13.5, 7, 11, 8.4), robe("W", 3), line("g", (13, 17), (13, 22)), line("g", (14, 17), (14, 22)), art(8, 14, "WWWWggggWWWW\nWWWWWggWWWWW\nVWWWggggWWWV"), hem("g"), art(8, 4, """
...WWWWWW...
..WWWWWWWW..
.WWWWWWWWWW.
.WWggggggWW.
.WWW.gg.WWW.
.WW......WW.
.WW......WW.
.WW......WW.
WWW......WWW
WWWW....WWWW
WWWW....WWWW
"""), pair(lambda t: t.path("C", (10, 17), (9, 22)).path("C", (11, 17), (10, 22))), art(12, 18, "gyyg\n.gg."))
gear("class_nightblade", pair(lambda t: t.poly([(10, 15), (3, 17), (1, 24), (5, 21), (6, 25), (9, 21)], "u")), plate("K"), hood("K", "v"), art(10, 10, "vvvvvvvv\nvEEvvEEv\nvvvvvvvv\nUUUUUUUU"), art(2, 10, "......UU\n..UUUUU.\nUUU.....\n..UUU...\nUU......"), pair(lambda t: t.poly([(7, 16), (4, 11), (10, 14)], "a").ell(8.6, 15.4, 1.8, 1.6, "K")), art(10, 0, "..xxxx..\n.xxx....\n.xx.....\n.xxx....\n..xxxx.."), line("U", (10, 16), (16, 19)), line("U", (17, 16), (11, 19)), art(13, 17, "EE"), line("a", (20, 18), (23, 22)), line("a", (7, 18), (4, 22)))
gear("class_storm_archer", art(3, 9, ".x.x.\ny.x.x\nxyxyx\nNNNNN\nnnnnn\n.NNNN\n.NNNN\n..NNN"), cape("n", 3), robe("N", 0), art(7, 14, ".WWW......WWW.\nWWWWW....WWWWW\nVWVWVWWWWVWVWV\n.V.V.VWWV.V.V."), art(9, 6, "..NNNNNN..\n.NNNNNNNN.\n.NNNNNNNN.\n.ggggEggg."), pair(lambda t: t.poly([(9.6, 9), (3, 2), (4.6, 7), (3.4, 7), (8.6, 11)], "W")), line("y", (22, 4), (20, 8), (23, 8), (21, 13)), line("y", (24, 14), (22, 17), (25, 17), (23, 22)), line("y", (1, 15), (3, 18), (1, 18), (3, 23)), spots("X", (23, 9), (24, 18), (2, 19)), line("L", (10, 15), (17, 18)), art(10, 18, "LLLggLLL"), spots("x", (11, 21), (12, 21), (15, 21), (16, 21)))

# ---- tier 4
WING = [((9, 16), (1, 5), (3, 11)), ((9, 17), (0, 9), (3, 14)), ((9, 18), (0, 13), (4, 17)), ((9, 19), (1, 17), (5, 20))]


def wings(c, tip):
    def one(t):
        for a, b, d in WING: t.poly([a, b, d], c).dots(tip, b)
    return pair(one)


def ray(c, k, r0, r1, cx=13.5, cy=8, ry=.8):
    """A straight line away from a middle point; k is the direction in half turns."""
    a = math.pi * k
    return line(c, (round(cx + r0 * math.cos(a)), round(cy + r0 * ry * math.sin(a))), (round(cx + r1 * math.cos(a)), round(cy + r1 * ry * math.sin(a))))


gear("class_holy_champion", ring("H", 13.5, 7, 9, 7), wings("W", "x"), plate("g"), shoulders("g", 3), pair(lambda t: t.path("W", (6, 16), (8, 17), (10, 16)).poly([(8.4, 9), (5, 3), (9.6, 6.4)], "g")), helm("g"), art(12, 2, ".xx.\n.xx.\nxxxx\n.xx.\n.xx."), art(11, 14, "x.xx.x\n.xWWx.\nxWxxWx\n.xWWx.\nx.xx.x\n.CCCC.\n.CCCC.\n.CCCC."), *[ray("H", k, 10, 12.6) for k in (1.1, 1.3, 1.7, 1.9)])
gear("class_calamity", pair(lambda t: t.poly([(10, 14), (2, 12), (4, 16), (0, 18), (3, 20), (1, 25), (6, 23), (8, 26), (10, 22)], "O").poly([(10, 16), (5, 16), (3, 23), (7, 21), (9, 23)], "o").dots("j", (0, 14), (1, 11), (3, 26), (0, 22), (5, 10), (8, 27))), plate("K"), shoulders("K", 3.6), helm("K"), pair(lambda t: t.poly([(9.4, 8), (3, 9), (0, 3), (1, 0), (4, 5), (9.6, 5)], "K").path("O", (4, 7), (8, 7)).dots("o", (10, 10), (11, 10), (12, 10), (7, 14), (8, 15), (6, 15), (9, 16)).dots("O", (7, 15), (8, 14), (10, 9), (11, 11), (11, 20), (12, 21))), line("o", (11, 15), (13, 17), (12, 19)), line("O", (16, 15), (14, 17), (15, 19)), spots("o", (13, 17), (14, 17), (13, 16)), spots("O", (13, 3), (14, 4), (13, 5), (14, 6), (12, 4), (15, 3), (13, 1)))
SIX = (1.07, 1.2, 1.34, 1.66, 1.8, 1.93)
gear("class_heavenly_blade", *[ray("I", k, 8, 14, 13, 14, 1) for k in SIX], *[ray("a", k, 8, 13.4, 14, 14, 1) for k in SIX], *[ray("g", k, 6.4, 7.4, 13.5, 14, 1) for k in SIX], robe("W", 3), pair(lambda t: t.rows(5, 15, "..WWW\n.WWWW\nWWWW.\nWWWW.\nggg..").path("C", (10, 19), (9, 22))), line("g", (12, 15), (13, 17), (13, 22)), line("g", (15, 15), (14, 17), (14, 22)), art(9, 18, ".gggggggg."), hem("g"), art(9, 7, ".g.gEEg.g.\n.gggEEggg."), spots("X", (13, 0), (14, 1), (3, 21), (24, 22)))
gear("class_runelord", ring("e", 13.5, 13, 13.4, 12.6, clear=False), ring("q", 13.5, 13, 11.6, 10.8, 2, clear=False), *[art(x, y, t) for x, y, t in ((12, 0, "E.E\n.E.\nE.E"), (0, 7, "EE.\n.E.\n.EE"), (25, 7, ".EE\n.E.\nEE."), (0, 17, ".E.\nEEE\n.E."), (25, 17, "E.E\nEEE\nE.E"))], robe("C", 3), plate("J", "C"), shoulders("J", 3.4), art(12, 19, "CCCC\nCEEC\nCCCC\nCEEC"), hem("g"), pair(lambda t: t.dots("E", (7, 14), (8, 15), (7, 16), (9, 14), (9, 20), (8, 22)).path("g", (5, 15), (7, 17), (10, 17))), art(11, 15, "E.EE.E\n.EEEE.\n..EE..\ngggggg"), art(8, 4, "..g..EE..g..\n..gg.EE.gg..\n..gggggggg..\n..gEggggEg.."))
gear("class_starfall_archer", cape("n", 6, 24), pair(lambda t: t.dots("x", (6, 19), (4, 22), (8, 21), (7, 23), (5, 20)).dots("y", (7, 18), (3, 24), (9, 23))), robe("n", 0), art(2, 8, ".y.y.\nyxyxy\n.y.y.\nNNNNN\nNNNNN\n.NNNN\n.NnNN\n..NNN\n..NNN"), hood("n", "v"), art(9, 1, "....yy....\ny...xx...y\n.y.yxxy.y.\n..yyyyyy.."), line("L", (10, 15), (17, 19)), art(13, 15, "yy\nyy"), art(10, 18, "gggggggg"), spots("x", (11, 7), (16, 6), (9, 9), (18, 8), (12, 17), (16, 16), (11, 20), (15, 21)), line("H", (27, 0), (22, 5)), line("h", (27, 1), (23, 5)), art(20, 4, ".x.\nxyx\n.x."), line("H", (27, 9), (24, 12)), spots("x", (23, 13), (24, 12)), hem("g"))
gear("class_grand_archmage", robe("U", 4), pair(lambda t: t.poly([(9, 17), (2, 8), (6, 7), (11.6, 14.4)], "W").path("g", (2, 7), (8, 16)).path("W", (8, 18), (6, 22)).path("g", (9, 18), (7, 22))), line("W", (13, 15), (13, 22)), line("W", (14, 15), (14, 22)), hem("g"), art(12, 15, "gEEg\nExxE\nExxE\ngEEg"), art(2, 0, """
...........UUUUU........
.........UUUUUUUU.......
........UUEUUU.UU.......
.......UUUUUUU..E.......
......UUUUUEUUU.........
......UUEUUUUUU.........
.....ggggEEggggg........
..UUUUUUUgEEgUUUUUUU....
gggggggggggggggggggggg..
"""), ring("H", 13.5, 5, 13, 3.4, 2), lambda g: g.ell(2, 4, 1.8, 1.8, "O").ell(25, 3, 2, 2, "N").ell(24.6, 14, 1.5, 1.5, "P").ell(1.6, 15, 1.4, 1.4, "R"), line("g", (22, 4), (27, 2)), spots("Q", (1, 19), (26, 18), (3, 11), (24, 10), (1, 22), (26, 23)))
gear("class_living_saint", ring("H", 13.5, 8, 11.6, 8), ring("X", 13.5, 8, 10.2, 7), wings("W", "H"), pair(lambda t: t.poly([(9, 20), (2, 21), (3, 26)], "W")), robe("W", 3, 24), art(8, 14, "WWWWWggWWWWW\nWWWWggggWWWW\nVWWgyxxygWWV\nVWWggyyggWWV\n....gggg...."), line("g", (13, 19), (13, 24)), line("g", (14, 19), (14, 24)), hem("g", 24), pair(lambda t: t.path("C", (11, 19), (9, 24))), art(9, 6, "...gyyg...\n..gyxxyg..\n.gggggggg."), art(13, 0, "xx\nxx"), spots("H", (3, 2), (24, 2), (0, 22), (27, 22), (6, 0), (21, 0)))
gear("class_faceless", cape("K", 4, 23), robe("K", 1), line("W", (12, 15), (13, 17)), line("W", (15, 15), (14, 17)), art(12, 14, "WRRW\n.RR.\n.RR."), line("i", (13, 18), (13, 22)), pair(lambda t: t.poly([(9, 16), (6.4, 10), (11, 14)], "K")), hood("K", "k"), art(10, 9, ".xxxxxx.\nxxxxxxxx\nxxxxxxxx\nxxxxxxxV\nxxxxxxVV\n.xxxVVV."), art(1, 4, "xxxx\nxkxk\nxxxx\n.xx."), art(23, 3, "xxxx\nkxxk\nxkkx\n.xx."), art(0, 13, "xxxx\nkxkx\nxRxx\n.xx."), art(24, 13, "xxxx\nkkxx\nxxkx\n.xx."), spots("s", (3, 9), (24, 8), (4, 18), (23, 18), (2, 22), (25, 22), (13, 2), (14, 3)))
gear("class_living_fortress", plate("i", "S"), art(9, 20, ".SSSSSSSS.\n.SSS..SSS.\nSSSS..SSSS"), pair(lambda t: t.rows(1, 8, "S.SS.SS\nSSSSSSS\nSbSSSbS\nSSSSSSS\nSSSkSSS\nSSSkSSS\nSSSSSSS\nSSSSSSS\n.SSSSS.").rows(2, 17, "iiiii\niIIIi\niIIIi\niiiii").dots("g", (2, 17), (6, 17), (2, 20), (6, 20)).path("L", (4, 7), (4, 4)).rows(1, 4, "CCC\n.CC\nCCC")), art(9, 4, "SS.SSSS.SS\nSS.SSSS.SS\nSSSSSSSSSS\nSSSSSSSSSS\nSSbSSSSbSS\nSEEESSEEES\nSSSSkkSSSS\nSSSkkkkSSS\nSSSkIIkSSS\n.SSkIIkSS."), art(10, 15, "gSSCCSSg\nSSCCCCSS\nSSCggCSS\nSSSCCSSS\ngggggggg"))

# ---- tier 5: every path leads here. Nine small stars stand for the nine legends before it.
STARS = [(round(13.5 + 12 * math.cos(math.pi * (1 + i / 8))), round(11.4 + 10.6 * math.sin(math.pi * (1 + i / 8)))) for i in range(9)]
gear("class_hero", *[ray("h", 1.02 + .12 * i, 9, 14, 13.5, 10, .8) for i in range(9)], spots("H", *[(x + dx, y + dy) for x, y in STARS for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1))]), spots("y", *STARS),
     cape("C", 6, 25), pair(lambda t: t.poly([(9.4, 17), (5, 24.5), (8, 25.6), (10, 22)], "N").path("g", (3, 25), (10, 25)).path("g", (9, 16), (3, 24)).dots("y", (5, 23), (7, 24))), plate("J"), shoulders("g", 3), pair(lambda t: t.ell(8.4, 14.6, 1.7, 1.2, "J").rect(11, 20, 2, 1, "g").poly([(10, 14), (7.4, 10.4), (11.4, 13.6)], "C")),
     art(10, 15, "gJJggJJg\nJggyyggJ\nJJyxxyJJ\nJggyyggJ\ngggEEggg"), art(12, 20, ".CC.\n.CC.\n..C."), art(8, 6, "..g..gg..g..\n..gg.EE.gg..\n..gggEEggg.."), pair(lambda t: t.dots("g", (9, 9), (9, 10))))

# ---- the other paths of tier 3
gear("class_blood_reaver", cape("R", 4, 23), pair(lambda t: t.dots(".", (6, 23), (8, 23), (7, 22))), art(9, 15, "K........K\nKr..rr..rK\nKKr....rKK\n.LLKwwKLL.\n.RRRRRRRR.\n.RRR..RRR.\n.rR....Rr."), shoulders("R", 2.6), spikes("w", 2, 13), art(8, 5, "..KKKKKKKK..\n.KKKKKKKKKK.\n.KKwwwwwwKK.\n.wrwwwwwwrw.\n.w.r....r.w."), pair(lambda t: t.poly([(9, 7), (5, 5), (4, 0), (7, 3), (10, 5)], "R").dots("r", (6, 20), (5, 22), (4, 25), (8, 18)).path("a", (6, 17), (4, 21)).path("a", (7, 18), (6, 21))))
gear("class_sword_dancer", line("a", (21, 12), (26, 4)), line("I", (22, 12), (27, 4)), line("g", (20, 11), (23, 14)), line("a", (6, 12), (1, 4)), line("I", (5, 12), (0, 4)), line("g", (4, 14), (7, 11)), art(9, 14, "TC......CT\nCCC.gg.CCC\nC.CCCCCC.C\n..CCCCCC..\n.gggggggg.\n.CCCCCCCC.\nCCCC.TTCCC\nCCC...TTCC\nTT.....TTT"), line("T", (8, 15), (5, 17), (3, 16), (1, 19), (3, 21)), line("T", (19, 15), (22, 18), (25, 17), (26, 21)), line("C", (18, 20), (21, 22), (24, 22)), art(9, 8, ".gggEEggg.\ng........g"), line("T", (9, 9), (6, 10), (5, 12)))
gear("class_battlemage", cape("C", 4), robe("C", 1), plate("J", "C"), shoulders("J", 3.2), pair(lambda t: t.dots("E", (8, 14), (7, 15), (8, 16)).path("g", (6, 16), (9, 17))), art(11, 15, "J.EE.J\nJEEEEJ\nJJEEJJ\ngggggg"), line("e", (13, 19), (13, 22)), line("e", (14, 19), (14, 22)), hem("g"), art(8, 2, ".....CCC....\n....CCCCC...\n...CCCC.CC..\n..CCCCCC....\n..JJJJJJJJ..\n.JJJJEEJJJJ.\n.JJJgggJJJJ.\n.JJ......JJ.\n.J........J."), lambda g: g.ell(3, 13, 2, 2, "e").ell(3, 13, 1, 1, "E").ell(24, 13, 2, 2, "e").ell(24, 13, 1, 1, "E"), spots("q", (3, 9), (24, 9), (1, 16), (26, 16)))
gear("class_deadeye", art(3, 10, "r.x.r\nxrxrx\nxrxrx\nggggg\nKKKKK\n.KKKK\n.KgKK\n..KKK\n..KKK"), cape("K", 3, 23), robe("K", 1), line("C", (12, 15), (13, 22)), line("C", (15, 15), (14, 22)), art(9, 13, "CCCCCCCCCC\n.CCCCCCCC."), line("L", (9, 16), (17, 20)), art(4, 3, "......KKKKKKK.......\n.....KKKKKKKKK......\n.....KKKKKKKKK..rr..\n.....RRRRRRRRRrrr...\n..KKKKKKKKKKKKKKKK..\n.kkkkkkkkkkkkkkkkkk."), art(14, 10, "ggg\ngrg\nggg"), art(10, 19, "LggLLggL"), hem("C"), line("r", (18, 11), (21, 11)), spots("r", (23, 11), (25, 11), (27, 11)))
gear("class_beast_lord", cape("F", 4, 23), pair(lambda t: t.dots("f", (6, 20), (7, 22), (8, 19), (6, 22)).dots(".", (5, 23), (7, 23), (9, 23))), robe("L", 0), art(7, 13, ".FFF......FFF.\nFFFFF.ww.FFFFF\nFfFFFwwwwFFFfF\nfFfFf....fFfFf"), art(7, 2, "..FF......FF..\n.FFFF....FFFF.\n.FfFFFFFFFFfF.\n.FFFFFFFFFFFF.\n.FFkyFFFFykFF.\n.FFFFFFFFFFFF.\n.FwFwFwwFwFwF.\n.FF........FF.\n.FF........FF.\n.fF........Ff."), art(10, 18, "wLwggwLw"), pair(lambda t: t.dots("w", (8, 19), (8, 20), (6, 17), (5, 17)).rows(10, 20, ".F\nFF")), spots("P", (9, 21), (18, 21)))
gear("class_element_sage", robe("W", 3), lambda g: g.poly([(12, 15), (10, 22.5), (18, 22.5), (15.6, 15)], "e"), line("E", (13, 15), (12, 18), (14, 20), (12, 22)), line("E", (15, 17), (16, 20), (15, 22)), pair(lambda t: t.poly([(9, 17), (4, 13), (7, 11), (11.4, 14.4)], "e").path("E", (4, 13), (8, 16)).path("e", (8, 18), (6, 22))), hem("g"), art(9, 8, "g.ggEEgg.g\n.gg.EE.gg."), art(12, 2, ".EE.\nEeeE\nEeeE\n.EE."), ring("e", 13.5, 9, 11.6, 8.6, 2), art(1, 6, ".E.\nEEE\n.E."), art(24, 6, ".E.\nEEE\n.E."), art(3, 0, "EE\nEE"), art(22, 0, "EE\nEE"), art(0, 14, "EE\nEE"), art(26, 14, "EE\nEE"), spots("q", (5, 4), (21, 4), (1, 11), (25, 11), (9, 0), (18, 0)))
gear("class_death_whisperer", cape("K", 4, 23), robe("K", 2), pair(lambda t: t.dots(".", (9, 22), (12, 22), (7, 22), (6, 23), (8, 23)).poly([(9, 16), (5, 9), (11, 14)], "k").path("w", (5, 9), (8, 14))), hood("K", "k"), art(9, 1, "w...ww...w\nww.wwww.ww\n.wwkwwkww.\n..wwwwww..\n...wkkw..."), pair(lambda t: t.path("w", (12, 16), (10, 17)).path("w", (12, 18), (11, 19)).path("w", (8, 19), (8, 21))), line("w", (13, 15), (13, 20)), line("w", (14, 15), (14, 20)), spots("z", (13, 17), (14, 17), (13, 16)), art(1, 8, ".zz.\nzkzk\nzzzz\n.ZZ.\n..Z.\n.Z.."), art(23, 5, ".zz.\nkzkz\nzzzz\n.ZZ.\n.Z..\n..Z."), art(24, 15, ".zz.\nkzkz\n.ZZ.\n..Z."), spots("Z", (2, 16), (3, 19), (22, 12)))
gear("class_inquisitor", cape("R", 4, 23), plate("K"), art(9, 15, "WWW....WWW\nWWWR..RWWW\nWWWR..RWWW\nVWWR..RWWV\n.WWR..RWW.\n.WW....WW.\n.VW....WV.\n.gg....gg."), shoulders("J", 2.8), pair(lambda t: t.path("g", (6, 15), (9, 16))), art(12, 15, "gyyg\nyxxy\ngyyg\n.gg.\n.gg."), art(5, 3, ".....RRRRRRRR.....\n.....RRRRRRRR.....\n.....RRRRRRRR.....\n.....ggggggggg....\nRRRRRRRRRRRRRRRRRR\n.rrrrrrrrrrrrrrrr.".replace("ggggggggg.", "gggggggg..")), art(9, 12, "KKKKKKKKKK\n.KKKKKKKK."), ring("H", 13.5, 4, 9, 4.4, 2), art(1, 10, ".x.\nxxx\n.x.\n.x."), art(24, 10, ".x.\nxxx\n.x.\n.x."), spots("H", (2, 8), (25, 8), (2, 15), (25, 15)))
gear("class_phantom", pair(lambda t: t.poly([(10, 14), (3, 19), (2, 26), (5, 23), (7, 27), (9, 23), (11, 26), (12, 20)], "s")), lambda g: g.ell(13.5, 17, 5.6, 3.4, "K"), art(9, 19, "KKKKKKKKKK\nKKsKKKKsKK\nsKKsKKsKKs\n.s.ssss.s."), hood("K", "v"), art(10, 9, "vvvvvvvv\nvvvvvvvv\nvEEvvEEv\nvvvvvvvv\nvvvvvvvv"), pair(lambda t: t.rows(3, 8, "..ss\n.ss.\nss..\n.s..").dots("s", (2, 14), (1, 18), (0, 22), (8, 3), (6, 5), (4, 26), (8, 27))), art(12, 15, "UEEU\n.UU."), line("U", (9, 14), (12, 16)), line("U", (18, 14), (15, 16)))
gear("class_relic_seeker", cape("L", 3), robe("L", 0), art(8, 14, ".FFF....FFF.\nFFFFF..FFFFF\n.FFFgggFFFF.\n.fFFgEEFFf..\n.bbbgEEgbbb."), art(6, 3, ".....LLLLLL.....\n....LLLLLLLL....\n....LLLLLLLL....\n....gggggggg....\n.LLLLLLLLLLLLLL.\n..llllllllllll.."), art(14, 10, "ggg\ngEg\nggg"), line("g", (17, 11), (18, 11)), lambda g: g.ell(4.6, 16, 3.4, 4.4, "F").rect(2, 12, 6, 1, "L").ell(4.6, 17, 1.4, 1.6, "f"), art(2, 7, ".gg..\ng..g.\n.gg..\n.gg.F\n..FFF"), line("F", (6, 11), (8, 7)), line("f", (7, 11), (9, 8)), art(20, 14, ".gEg.\ngEEEg\n.gEg.\n..g.."), art(19, 18, "LLLL\nLggL\nLLLL"), spots("Q", (22, 11), (24, 13), (19, 12), (25, 17), (2, 5)))

# ---- tamers and summoners
gear("class_tamer", robe("L", 0), art(9, 15, "PPP....PPP\nPPPP..PPPP\nPPP.TT.PPP\npP..TT..Pp\n.lllggLLL.\n.PP....PP.\n.pP....Pp."), art(7, 6, "...LLLLLLL....\n..LLLLLLLLL...\n.PPPPPPPPPPP..\nlllllllllllll."), line("w", (17, 7), (20, 3)), line("x", (18, 7), (21, 4)), pair(lambda t: t.ell(9, 15, 2, 1.4, "F")), lambda g: g.ell(20.6, 18, 2.2, 2, "L").ell(20.6, 18, 1.1, .9, "k"), line("L", (18, 16), (20, 17)), spots("w", (12, 15), (15, 15), (13, 16), (14, 16)), line("F", (6, 17), (5, 20), (7, 22), (9, 21)))
gear("class_summoner", robe("C", 2), line("e", (13, 16), (13, 22)), line("e", (14, 16), (14, 22)), pair(lambda t: t.poly([(9, 16), (6, 11), (11, 14)], "C").path("g", (6, 11), (8, 15)).dots("e", (8, 20), (10, 21), (9, 18))), hem("g"), hood("C", "D"), art(12, 6, ".EE.\nEeeE\n.EE."), art(12, 15, "gEEg\n.gg."), art(1, 9, "eee.\neEEe\neEEe\n.eee"), art(23, 9, ".eee\neEEe\neEEe\neee."), spots("q", (3, 14), (24, 14), (5, 6), (22, 6), (13, 1), (14, 2)))
gear("class_beast_king", cape("F", 6, 25), pair(lambda t: t.dots("f", (4, 22), (6, 24), (7, 21), (5, 19), (8, 23)).dots(".", (3, 25), (5, 25), (7, 25))), plate("L"), pair(lambda t: t.ell(7.6, 14.6, 3.8, 2.8, "F").poly([(5, 14), (2, 8), (7, 12)], "w").poly([(8, 13), (6, 8), (10, 12)], "w").rect(8, 17, 3, 1, "g")), art(7, 1, "..FF......FF..\n.FFFF....FFFF.\n.FfFFFFFFFFfF.\n.FFFFFFFFFFFF.\n.FFryFFFFyrFF.\n.FFFFFFFFFFFF.\nFFwFwFwwFwFwFF\nFF..........FF\nFF..........FF\nFFF........FFF\n.FF........FF."), art(9, 0, "g..g..g..g\ngg.gggg.gg\n.gggEEggg."), art(11, 15, "w....w\nwwggww\n.gEEg.\n..gg.."), art(10, 18, "LgLggLgL"), art(11, 19, "RRRRRR\n.RRRR."))
gear("class_grand_summoner", ring("e", 13.5, 23, 13, 4, clear=False), robe("U", 4), pair(lambda t: t.poly([(9, 17), (3, 9), (6, 8), (11.6, 14.4)], "U").path("g", (3, 8), (8, 16)).path("e", (8, 19), (6, 22))), line("e", (13, 16), (13, 22)), line("E", (14, 16), (14, 22)), hem("g"), hood("U", "u"), art(9, 2, "g...EE...g\ngg.EeeE.gg\n.ggEeeEgg.\n..ggEEgg.."), art(11, 15, "gEggEg\n.gEEg.\n..gg.."), *[art(x, y, t) for x, y, t in ((0, 10, ".ee.\neEEe\nexxe\n.ee."), (24, 10, ".ee.\neEEe\nexxe\n.ee."), (3, 2, "ee\nEe"), (23, 2, "ee\neE"), (0, 17, "E.E\n.E."), (25, 17, "E.E\n.E."))], spots("q", (2, 7), (25, 7), (6, 0), (21, 0)))
gear("class_worldcaller", ring("e", 13.5, 12, 13.4, 12, clear=False), ring("H", 13.5, 12, 11.8, 10.4, 2, clear=False), cape("n", 6, 25), pair(lambda t: t.dots("x", (6, 20), (4, 23), (8, 22), (6, 24), (7, 18)).dots("y", (5, 21), (8, 24))), robe("n", 2, 24), pair(lambda t: t.ell(7.8, 14.8, 3, 2.2, "g").poly([(9, 14), (5, 7), (11, 12)], "N").path("g", (5, 7), (9, 13))), line("E", (13, 16), (13, 24)), line("e", (14, 16), (14, 24)), hem("g", 24), art(11, 15, "gyEEyg\n.gxxg.\n..gg.."), art(8, 4, "g..g.EE.g..g\ngg.ggEEgg.gg\n.gggExxEggg.\n..gEgEEgEg.."), *[lambda g, x=x, y=y, c=c, d=d: g.ell(x, y, 1.9, 1.9, c).px(round(x - .6), round(y - .6), d) for x, y, c, d in ((13.5, 1, "e", "x"), (2.4, 7, "O", "o"), (24.6, 7, "N", "x"), (1.6, 17, "P", "x"), (25.4, 17, "U", "x"))], spots("x", (12, 18), (15, 20), (11, 22), (16, 23)))

# ================================================================ outfits of data/classes/more_classes.json
# The same canvas and helpers as above. Digits stand for colours that the older outfits did not need.
# Whatever is held is drawn at the right hand, so the large things of these classes are on the left or behind the head.
SECTION[0] = "classes"
HIGH += "A:linen G:venom M:earth Y:flame=3 1:linen-1 2:venom=4 3:ice 4:tan-1 5:gold-1 6:gold=2 7:white=3@0.6~ 8:flame 9:gore 0:pink "


def hole(x0=9, y0=7, x1=18, y1=14):
    """Room for the head in something large that stands behind it."""
    return lambda g: g.rect(x0, y0, x1 - x0 + 1, y1 - y0 + 1, ".")


def disc(c, x, y, r, ry=None): return lambda g: g.ell(x, y, r, ry or r, c)
def shape(c, *pts): return lambda g: g.poly(list(pts), c)
def block(c, x, y, w, h): return lambda g: g.rect(x, y, w, h, c)


# ---- tier 1
gear("class_monk", shape("O", (9, 14.4), (12.4, 14.4), (18.6, 18.4), (18.6, 20.4), (10, 20.4), (9.4, 17)), line("Y", (12, 15), (17, 18)), block("O", 8, 20, 12, 2), art(8, 22, "OOOO....OOOO"), art(13, 21, ".."), line("8", (11, 20), (10, 22)), line("8", (16, 20), (17, 22)), art(9, 19, "AAAAAAAAAA"), art(6, 19, ".AA\nAA.\nA1.\n.AA"), pair(lambda t: t.rect(8, 17, 2, 2, "A")),
     art(9, 9, "OOOOOOOOOO"), art(5, 8, "..OO\nOOO.\n..O.\n.OO.\n.O.."), *[lambda g, x=x, y=y: g.rect(x, y, 2, 2, "M").px(x, y, "F") for x, y in ((8, 14), (10, 16), (13, 17), (16, 16), (18, 14))])
gear("class_bard", robe("C", 0, 20), pair(lambda t: t.ell(8.2, 16.4, 2.4, 2.4, "C").dots("T", (6, 16), (8, 15), (8, 17), (8, 19), (10, 15))), art(9, 14, "TTTTTTTTTT\nTT.TTTT.TT"), art(11, 20, "TT..TT\nTT..TT"), line("M", (9, 19), (20, 12)), line("M", (9, 18), (19, 12)), art(19, 10, "MMM\nkMk\nMMM"), disc("M", 7, 19.4, 5, 4), disc("M", 10, 17.8, 3, 2.6), disc("f", 6.8, 19.4, 3.9, 2.9), disc("f", 10, 17.6, 1.9, 1.5), disc("k", 7.8, 19, 1.2), line("x", (9, 18), (17, 13)), line("M", (4, 19), (5, 21)),
     art(5, 4, "......CCCCC....\n...CCCCCCCCCC..\n..CCCCCCCCCCCC.\n.CCCCCCCCCCCCC.\n.CCCTTTTTTTTT..\n..CC..........."), art(14, 0, "......x.\n....xxx.\n..xxxV..\n.xxxV...\n.xV.....\n.V......"), spots("g", (15, 7), (14, 7)))
gear("class_alchemist", robe("A", 0, 21), art(9, 15, "MM.AAAA.MM\nMMAAAAAAMM\n.MAA11AAM."), art(8, 17, "MM........MM\nMM........MM"), spots("G", (12, 20), (15, 19), (12, 21)), spots("5", (16, 21)), block("L", 10, 18, 8, 1), art(11, 18, "r.3.2."), art(11, 19, "r.3.2."),
     art(8, 6, "..LLLLLLLL..\n.LLLLLLLLLL.\n.LL333L333LL\n.LL3x3L3x3L.\n.LL333.333L.".replace("LL\n.LL3x", "L.\n.LL3x")), spots("5", (10, 7), (17, 7)),
     line("5", (4, 6), (4, 11)), line("5", (4, 5), (7, 5)), line("5", (8, 6), (8, 8)), disc("3", 4.5, 15.5, 3.6, 3.6), disc("G", 4.5, 16.5, 3, 2.4), art(3, 10, "444\n3x3"), spots("2", (3, 16), (5, 15), (6, 17), (4, 18)), spots("x", (3, 14), (2, 15)), spots("7", (3, 3), (5, 2), (4, 1), (6, 3)))
gear("class_spearman", robe("A", 0, 21), line("1", (11, 15), (11, 21)), line("1", (13, 15), (13, 21)), line("1", (15, 15), (15, 21)), line("1", (17, 15), (17, 21)), block("L", 9, 18, 10, 1), art(12, 14, "CCCC\nCCCC\n.CC."), pair(lambda t: t.rect(8, 15, 2, 2, "I")),
     art(6, 5, ".....IIIIII.....\n....IIIIIIII....\n....IIIaaIII....\n.IIIIIIIIIIIIII.\nIIIIIIIIIIIIIIII\n.i............i."), disc("I", 5.5, 17.5, 4.3, 4.3), disc("C", 5.5, 17.5, 3.4, 3.4), line("W", (5, 14), (5, 21)), line("W", (2, 17), (9, 17)), disc("I", 5.5, 17.5, 1.4), spots("a", (5, 17)))

# ---- tier 2
gear("class_ironfist", line("L", (10, 15), (16, 19)), line("L", (17, 15), (11, 19)), art(12, 16, ".gg.\n.gg."), block("R", 10, 19, 8, 1), block("K", 10, 20, 8, 1), art(10, 21, "KKK..KKK"), art(8, 20, "R\nR\nR"),
     pair(lambda t: t.rect(7, 15, 3, 2, "K").ell(5.8, 19, 3.6, 3.3, "J").rect(3, 16, 5, 1, "g").dots("k", (4, 20), (6, 20), (4, 21), (6, 21), (8, 20)).dots("a", (3, 18), (5, 18), (7, 18))), art(9, 8, "KKKKKKKKKK\nKRRRRRRRRK"), art(4, 7, "...RR\n.RRR.\nRR...\n.RRR.\n....."))
gear("class_pilgrim", robe("A", 2), art(9, 15, "1A......A1\n1AA.CC.AA1"), line("1", (10, 17), (8, 22)), line("1", (17, 17), (19, 22)), block("L", 10, 18, 8, 1), hem("1"), shape("C", (12, 15), (16, 15), (15.6, 22), (12.4, 22)), art(12, 16, ".gg.\ngxxg\n.gg."), disc("L", 6, 13.6, 3, 2), spots("l", (5, 13), (6, 14), (5, 14)),
     art(3, 3, """
..........FF..........
.........FFFF.........
.......FFFffFFF.......
.....FFFFfFFfFFFF.....
...FFFFFfFFFFfFFFFF...
.FFFFFFfFFFFFFfFFFFFF.
4444444444444444444444
"""), line("M", (3, 11), (3, 22)), art(1, 14, ".5.\n5y5\n5Y5\n5y5\n555"), spots("H", (0, 15), (0, 17), (4, 13)))
gear("class_skald", cape("C", 4), pair(lambda t: t.path("D", (7, 18), (5, 22))), robe("L", 0, 20), art(8, 13, "...F....F...\n.FFFF..FFFF.\nFFfFFFFFFfFF\nFfFFfFFfFFfF\n.F..F..F..F."), block("g", 10, 18, 8, 1), art(11, 20, "MM..MM\nMM..MM"),
     art(8, 5, "...MMMMMM...\n..MMMMMMMM..\n.MMMMMMMMMM.\n.gggggggggg."), line("K", (17, 6), (21, 1)), line("k", (18, 6), (22, 3)), line("x", (17, 5), (19, 1)),
     art(1, 11, ".g.....g.\ngg.....gg\nggggggggg\ng.w.w.w.g\ng.w.w.w.g\ngg.www.gg\n.ggwwwgg.\n..ggggg..\n...ggg..."))
gear("class_standard_bearer", line("4", (6, 0), (6, 22)), line("M", (7, 0), (7, 22)), art(5, 0, "ggg"), shape("C", (7, 1.4), (-1, .4), (2, 5), (-1, 10.6), (7, 9.6)), line("y", (0, 1), (6, 2)), line("y", (0, 10), (6, 9)), art(3, 4, ".y.\nyyy\nyyy\n.y."), plate("I"), shoulders("I", 2.4), art(11, 15, "CCCCCC\nCCyyCC\nCCyyCC\nCCCCCC\nCCCCCC\n.C..C."), block("g", 11, 18, 6, 1),
     art(8, 6, "...IIIIII...\n..IIIIIIII..\n..IIIaaIII..\n..gggggggg..\n..I......I..\n..I......I..\n..I......I.."), art(12, 3, ".CC.\nCCCC\nCCCC"), art(6, 17, "JJJ\nJJJ"))
gear("class_bombardier", robe("9", 1), line("F", (13, 15), (13, 22)), line("F", (14, 15), (14, 22)), hem("F"), block("F", 9, 14, 10, 1), line("M", (10, 15), (18, 20)), *[lambda g, x=x, y=y: g.rect(x, y, 2, 2, "K").px(x, y, "a").px(x + 1, y - 1, "Y") for x, y in ((10, 16), (13, 18), (16, 20))],
     art(8, 5, "...MMMMMM...\n..MMMMMMMM..\n.MMMMMMMMMM.\n.55555.5555.\n.5333555335.\n.MM55..55MM.\nMMM......MMM\nMMM......MMM\n.MM......MM.".replace(".55555.5555.", ".MMMMMMMMMM.").replace(".5333555335.", ".M53355335M.")),
     disc("K", 4.6, 9.4, 4.1), disc("s", 5.4, 10.4, 2), art(2, 7, ".a\naa"), art(4, 4, "55\n55"), line("4", (5, 3), (7, 1)), art(7, 0, ".Y.\nYxY\n.Y."), spots("o", (6, 0), (10, 0), (10, 3)), line("L", (5, 13), (10, 16)))
gear("class_plague_doctor", robe("K", 2), line("k", (13, 15), (13, 22)), line("k", (10, 18), (8, 22)), line("k", (17, 18), (19, 22)), shoulders("K", 2.6), block("L", 9, 19, 10, 1), spots("g", (13, 19), (14, 19)), block("K", 9, 7, 10, 7), pair(lambda t: t.dots("K", (8, 13), (8, 14))),
     block("w", 11, 9, 7, 4), shape("w", (10, 9), (17, 9), (17, 13), (13, 14.6), (8, 16), (4, 19.6), (2.6, 19.6), (4, 15), (7, 11)), line("4", (12, 14), (8, 15), (4, 19)), line("V", (11, 12), (6, 15)), art(9, 9, "GGG\nG2G\nGGG"), art(15, 9, "GG\n2G\nGG"), spots("k", (6, 13)),
     art(4, 3, ".....KKKKKKKKK.....\n.....KKKKKKKKK.....\n.....GGGGGGGGG.....\nKKKKKKKKKKKKKKKKKKKK\n.kkkkkkkkkkkkkkkkkk."), art(19, 18, "33.\n2G3\nGG3\n.33"), spots("7", (20, 16), (21, 15), (20, 14)))
gear("class_lancer", shape("C", (11, 14), (2, 16), (0, 21), (4, 19.6), (3, 23), (8, 20), (11, 19)), line("D", (9, 16), (3, 19)), plate("J", "L"), disc("J", 18.4, 15, 2.8, 2.2), disc("J", 9.2, 15.6, 1.6), art(10, 15, "JJCCCCJJ\nJJJCCJJJ"), block("g", 10, 18, 8, 1), art(11, 21, "JJ..JJ"),
     art(8, 6, "...JJJJJJ...\n..JJJJJJJJ..\n..JJJJJJJJJ.\n.JJJJJJJJJJJ\n.JJJ....bbbb\n.JJ........."), shape("J", (10, 8), (4, 11), (6, 12), (10, 12)), shape("C", (16, 5.6), (12, 2.4), (6, 2), (0, 5), (4, 5.4), (1, 8.6), (7, 7), (12, 6.6)), line("c", (13, 4), (5, 4)), spots("g", (15, 6), (16, 6)))
gear("class_gatekeeper", robe("M", 1, 21), plate("I"), shoulders("I", 3), block("L", 10, 18, 8, 1), spots("g", (14, 18)), art(8, 5, "..IIIIIIII..\n.IIIIIIIIII.\n.IIIIIIIIII.\n.IkIkIIkIkI.\n.IkIkIIkIkI.\n.IkIkIIkIkI.\n.IkIkIIkIkI.\n.IIIIIIIIII."), art(12, 3, "RRRR\nRRRR"),
     art(0, 6, """
...MMMM...
.MMCCCCMM.
.MCCCCCCM.
MCCMMMMCCM
IIIMYYMCCM
MCCMYYMCCM
MCCMMMMCCM
MCCCCCCCCM
MCCCCCCggM
MCCCCCCgkM
MCCCCCCggM
IIIICCCCCM
MCCCCCCCCM
MCDDDDDDCM
MCCCCCCCCM
MMMMMMMMMM
"""), spots("a", (1, 10), (5, 10), (1, 17), (5, 17)))

# ---- tier 3
gear("class_bellbreaker", block("O", 10, 19, 8, 2), art(9, 21, "OOOO.OOOO\n.OO....OO"), art(9, 18, "RRRRRRRRRR"), art(12, 19, "gRRg\n.RR.\n.RR."), pair(lambda t: t.rect(7, 16, 3, 4, "R").dots("w", (7, 17), (8, 18), (9, 19), (9, 16), (7, 19))), art(9, 14, "MM......MM\nMMM....MMM\n.MMM..MMM.\n...MMMM..."), spots("y", (13, 17), (14, 17)),
     art(5, 0, """
.......MMMM.......
.......M..M.......
......555555......
....5555555555....
...555555555555...
...555555555555...
...555555555555...
...555555555555...
..MMMMMMMMMMMMMM..
.5555555555555555.
555555555555555555
"""), shape("g", (10, 3), (12, 2), (10.6, 8), (8.6, 8)), line("k", (17, 2), (15, 4), (17, 5), (15, 7), (16, 10)), line("k", (15, 4), (13, 5)), line("k", (17, 5), (18, 6)), pair(lambda t: arc(arc(t, 13.5, 6, 11, 8, "h", .8, 1.2), 13.5, 6, 13.4, 10, "h", .82, 1.18)))
gear("class_hermit", shape("S", (9, 13), (4, 17), (2.6, 23.6), (24.4, 23.6), (23, 17), (18, 13)), pair(lambda t: t.dots("P", (7, 15), (8, 14), (6, 16), (5, 18), (6, 18), (4, 21), (5, 21), (8, 21), (7, 15), (9, 15), (8, 16)).dots("p", (7, 16), (4, 19), (5, 22)).path("k", (9, 17), (8, 23))), art(4, 11, ".rr.\nrwrr\n.ww."), art(20, 13, ".rr\nrrw\n.w."),
     shape("W", (10, 13), (18, 13), (17, 18), (14, 23.4), (11, 18)), line("V", (12, 15), (13, 21)), line("V", (15, 15), (14, 20)), art(9, 12, "WWW....WWW\nWWWW..WWWW\n.WWWWWWWW."), art(8, 6, ".SSSSSSSSSS.\n.SSSSSSSSSS.\n.SPSSPPSSPS.\n.PPSSSPPSPP.\n.S........S.\n.S........S."), art(8, 2, "..4....4.4..\n4.444444444.\n.4M4M4M4M44.\n..4M4M4M44.."), art(11, 0, ".NN...\nYNNN..\n.NNNNN\n..NN.."), spots("x", (12, 1)))
gear("class_conductor", pair(lambda t: t.poly([(11, 17), (8, 18), (4, 25.6), (7.4, 25.6), (11, 21)], "K").dots("s", (9, 23))), robe("K", 0, 19), art(11, 14, "WWWWWW\nWWRRWW\n.WWWW.\n.WWWW.\n..WW.."), spots("g", (13, 17), (13, 18)), line("k", (11, 15), (12, 19)), line("k", (16, 15), (15, 19)), pair(lambda t: t.rect(8, 18, 2, 1, "W").rect(11, 20, 2, 2, "K")), pair(lambda t: t.poly([(11, 15), (8.4, 11.4), (9.4, 15)], "K")),
     art(6, 4, "....WWWWWWW.....\n..WWWWVWWWWWW...\n.WWWWWWWWVWWWW..\n.WVWWWWWWWWWVW..\n.WWWW......WWWW.\n.WWW........WWW.\n..WW........WW..\n.WWV........VWW.\n.WW..........WW."), line("x", (7, 17), (2, 11)), line("w", (6, 17), (1, 11)),
     *[(lambda g, k=k: [g.px(x, round(3 + k * 1.6 + 2.2 * math.sin(x / 4.2)), "h") for x in range(28) if g.a[max(0, min(27, round(3 + k * 1.6 + 2.2 * math.sin(x / 4.2))))][x] == "."]) for k in range(3)], art(1, 2, "..k\n..k\n..k\nkkk\nkk.".replace("k", "y")), art(21, 0, "yyyy\ny..y\ny..y\nyy.yy\nyy.yy"), art(24, 9, ".y\n.y\nyy"))
gear("class_siege_engineer", robe("L", 1), line("M", (13, 15), (13, 22)), art(9, 15, "FFF....FFF\n.FF....FF."), hem("F"), block("M", 9, 18, 10, 1), spots("g", (13, 18), (14, 18)), art(16, 18, "I.I\nI.i\n4.4\n4.."), pair(lambda t: t.rect(11, 21, 2, 1, "M")),
     shape("i", (-.4, 7), (5.6, 1.6), (15, 14), (9.6, 19.4)), line("a", (4, 5), (12, 15)), line("5", (0, 8), (6, 2)), line("5", (0, 7), (5, 2)), line("5", (5, 13), (10, 8)), line("5", (6, 13), (10, 9)), disc("k", 3, 4.6, 1.8, 1.6), line("L", (10, 19), (17, 15)), art(1, 14, ".nnnn.\nnnxnnn\nnxnxnn\nnnxnnn\nnnnnnn\n.nnnn."), hole(10, 9, 17, 13),
     art(8, 4, "...555555...\n..55555555..\n.5555555555.\n.5555555555.\n555555555555"), art(12, 4, "gggg\ngxxg\ngxxg\n.gg."), spots("7", (2, 1), (1, 2), (3, 0), (0, 1), (5, 0)), spots("o", (3, 4)), spots("O", (2, 4), (3, 5)))
gear("class_mutagenist", robe("W", 1, 21), line("V", (13, 15), (13, 21)), pair(lambda t: t.dots(".", (9, 21), (11, 21))), spots("2", (15, 17), (16, 20)), block("L", 10, 18, 8, 1), art(14, 18, "2.r"), disc("G", 6.4, 13.6, 5.4, 4.2), shape("G", (1, 14), (8, 14), (8.6, 21), (.6, 21)), art(0, 20, "GGGGGGGGG\nGGGGGGGGG\nGG.GG.GGG\nGG.GG.GG.\n.p.pp.pp."), line("p", (3, 14), (5, 16), (4, 19)), line("p", (8, 15), (8, 19)), spots("2", (4, 11), (8, 11), (6, 12)), art(9, 15, "WW\n.WW\n.W"), art(0, 19, "KKKKKKKKK\nggKKKKKgg".split("\n")[0]),
     art(9, 9, "LLLLLLLLLL\n.L3x3LGGG."), spots("2", (15, 11), (16, 11)), art(4, 1, "3x3\n3G3\n3G3\n2G2\nIII\nIII\n.I."), art(8, 0, "3x3\n3r3\n3r3\nIII\nIII"), line("5", (11, 3), (16, 4)), line("5", (17, 5), (19, 8)), line("5", (19, 9), (19, 14)), spots("7", (3, 0), (7, 0)))
gear("class_comet_lancer", shape("q", (12, 14), (0, 3), (0, 9), (3, 11), (0, 14), (4, 16), (1, 21), (10, 20)), shape("e", (12, 13), (2, 6), (4, 11), (2, 13), (5, 15), (4, 19), (11, 19)), shape("E", (12, 13), (5, 9), (7, 13), (6, 15), (11, 18)), spots("X", (1, 5), (3, 9), (1, 17), (0, 12), (4, 3), (7, 6)), plate("W", "J"), disc("W", 18.6, 14.8, 3, 2.2), shape("W", (18, 14), (24, 11), (21, 16)), art(10, 15, "WWgEEgWW\nWWWggWWW\nJWWWWWWJ\n.gggggg."), art(11, 20, "WW..WW\nEE..EE"),
     art(8, 5, "...WWWWWW...\n..WWWWWWWW..\n..WWWWWWWWW.\n..WWWWWWWWWW\n..WJJJJJJJWg\n..WEEEEEEEE.\n..WWJJJJJJW.\n...WWWWWWW.."), shape("e", (16, 6), (13, 1.6), (4, 0), (8, 3), (11, 6)), shape("E", (16, 6), (13, 3), (8, 1.4), (12, 5.6)), spots("g", (16, 5), (17, 6)), spots("E", (7, 22), (5, 24), (9, 23)), spots("q", (3, 23), (6, 23), (8, 24)))
gear("class_castellan", cape("9", 5, 23), plate("I"), art(7, 13, ".WWW......WWW.\nWWWWW....WWWWW\nWkWWWWWWWWWWkW\nWWWkWWWWWWkWWW\n.WW.WkWWkW.WW."), art(11, 17, "IIIIII\nIIkkII\nIIkkII\nIkkkkI"), art(9, 5, "JJJJJJJJJJ\nJJJJJJJJJJ\nJJJJggJJJJ\nJJJJggJJJJ\nJkkkggkkkJ\nJggggggggJ\nJJJJggJJJJ\nJJkJggJkJJ\nJJJJggJJJJ"), art(9, 3, "g.gg..gg.g\ngggggggggg"),
     art(1, 6, ".ggggg.\ngg...gg\ng..R..g\ng.RRR.g\ngg.R.gg\n.ggggg.\n..ggg..\n...g...\n..ggg..\n...g...\n...g...\n...g...\n...g...\n...g...\n...ggg.\n...g.g.\n...ggg.\n...g...".replace("R", ".")), line("y", (2, 7), (1, 9)), line("y", (4, 14), (4, 22)), art(17, 18, ".5.\n5.5\n.5.\n.55\n.5."))

# ---- tier 4
gear("class_unmoved_master", shape("S", (13.5, -1), (18, 5), (20.5, 6), (27.6, 22.6), (-.6, 22.6), (5, 9), (8, 8)), line("k", (21, 8), (23, 14), (22, 20)), line("k", (5, 11), (4, 16), (2, 21)), shape("x", (13.5, -1), (18, 4), (20, 5), (21.6, 8.6), (19, 7), (17, 9), (15, 6.6), (12, 9), (9.6, 7), (6.6, 9.6), (7, 8), (9.6, 4)), pair(lambda t: t.dots("P", (1, 21), (3, 20), (2, 21), (4, 21), (3, 21), (5, 22), (6, 21), (6, 22))), hole(9, 8, 18, 21),
     shape("O", (9, 14.4), (13, 14.4), (18.6, 18.6), (18.6, 19.6), (10, 19.6), (9, 17)), shape("O", (10, 18.6), (18, 18.6), (21, 22.6), (7, 22.6)), line("Y", (12, 15), (17, 18)), line("Y", (12, 20), (11, 22)), line("Y", (15, 20), (16, 22)), block("g", 9, 19, 10, 1), hem("g"), *[lambda g, x=x, y=y: g.rect(x, y, 2, 2, "M").px(x, y, "y") for x, y in ((8, 14), (10, 16), (13, 17), (16, 16), (18, 14))], art(12, 13, "WWWW\nWWWW\n.WW."), spots("y", (13, 9), (14, 9)))
PIPES = ((1, 9), (3, 6), (5, 4), (7, 2), (9, 1), (11, 0))
gear("class_choir_of_one", pair(lambda t: [t.rect(x, y, 2, 20 - y, "g" if i % 2 else "5").rect(x, y + 2, 2, 1, "k").px(x, y, "y").px(x, y + 1, "y") for i, (x, y) in enumerate(PIPES)]), pair(lambda t: t.rect(0, 17, 9, 3, "4").rect(0, 17, 9, 1, "M")), block("5", 13, 0, 2, 7), hole(8, 7, 19, 14), robe("C", 3, 24), shape("W", (12, 15), (16, 15), (17.6, 24.6), (10.4, 24.6)), line("g", (12, 15), (10, 24)), line("g", (15, 15), (17, 24)), hem("g", 24), art(7, 13, "WW........WW\n.WWWW..WWWW.\n..WWWWWWWW..".replace("........WW", "..........WW").replace("WWWW..WWWW.", "WWWW....WWWW.").replace("..WWWWWWWW..", "..WWWWWWWWWW..")), art(12, 17, ".gg.\ngEEg\n.gg."),
     art(9, 7, "g..gEEg..g\ngggggggggg"), art(0, 21, "yyy\ny.y\ny.y".replace("y", "H")), art(24, 20, "..H\n..H\nHHH"), spots("H", (4, 22), (23, 24), (1, 26)))
gear("class_goldmaker", robe("P", 3), lambda g: [g.px(x, y, "g") for y in range(14, 23) for x in range(14) if g.a[y][x] == "P"], line("y", (10, 16), (7, 21)), line("5", (12, 17), (11, 22)), line("p", (16, 17), (18, 22)), shoulders("p", 2.4), disc("y", 8.6, 14.8, 2.6, 2), hem("y"), art(12, 14, "gEEg\ngEEg\n.gg.\n.gg."), block("5", 13, 18, 1, 5),
     art(10, 8, "gggg\nggyg\nyggg\ngkkg\nyggg\n.ggg"), art(8, 3, "....ggPP....\n...gggPPP...\n...yggPPP...\n..yygggPPPP.\n5555555ppppp\n5555555ppppp".replace("yygggPPPP.", "yyggPPPP..").replace("5555555ppppp", "555555pppppp")), art(13, 0, ".x\nxxx\n.x"),
     disc("3", 3.4, 12, 3.6), disc("y", 3.4, 13, 2.9, 2.2), spots("x", (2, 10), (1, 11)), spots("g", (3, 14), (5, 13)), art(2, 5, "333\n3.3\n3.3\n3.3".replace(".", "g")), line("3", (4, 5), (7, 6)), spots("y", (7, 8), (7, 10)), art(1, 16, "I...I\nIIIII\nI.o.I\nI.Y.I"), *[art(x, y, ".yy.\nygyy\ny5gy\n.yy.") for x, y in ((22, 1), (24, 9), (20, 6))][:2])
gear("class_horizon_lancer", *[line(c, a, b) for c, a, b in (("4", (12, 17), (1, 2)), ("4", (14, 17), (7, 1)), ("4", (10, 19), (0, 9)))], *[spots("a", *p) for p in (((0, 0), (1, 1), (0, 1), (1, 0), (1, 2)), ((6, 0), (7, 1), (7, 0), (6, 1)), ((0, 8), (0, 7), (1, 8)))], shape("U", (10, 13.4), (18, 13.4), (27.6, 18.4), (-.6, 18.4)), shape("R", (4, 16.4), (24, 16.4), (27.6, 19), (27.6, 20.4), (-.6, 20.4), (-.6, 19)), lambda g: g.rect(0, 20, 28, 1, "O").rect(1, 21, 26, 1, "Y").rect(3, 22, 22, 1, "y"), pair(lambda t: t.dots("x", (6, 16), (4, 17), (8, 15), (3, 18))), hole(11, 20, 16, 23), plate("K", "K"), pair(lambda t: t.ell(8.8, 14.8, 2.6, 1.8, "g")), line("g", (11, 15), (13, 18)), line("g", (16, 15), (14, 18)), art(12, 15, ".yy.\n.yy."), block("g", 10, 18, 8, 1), art(11, 21, "gg..gg"),
     art(8, 5, "...KKKKKK...\n..KKKKKKKK..\n..KKKggKKK..\n..KKKggKKK..\n..gggggggg..\n..Kyy..yyK..\n..KK....KK..\n..KKK..KKK.."), pair(lambda t: t.poly([(10, 9), (4, 6), (8, 7), (5, 2.6), (10, 6)], "g")), art(13, 1, "RR\nRR\nOO\nOO"))
gear("class_last_gate", lambda g: g.ell(13.5, 11.4, 13.6, 11.6, "S").rect(0, 11, 28, 13, "S").ell(13.5, 12, 9.6, 8.4, "h").rect(4, 12, 20, 12, "h"), pair(lambda t: [t.path("k", a, b) for a, b in (((0, 13), (3, 13)), ((0, 17), (3, 17)), ((0, 21), (3, 21)), ((1, 7), (4, 9)), ((5, 2), (7, 5)), ((10, 0), (11, 3)))]), pair(lambda t: t.poly([(3.6, 9), (7.6, 6), (7.6, 24.6), (3.6, 23)], "4").path("M", (6, 8), (6, 23)).rect(4, 12, 4, 1, "I").rect(4, 19, 4, 1, "I").dots("g", (7, 15), (7, 16))), art(12, 0, "gggg\ngEEg\n.gg."), plate("K"), shoulders("i", 2.4), line("E", (13, 15), (13, 20)), line("E", (14, 15), (14, 20)), pair(lambda t: t.path("g", (12, 15), (12, 19)).rect(11, 21, 2, 1, "g")),
     art(9, 6, "..KKKKKK..\n.KKKKKKKK.\n.KKKEEKKK.\n.KKKEEKKK.\n.KEEEEEEK.\n.KKKEEKKK.\n.KKKEEKKK.\n..KKEEKK.."), art(9, 5, "g.g.gg.g.g\n.gggggggg."), lambda g: g.rect(4, 23, 20, 1, "S"))

# ---- tier 5
gear("class_worldpillar", pair(lambda t: t.rect(2, 9, 5, 14, "W").rect(1, 8, 7, 1, "g").rect(1, 22, 7, 2, "g").path("V", (3, 10), (3, 21)).path("V", (5, 10), (5, 21))), lambda g: g.rect(0, 6, 28, 2, "S").rect(1, 5, 26, 1, "P").rect(3, 4, 22, 1, "p"), art(2, 0, "..WW.....................\n.WSSW...PP..........PP...\n.SSSS..PPPP...RRR..PPPP..\nSSSSSS.PPPP..RRRRR.PPPP..\nSSSSSSS.M.....AkA...M....\n".replace("AkA", "AkA")), spots("y", (17, 4)), pair(lambda t: t.dots("M", (4, 8), (10, 8)).dots("S", (3, 8), (11, 8))), cape("n", 1, 22), plate("g"), shoulders("W", 2.8), pair(lambda t: t.path("g", (7, 15), (10, 16))), art(10, 15, "gWWyyWWg\nWWyxxyWW\nWWyxxyWW\ngWWyyWWg"), art(11, 19, "NNNNNN\nNN..NN"), pair(lambda t: t.rect(11, 21, 2, 1, "W")), art(8, 8, "..gggggggg..\n..gWgEEgWg..\n..g......g.."), pair(lambda t: t.dots("H", (8, 11), (8, 18), (0, 10), (0, 14), (0, 18))))


def staves(t):
    """Wings made of lines of music, spread from the shoulders."""
    for i in range(5):
        for k in range(30):
            u = k / 29
            t.px(round(11 - 11 * u), round(15 + i * .7 - u * (12.4 - i * 2.4) - 2.2 * math.sin(u * math.pi)), "g" if i % 2 == 0 else "5")


gear("class_first_song", ring("h", 13.5, 7, 9, 7, 2), pair(staves), pair(lambda t: t.rect(2, 7, 2, 2, "x").path("x", (3, 7), (3, 1)).path("x", (3, 1), (5, 2)).rect(5, 14, 2, 2, "x").path("x", (6, 14), (6, 10))), robe("W", 4, 25), shape("n", (12, 15), (16, 15), (19, 25.6), (9, 25.6)), pair(lambda t: t.path("g", (11, 15), (8, 25)).dots("x", (12, 22), (13, 19)).dots("y", (11, 24))), hem("g", 25), art(8, 14, "WWWggggggWWW\n.WWgyxxygWW.\n...gyxxyg...\n....gyyg...."), art(8, 3, ".....xx.....\n.....xx.....\n..g.gyyg.g..\n..ggyEEygg..\n.gggyEEyggg.\n.g........g."), spots("H", (13, 1), (14, 1), (5, 23), (22, 23), (2, 20), (25, 20)))
gear("class_sunmaker", *[ray("Y" if i % 2 else "o", i / 8, 10, 13.6 if i % 2 == 0 else 12.4, 13.5, 10, 1) for i in range(16)], disc("O", 13.5, 10, 10.6, 10), disc("Y", 13.5, 10, 9.2, 8.6), disc("y", 13.5, 10, 7.6, 7), hole(9, 7, 18, 15), robe("U", 4, 25), pair(lambda t: t.poly([(9, 17), (3, 13), (5, 11), (11.6, 14.4)], "U").path("g", (3, 13), (8, 17)).path("O", (7, 20), (5, 25)).path("Y", (8, 21), (7, 25)).dots("x", (10, 21), (9, 23), (11, 24), (10, 18)).dots("y", (11, 20), (8, 19))), line("g", (12, 18), (12, 25)), line("g", (15, 18), (15, 25)), hem("g", 25), spots("x", (13, 22), (14, 24)), art(11, 15, "OYyyYO\nYyxxyY\nYyxxyY\nOYyyYO"),
     art(8, 5, "...g.gg.g...\n..ggUggUgg..\n..gUUxxUUg..\n..ggggggggg.\n".replace("ggggggggg.", "gggggggg..")), disc("Y", 2.6, 12, 2.2), disc("x", 2.6, 12, 1.1), spots("o", (0, 9), (5, 8), (0, 15)))

# ================================================================ townsfolk
SECTION[0] = "people"
outfit("job_farmer", """
.....yyyyyy.....
....yyyyyyyy....
.yyyYYYYYYYYyyy.
..yyyyyyyyyyyy..
................
................
................
................
....CCC..CCC....
...CCLCCCCLCC...
...DCLLLLLLCD...
....CLLLLLLC....
.....LLbbLL.....
.....LLLLLL.....
.....LL..LL.....
.....LL..LL.....
.....BB..BB.....
""", WEAR + "y:tan+1 Y:tan=1 ", y=1)
outfit("job_baker", """
.....WWWWW......
....WWWWWWWW....
....WWWWWWWW....
.....VVVVVV.....
................
................
................
................
....WWW..WWW....
...CWWWWWWWWC...
...CWWCWWCWWC...
...WWWWWWWWWW...
....WWWWWWWW....
....WWVWWVWW....
....WWWWWWWW....
.....CC..CC.....
.....LL..LL.....
""", WEAR, y=1)
outfit("job_carpenter", """
................
................
.....LLLLLL.....
....llllllll....
................
................
................
................
....TTT..TTT....
...TTLTTTTLTT...
...TTLLLLLLTT...
....TLLiLLLT....
.....LLiiLL.....
....yllbblly....
....yLLLLLLy....
.....DD..DD.....
.....BB..BB.....
""", WEAR + "y:wood=4 ", y=1)
outfit("job_trader", """
......r.........
....CCCrCCC.....
...CCCCCCCCCC...
....DDDDDDDD....
................
................
................
................
....FFFFFFFF....
...CFFFFFFFFC...
...CCCbTTbCCC...
...CCCTTTTCCC...
....lllbbllLL...
....CCTTTTCLL...
....CCTTTTCC....
....CCC..CCC....
.....BB..BB.....
""", WEAR + "r:white=4 F:tan+1 ", y=1)
outfit("job_guard", """
......IIII......
....IIIIIIII....
....IIIIIIII....
...iiiiiiiiii...
................
................
................
................
...III....III...
..IIICCCCCCIII..
..iICCCbbCCCIi..
....CCbbbbCC....
....CCCbbCCC....
....lllbblll....
.....CCCCCC.....
.....II..II.....
.....BB..BB.....
""", WEAR, y=1)
outfit("job_child", """
................
................
................
................
................
................
................
................
....CCC..CCC....
...CCTCCCCTCC...
....CTTTTTTC....
....CTTbbTTC....
.....TTTTTT.....
.....TTTTTT.....
.....TT..TT.....
................
.....LL..LL.....
""", WEAR, y=1)
outfit("job_elder", """
................
................
................
................
................
................
................
................
...TTT....TTT...
..TTTTTTTTTTTT..
...CTTTTTTTTC...
...CCCTTTTCCC...
...DCCCTTCCCD...
....CCCCCCCC....
....CCCDDCCC....
....CCCDDCCC....
...DDDDDDDDDD...
""", WEAR, y=1)

# ---- orcs, wolves and bears that rose again
SECTION[0] = "undead"
DORC = ORC.replace(":orc", ":dead_orc") + "m:gore=2 M:gore=0 b:bone=3 L:leather-1 "
add("orc_zombie", """
......kkkk......
.....kOOmOk.....
....OOOmMmOO....
....OOOOmOOO....
...eOOwwOwwOe...
....OOwoeOwo....
....wMMMMMMw....
.AAAwwOMMOwwAAA.
AAAA0LLLLLL0AAAA
AAAA0OmbmOO0AAmA
AAA.0ObMbmO0.AAb
AAA.0llBBll0.AAA
HHH..LLL.L...HHH
.....LL..OO.....
.....OO..OO.....
....OOO..bOO....
""", DORC + "o:#1a1420 l:leather=1 ", hand=[16, 14])
add("orc_skeleton", """
......BBBB......
.....BBBBBB.....
....BBBBBBBB....
....BkkBBkkB....
....BkEBBkEB....
....BBBkkBBB....
....wBkBkBkw....
.BBBwwkBkBwwBBB.
BBBB.BBBBBB.BBBB
BB...kBkkBk...BB
.B..BBBBBBBB..B.
.K...BBBBBB...K.
BBB..lLgLl...BBB
.....BB..BB.....
.....B....B.....
....BBB..BBB....
""", DEATH, hand=[16, 14])
add("wolf_zombie", """
..............F.....
..............FeF...
T............FFmFF..
TT..DDDmDDDDHHmMwwH.
.TTFFmMMmFFHHHHHwoHn
..TFFMbMbFFFHHHHLLL.
..GGFmMbMFFFFHMMMw..
..GGGFFmFFFLLLwMwM..
..GG.lL.LLFFFF......
..GG.DD...FF.DD.....
..b...D...F...D.....
..G...D...F...b.....
..GG..DD..FF..DD....
""", BEAST.replace(":pelt", ":dead_fur") + "m:gore=2 M:gore=0 b:bone=3 o:#17131f ")
add("wolf_skeleton", """
..............B.B...
..............BBB...
B............BBBBB..
.B...b.b.b.bBBBkkBB.
.KB.BKBKBKBKBBBkEBBk
..KBBKBKBKBKBBBBBBBB
..BBkBkBkBkBk.BwBwB.
..BBkBkBkBkBB.KKKK..
..B..B.B.BkBB.......
..B..K....B..K......
.B...K....B..K......
..B..K....B..K......
..BB.KK...BB.KK.....
""", DEATH)
g = G(20); ursine(g, .7, 0, .6)
g.ell(8, 9, 2.6, 2.2, "m").ell(8, 9, 1.7, 1.4, "M").path("b", (7, 8), (7, 10)).path("b", (9, 8), (9, 10)).ell(13, 7, 1.3, 1.1, "m").dots("x", (16, 7), (17, 7)).px(17, 8, "o").dots("m", (16, 12), (17, 13), (4, 14), (12, 15)).rect(2, 15, 3, 1, "b")
add("bear_zombie", g, BEAR.replace(":fur", ":dead_fur") + "m:gore=2 M:gore=0 b:bone=3 o:#17131f x:#f0ecd0 ")
g = G(20)
g.ell(8.6, 9.6, 6, 4.8, "k").path("B", (3, 10), (6, 6), (11, 4), (14, 7))
for i, x in enumerate((4, 6, 8, 10, 12)): g.path("B", (x + 1, 6 + abs(i - 3) // 2), (x, 10), (x + 1, 14 - i // 3)).px(x, 5 + abs(i - 3) // 2, "b")
g.tube("B", [(5, 12), (4, 17)], 1.4, 1.1).tube("B", [(12, 11), (11.6, 17)], 1.4, 1.1).tube("K", [(8, 13), (8, 17)], 1.1, .9).tube("K", [(15, 11), (15, 17)], 1.1, .9)
g.ell(15.4, 8, 3, 2.9, "B").poly([(16, 7), (19.6, 9), (19.4, 11), (15.6, 11.4)], "B").ell(13.6, 5.4, 1.1, 1.1, "B").ell(16, 5, 1.1, 1.1, "B").dots("k", (16, 7), (17, 7), (16, 8), (19, 9), (17, 11), (19, 11)).px(17, 8, "E").dots("w", (16, 11), (18, 11), (18, 12), (16, 12))
for x, c in ((2, "B"), (10, "B"), (7, "K"), (14, "K")): g.rect(x, 17, 4, 1, c).px(x + 3, 17, "w")
add("bear_skeleton", g, DEATH)

# ================================================================ materials of the new races
SECTION[0] = "materials"
add("mat_orc_tusk", """
......qq......
.....qqqq.....
.....qqqQ.....
....qqqQ......
....qqqQ......
...qqqqQ......
...qqqQ.......
...qqqQ...qq..
...qqqqQ.qqq..
....qqqqqqqQ..
....gqqqqqQ...
....gggQQQ....
.....gG.......
""", ITEM + "q:bone")
add("mat_wolf_pelt", """
.VV......VV.
.VVV.VV.VVV.
..VVVVVVVV..
.VVVVVVVVVV.
.VVVvvvvVVV.
VVVvvvvvvVVV
.VVVvvvvVVV.
.VVVvvvvVVV.
.VVVVVVVVVV.
VVV.VVVV.VVV
VV...VV...VV
.....VV.....
.....V......
""", "V:stone+1 v:stone=4 ")
add("mat_bear_hide", """
.VVV....VVV.
.VVVVVVVVVV.
..VVVVVVVV..
.VVVVVVVVVV.
VVVVvvvvVVVV
VVVvvvvvvVVV
VVVvvvvvvVVV
VVVVvvvvVVVV
VVVVVVVVVVVV
VVVV.VV.VVVV
wVwV....VwVw
""", "V:earth v:earth+1 w:bone=4 ")
add("mat_spider_silk", """
....zzzz.....
..zzwwwwzz...
.zwwzzzzwwz..
.zwzzwwzzwz..
zwwzwzzwzwwz.
zwzzwzzwzzwz.
zwwzzwwzzwwz.
.zwwzzzzwwz..
.zzwwwwwwzz..
...zzzzzz.z..
...........z.
....zzzz..z..
........zz...
""", "z:white=3 w:white=2 ")
add("mat_demon_horn", """
...........h.
..........hh.
.........hhh.
........hhhj.
.......hhjj..
..R...hhhj...
.RRhhhhhjj...
.RrhjhhjhJ...
RRrhhjhhJ....
.RrjhhjJ.....
..RrJJJ......
""", "h:dark+1 j:dark=1 J:dark=0 R:red r:flame=3 ")
add("mat_angel_feather", """
..........ww
........wwwW
......wwwwgW
.....wwwwgW.
....wwwwgwW.
...wwwwgwW..
...wwwgwwW..
..wwwgwwW...
..wwgwwW....
..wgwWW.....
..gWW.......
.g..........
g...........
""", "w:white W:white=1 g:gold=3 ")
add("mat_spirit_essence", """
.....h......
....hWh.....
....hWh.....
...vzzzv....
...vaaav....
..vaaaaav...
.vaaxxaaav..
.vaxxaaaav..
.vaaaaAaav..
.vaAaaaAav..
..vaaAaav...
...vvvvv....
""", "h:leather W:leather=1 v:ice=2 z:ice=4 a:element=3 A:element=4 x:#ffffff ")
add("mat_heartwood", """
....wwwww...
..wwWWWWWww.
.wWWaaaaWWw.
.wWabbbbaWw.
wWabbeebbaWw
wWabeEEebaWw
wWabbeebbaWw
.wWabbbbaWw.
.wWWaaaaWWwn
..wwWWWWWwnn
....wwwww.n.
""", "w:wood=1 W:wood a:tan=3 b:flame=3 e:flame=4 E:#ffffff n:green=3 ")
add("mat_golem_core", """
...SSSSSS...
..SssssssS..
.SssgggGssS.
SssgeeeeGssS
SsgeeEEeeGsS
SsgeExxEeGsS
SsgeExxEeGsS
SsgeeEEeeGsS
SssgeeeeGssS
.SssGGGGssS.
..SssssssS..
...SSSSSS...
""", "S:stone=1 s:stone g:gold=3 G:gold=1 e:element=2 E:element=3 x:element=4 ")
add("mat_mimic_tongue", """
.pppp........
prrrrpp......
prrrrrrp.....
.pprrrrrp....
...pprrrrp...
.....prrrp...
.....prrrp...
....prrrp..n.
...prrrp..np.
...prrrppprp.
...pprrrrrp..
....ppppppg..
.......g..g..
""", "p:pink=2 r:pink=3 n:pink=1 g:#8ce060@0.8 ")

# ---- boars, deer and foxes that rose again
SECTION[0] = "undead"
def dead_coat(kind): return kind.replace(":swine", ":dead_fur").replace(":deerhide", ":dead_fur").replace(":foxfur", ":dead_fur") + "z:gore=2 Z:gore=0 x:#f0ecd0 "


g = G(20); boar(g, .82, .2, .6, .6)
g.ell(7, 10, 2.8, 2.3, "z").ell(7, 10, 1.9, 1.5, "Z").path("h", (6, 9), (6, 11)).path("h", (8, 9), (8, 11)).ell(13, 8, 1.3, 1.1, "z").dots("x", (15, 8), (16, 8)).px(16, 9, "k").dots("z", (17, 13), (4, 15), (11, 15)).dots("w", (17, 12), (15, 13)).rect(4, 16, 1, 2, "b")
add("boar_zombie", g, dead_coat(BOA))
g = G(20)
g.ell(9, 10, 6.4, 4.4, "k").path("B", (2, 11), (4, 7), (9, 5), (13, 5), (15, 8))
for i, x in enumerate((4, 6, 8, 10, 12)): g.path("B", (x + 1, 6), (x, 10), (x + 1, 14 - (i == 0) * 2)).px(x, 4 + (i < 2), "b").px(x - 1, 3 + (i < 2), "b")
for x, c in ((5, "B"), (12, "B"), (8, "K"), (15, "K")): g.path(c, (x, 13), (x, 17)).px(x + 1, 17, c)
g.poly([(12, 6), (16, 6), (19.6, 11), (19.2, 13), (15, 13.4), (12.4, 12)], "B").dots("k", (15, 8), (16, 8), (15, 9), (19, 11), (18, 10)).px(16, 9, "E").path("k", (14, 12), (18, 12)).dots("w", (15, 12), (17, 12)).poly([(17, 13), (19, 12), (19.4, 8.6), (18, 12)], "w")
add("boar_skeleton", g, DEATH)
g = G(20); deer(g, .84, .4, .6)
g.ell(8, 10, 2.4, 1.9, "z").ell(8, 10, 1.5, 1.1, "Z").dots("h", (7, 10), (9, 10)).dots("z", (13, 8), (12, 12), (4, 11), (17, 7)).dots("x", (15, 5), (16, 5)).px(16, 4, "k").path("z", (12, 9), (13, 6)).dots("b", (3, 17), (3, 16)).dots(".", (6, 17))
add("deer_zombie", g, dead_coat(DEE))
g = G(20)
g.path("B", (2, 10), (6, 8), (11, 9), (13, 7), (15, 4)).path("K", (12, 9), (14, 6)).ell(7.4, 11, 4.6, 2.4, "k")
for x in (4, 6, 8, 10): g.path("B", (x, 9), (x, 12), (x + 1, 13))
for (a, b_, c_), ch in ((((3, 11), (2, 14), (3, 18)), "B"), (((11, 11), (11, 15), (11, 18)), "B"), (((6, 12), (5, 15), (7, 18)), "K"), (((13, 11), (14, 15), (13, 18)), "K")): g.path(ch, a, b_, c_).px(c_[0] + 1, 18, ch)
g.ell(15, 4.4, 1.9, 1.8, "B").poly([(15, 3.4), (19, 5), (18.8, 7), (15, 6.6)], "B").dots("k", (15, 4), (16, 4), (18, 5)).px(16, 5, "E").dots("w", (17, 7), (18, 7)).path("b", (14, 3), (12, 1), (12, 0)).path("b", (15, 2), (16, 0)).dots("b", (11, 2), (17, 1))
add("deer_skeleton", g, DEATH)
g = G(20); vulpine(g, .83, 0, 1)
g.ell(8, 12, 2, 1.6, "z").ell(8, 12, 1.2, 1, "Z").dots("h", (7, 12), (9, 12)).dots("z", (3, 11), (2, 8), (13, 11), (18, 9)).dots("x", (16, 8), (15, 8)).px(16, 7, "k").dots(".", (1, 6), (4, 4), (3, 9), (15, 3)).dots("h", (2, 6), (2, 5), (5, 17))
add("fox_zombie", g, dead_coat(FOX))
g = G(20)
g.path("B", (6, 11), (3, 11), (1, 8), (2, 4), (3, 2)).dots("b", (2, 10), (0, 7), (3, 6), (1, 4), (4, 3)).path("B", (5, 11), (9, 9), (13, 10)).ell(8.6, 12, 4, 2, "k")
for x in (6, 8, 10, 12): g.path("B", (x, 10), (x, 13))
for x, c in ((5, "B"), (12, "B"), (7, "K"), (14, "K")): g.path(c, (x, 13), (x, 17)).px(x + 1, 17, c)
g.ell(14.6, 8, 2.5, 2.2, "B").poly([(15.6, 7), (19.6, 9), (15.6, 10.4)], "B").poly([(12.6, 7), (12.8, 3), (15, 6)], "B").poly([(15, 6), (16.4, 2.6), (17.4, 6.4)], "B").dots("k", (15, 8), (16, 8), (15, 7), (19, 9)).px(16, 7, "E").dots("w", (16, 10), (18, 10))
add("fox_skeleton", g, DEATH)

# ---- what hunters bring home
SECTION[0] = "materials"
add("mat_rabbit_fur", """
...VV..VV...
...VV..VV...
..VVVVVVVV..
.VVVVVVVVVV.
.VVVvvvvVVV.
VVVvvvvvvVVV
VVVvvvvvvVVV
.VVVvvvvVVV.
.VVVVVVVVVV.
..VVVVVVVV..
.VV..ww..VV.
.....ww.....
""", "V:coney v:coney+1 w:white=4 ")
add("mat_rabbit_foot", """
....gggg....
...g....g...
....gggg....
....GGGG....
....VVVV....
...VVVVV....
...VVVVV....
...VVVVV....
...VVVVVVV..
..VVVVVVVVV.
..VVvVvVvVV.
...wwwwwww..
""", ITEM + "V:coney v:coney=1 w:white=4 ")
add("mat_boar_hide", """
.d.dd.dd.d..
.VVVVVVVVVV.
.VVVVVVVVVVV
..VVVVVVVVV.
.VVVdVVdVVV.
.VVVVVVVVVV.
VVVVdVVVdVVV
VVVVVVVVVVVV
.VVVVdVVVVV.
.VVVVVVVVVV.
VVV.VVVV.VVV
VV...VV...VV
""", "V:swine d:swine=1 ")
add("mat_boar_tusk", """
........q...
.........q..
.........qq.
.........qqQ
.........qqQ
........qqqQ
.......qqqQ.
.g...qqqqQQ.
.gggqqqqQQ..
.GggqqQQQ...
..GG.QQ.....
""", ITEM + "q:bone Q:bone=1 ")
add("mat_antler", """
.q......q...
.q..q...q.q.
.q..q..qq.q.
.qq.q..q.qq.
..qqq.qqqq..
q..qqqqq....
qq.qqq......
.qqqqQ......
..qqQ.......
..qqQ.......
..qqQ.......
.gGGGg......
""", ITEM + "q:bone=3 Q:bone=2 g:tan=3 G:tan=1 ")
add("mat_fox_tail", """
........www.
......wwwww.
.....wwwwww.
....VVwwww..
...VVVVVVV..
..VVVVVVVV..
..VVVvVVV...
.VVVvVVVV...
.VVVVvVV....
..VVVVV.....
...VVV......
..gG........
.gG.........
""", ITEM + "V:foxfur v:foxfur=4 w:white ")
add("mat_bat_wing", """
b...........
bb.......bb.
.bWWWWbbbWWb
.bWbWWbWWWWW
..bWbWbWWWWW
..bWWbbWWWW.
..bWWWbWWW..
...bWWbWWW..
...bWW.bWW..
...bW..bW...
....b...b...
""", "W:batfur-1 b:batfur+1 ")

# ================================================================ things made from the new races
SECTION[0] = "items"
add("item_claw_dagger", """
.........w..
........wwW.
.......wwwW.
......wwwW..
......wwW...
.....wwwW...
...g.wwW....
...ggwW.....
....ggg.....
..hh..gg....
.hH.........
hH..........
""", ITEM + "w:bone=4 W:bone=2 ")
add("item_tusk_axe", """
...ww.......
..www....ww.
..www...ww..
..wwwWWww...
...wwwwwW...
....WwwwW...
.....wwwwW..
....ww.WWwW.
...ww....wW.
..hh........
.hh.........
hh..........
""", ITEM.replace("w:wood=2 W:wood=3", "w:bone=4 W:bone=2") + "h:wood=2 ")
add("item_silk_bow", """
wWWWw.........
z...PWW.......
.z....WWw.....
..z.....WP....
...z.....Ww...
....z.....W...
.....z....Ph..
......z...hP..
.......z...WW.
........z..wW.
.........z..W.
..........z.P.
...........zW.
............w.
""", ITEM + "z:white=4 P:purple=3 w:dark=3 W:dark=2 h:purple=2 ")
add("item_wolf_cloak", """
..V.....V...
..VV...VV...
..VVVVVVV...
..VyVVVyV...
..VVVkVVV...
..zVVVVVz...
.zzzzzzzzz..
.VVVVVVVVVV.
VVVVvVVVVVV.
VVvVVVVvVVVV
VVVVVvVVVVVV
VVvVVVVVvVVV
V.VV.VVV.VV.
""", ITEM + "V:stone+1 v:stone=1 y:#ffc840 z:white=3 k:#17131f ")
add("item_bearskin", """
.VV....VV...
.VeV..VeV...
.VVVVVVVV...
..VkVVkV....
..VVnnVV....
.VVVVVVVVV..
VVVVVVVVVVV.
VVVvvvvvVVV.
VVVvvvvvVVV.
.VVvvvvvVV..
.VVVvvvVVV..
.VVVVVVVVV..
wVwV..VwVw..
""", ITEM + "V:earth+1 v:earth=4 e:pink=2 k:#17131f n:#17131f w:bone=4 ")
armor("item_silk_robe", ROBE, "white", all_of(lambda g: g.line(7, 3, 7, 14, "p").line(8, 3, 8, 14, "P").line(3, 14, 12, 14, "p").line(6, 8, 9, 8, "p"), lambda g: g.dots("z", (5, 11), (10, 12), (4, 5), (11, 4))))
add("item_moon_pendant", """
.g........g.
.g........g.
..g......g..
...gg..gg...
.....gg.....
....wwww....
...wwwW.....
..wwwW...x..
..wwW...xEx.
..wwW....x..
..wwwW...w..
...wwwwwwW..
....WWWW....
""", ITEM + "g:iron=3 w:white=4 W:white=2 E:ice=3 ")

SECTION[0] = "materials"
add("mat_moon_fang", """
.........w..
........ww..
.......wwW..
......wwwW..
.....wwewW..
....wwewW...
...wwewwW...
..wwewwW....
.jwwwwW.....
.jjwwW......
..jjW.......
.x......x...
""", ITEM + "w:white W:white=1 e:ice=3 j:dark=2 ")
add("mat_bear_claw", """
...kk...kk..
..kkw..kkw..
.kkw..kkw.k.
.kk..kkw.kkw
.kk..kk.kkw.
VkkVVkkVkk..
VVVVVVVVVV..
VVVvVVVvVV..
.VVVVVVVV...
..rVVVVr....
...rrrr.....
""", ITEM + "V:earth+1 v:earth=4 k:dark=2 w:dark=4 r:red=2 ")
add("mat_troll_heartstone", """
...SSS.SSS..
..SSSSSSSSS.
.SSzSSSSeSSS
.SzSSSSeESSS
.SSSSSeESSmS
.SSSeEESSmmS
..SSSeESSSm.
...SSSeESS..
....SSSeS...
.....SSS....
......S.....
""", ITEM + "S:stone+1 z:stone=4 e:ember=3 E:ember=4 m:green=2 ")
add("mat_gold_nugget", """
....yyy.....
...yxyygg...
..yxyygggg..
.yyyggggGgg.
.yyggGGggggG
yygggGhggGGG
yggggggggGGh
.ggGGgggGGh.
..gGGGGGhh..
....hhhh....
""", ITEM + "y:gold=4 h:gold=1 ")

SECTION[0] = "items"
add("item_horned_helm", """
q..........q
qq........qq
qqq.iiii.qqq
.qQiiiiiiQq.
..iiiiiiii..
.iiiiiiiiii.
.iggggggggi.
.iIkkIIkkIi.
.iIkkIIkkIi.
.iiIIIIIIii.
..ii.II.ii..
..ii.II.ii..
""", ITEM + "q:dark=3 Q:dark=1 k:#17131f ")
add("item_hellforged_axe", """
....kk...kk.
...kKKk.ww..
..kKFKKwwk..
..kKeFKwKKk.
..kKKeFKFKk.
...kKwwKeKk.
....wwKKKk..
...ww..kk...
..hh........
.hh.........
hh..........
""", ITEM + "k:dark=1 K:dark w:dark=3 h:red=1 F:flame=4 e:flame=2 ")
add("item_feather_cloak", """
....VVVV....
...VVkkVV...
...VkkkkV...
..gVVkkVVg..
..VVvVVvVV..
.VVVvVVvVVV.
.VvVVVVVVvV.
.VVvVVVVvVV.
VVVVvVVvVVVV
VvVVVVVVVVvV
VVvVVVVVVvVV
.VV.VVVV.VV.
.V...VV...V.
""", ITEM + "V:white v:white=1 k:#241c24 ")
add("item_spirit_lantern", """
....gg......
...g..g.....
....gg......
...jjjj.....
..jiiiij....
..iaAAai....
..iAxxAi....
..iAxxAi..a.
..iaAAai....
..jiiiij.a..
...jjjj.....
....jj......
""", ITEM + "i:iron=2 j:iron=1 a:element=2 A:element=3 x:element=4 ")
add("item_heartwood_staff", """
.......n.ww.
......nnwOOw
.......wOxOw
.......wwOOw
........www.
.......Wwv..
......Wwv.n.
.....Wwvnn..
....Wwv.....
...hhv......
..hhv.......
.Wwv........
.wv.........
""", ITEM + "n:green=3 O:flame=3 ")
add("item_heartwood_bow", """
wWWWw.........
z...WWn.......
.z....WWw.....
..z.....WnN...
...z.....Ww...
....z.....W...
.....z....Oh..
......z...hO..
.......z...WW.
........z..wWn
.........z..W.
..........z.W.
...........zW.
............w.
""", ITEM + "n:green=3 N:green=2 O:flame=3 ")
armor("item_golem_plate", SHIRT, "stone", all_of(lambda g: g.line(7, 4, 7, 12, "S").line(3, 6, 12, 6, "S").line(5, 10, 10, 10, "S"), lambda g: g.rect(7, 7, 2, 2, "B").dots("B", (4, 4), (11, 4), (6, 11), (9, 12)).dots("n", (3, 3), (12, 7), (2, 5))))
add("item_locksmiths_charm", """
.g........g.
..g......g..
...gg..gg...
.....gg.....
....yyyy....
...yRwwRy...
...yRttRG...
....yttG....
.....tt.....
.....yG.....
.....yGGG...
.....yG.....
.....yGG....
""", ITEM + "y:gold=4 g:iron=2 w:bone=4 R:red=0 t:pink=3 ")

# ================================================================ effects: short sequences <id>_0, <id>_1, ...
SECTION[0] = "effects"
FX = ("x:#ffffff~ X:#ffffff@0.6~ v:#ffffff@0.25~ " +
      "".join(f"{a}:{n}=4~ {b}:{n}=3@0.9~ {c}:{n}=2@0.75~ {d}:{n}=2@0.35~ " for n, (a, b, c, d) in {
          "flame": "FfgG", "blue": "WwuU", "purple": "PpqQ", "venom": "NnmM", "gold": "YyzZ", "element": "EedD", "soul": "SstT", "ember": "AabB"}.items()) +
      "0:#32184e~ k:#0e0a16~ K:#0e0a16@0.5~ 1:earth=1~ 2:earth=3~ 3:earth=4~ 4:tan=3@0.5~ 5:tan=2@0.25~ 6:bone=4~ 7:bone=2~ 8:iron=4~ 9:iron=2~ r:red=3~ R:red=2@0.7~ "
      "i:#c8ffe0~ I:#c8ffe0@0.6~ j:#c8ffe0@0.3~ l:#fff2b0~ L:#fff2b0@0.6~ J:#fff2b0@0.28~ o:#17131f~ ")


def fx(id, frames, outline=None, legend=FX):
    for i, g in enumerate(frames): add(f"{id}_{i}", g, legend, outline=outline)


def star(g, x, y, r, c, c2=None):
    """A sparkle with four points."""
    for i in range(1, r + 1): g.dots(c2 if c2 and i == r else c, (x + i, y), (x - i, y), (x, y + i), (x, y - i))
    return g.px(x, y, "x")


def rays(g, cx, cy, r0, r1, n, c, turn=0.0, ry=1.0):
    for i in range(n):
        a = math.tau * (i + turn) / n
        g.line(round(cx + r0 * math.cos(a)), round(cy + r0 * ry * math.sin(a)), round(cx + r1 * math.cos(a)), round(cy + r1 * ry * math.sin(a)), c)
    return g


# ---- things that fly, all to the right; the middle of the picture is the middle of the projectile
fx("fx_arrow", [
    G(16).rows(0, 5, "................\n.8.8............\n..8.8.......8...\n..wwwwwwwwwww88.\n..8.8.......9...\n.8.8............"),
    G(16).rows(0, 5, "................\n..8.8...........\nvv.8.8......8...\nvvvwwwwwwwwww88.\nvv.8.8......9...\n..8.8..........."),
], legend=FX.replace("w:blue=3@0.9~", "w:wood=3~"))


def bolt(id, head, tail, spark, n=3):
    """A glowing ball with a flickering tail. head: outer, middle and inner character."""
    out = []
    for f in range(n):
        g = G(16)
        for i in range(9):
            y = 7.5 + math.sin(i * 1.1 + f * 2.1) * (1.4 - i * .06)
            r = 2.7 - i * .28
            g.ell(9 - i, y, r, r, tail[0] if i < 4 else tail[1])
        g.ell(10.5, 7.5, 4.2, 3.2, head[0]).dots(head[0], (15, 7), (15, 8)).ell(11, 7.5, 3, 2.1, head[1]).ell(11.5, 7.5, 1.8, 0.9, head[2])
        for i in range(3): g.px(1 + (i * 5 + f * 3) % 9, 3 + (i * 7 + f * 4) % 9, spark)
        out.append(g)
    fx(id, out)


bolt("fx_fire", "gfF", "gG", "f")
bolt("fx_poison", "mnN", "mM", "n")
bolt("fx_dark", "P0p", "pq", "P")
fx("fx_water", [
    G(16).rows(0, 3, "................\n.......uuwww....\n...U.uuwwwwWWw..\n.U..uwwwwwwWxWw.\n...uuwwwwwwwWWw.\n.U..uuwwwwwwwww.\n..U...uuwwwwww..\n........uuww....\n.....U.........."),
    G(16).rows(0, 3, "................\n....U..uuwww....\n.....uuwwwwWWw..\nU..uuwwwwwwWxWw.\n.U..uuwwwwwwWWw.\n...uuwwwwwwwwww.\n.U....uuwwwwww..\n...U....uuww....\n................"),
])
fx("fx_earth", [
    G(16).rows(0, 3, ".......22.......\n.4...22332......\n....2233332.....\n.5.1223333322...\n4..1222333222...\n..5.112222221...\n.4...1112211....\n.......111......"),
    G(16).rows(0, 3, "......2222......\n5...22333322....\n.4.1223333322...\n..5122233332....\n4..112222332....\n.5..11122221....\n..4...11111.....\n................"),
])
fx("fx_wind", [
    G(16).rows(0, 2, "......jII.......\n........IIi.....\n.jj.......Iii...\n....jj.....Iii..\n............iix.\njjj..jjIIIIIiix.\n............iix.\n....jj.....Iii..\n.jj.......Iii...\n........IIi.....\n......jII......."),
    G(16).rows(0, 2, ".......jI.......\n.........Ii.....\n...jj.....Iii...\n.jj........Iii..\n....jj......iix.\n.jj..jIIIIIIiix.\n....jj......iix.\n.jj........Iii..\n...jj.....Iii...\n.........Ii.....\n.......jI......."),
])
fx("fx_light", [
    G(16).rows(0, 3, "...........L....\n....J......l....\n..........LlL...\n.J..JJLLLllxllL.\nJJLLLlllxxxxxxxl\n.J..JJLLLllxllL.\n..........LlL...\n....J......l....\n...........L...."),
    G(16).rows(0, 3, "................\n..J........L....\n...........l....\n...JJJLLLllxlL..\n.JJLLllllxxxxxl.\n...JJJLLLllxlL..\n...........l....\n..J........L....\n................"),
])

# ---- blows
out = []
for f, (r0, r1, n) in enumerate(((0, 4, 4), (2, 8, 8), (5, 9, 8), (8, 9, 8))):
    g = G(20)
    rays(g, 9.5, 9.5, r0, r1, n, "Aaab"[f], .5 if f == 0 else .25)
    if f < 2: g.ell(9.5, 9.5, 3.4 - f, 3.4 - f, "A").ell(9.5, 9.5, 2.2 - f * .6, 2.2 - f * .6, "x")
    if f == 1: rays(g, 9.5, 9.5, 3, 6, 4, "x", .5)
    out.append(g)
fx("fx_hit", out)

out = []
for f in range(5):
    g = G(24)
    r = (3, 6, 8.6, 10.4, 11.3)[f]
    if f < 3: g.ell(11.5, 11.5, r, r, "D" if f == 2 else "d").ell(11.5, 11.5, r * .72, r * .72, "ed."[f]).ell(11.5, 11.5, r * .42, r * .42, "xE."[f])
    arc(g, 11.5, 11.5, r, r, "EEedD"[f], every=1 if f < 3 else 2)
    if f: rays(g, 11.5, 11.5, r * .55, r, 8, "xEed"[f - 1], f * .2)
    for i in range(6):
        a = math.tau * i / 6 + .3
        d = r + 1
        g.px(round(11.5 + d * math.cos(a)), round(11.5 + d * math.sin(a)), "EEEed"[f])
    out.append(g)
fx("fx_burst", out)

# ---- good and bad magic on a creature
HEALING = FX.replace("N:venom=4~ n:venom=3@0.9~ m:venom=2@0.75~ M:venom=2@0.35~", "N:#d8ffe4~ n:#66e08c@0.95~ m:#40b070@0.7~ M:#40b070@0.35~")
out = []
for f in range(5):
    g = G(24)
    arc(g, 11.5, 20, 9 - f * .6, 2.8, "mnnmM"[f]); arc(g, 11.5, 20, 6, 1.8, "Mmm.M"[f])
    c, bright = "nnnmM"[f], "NNNnm"[f]
    for x, y, big in ((5, 19, 0), (11, 20, 1), (18, 17, 0), (8, 23, 0), (15, 24, 0)):       # plus signs rise and fade
        y -= f * 3 + x % 3
        if big: g.rect(x - 2, y, 6, 2, c).rect(x, y - 2, 2, 6, c).rect(x, y, 2, 2, bright)
        elif (x + f) % 3 < 2: g.dots(c, (x, y - 1), (x, y + 1), (x - 1, y), (x + 1, y)).px(x, y, bright)
    out.append(g)
fx("fx_heal", out, legend=HEALING)

out = []
for f in range(6):
    g = G(24, 32)
    top = (24, 14, 5, 1, 1, 6)[f]
    w = (8, 7, 6, 5, 3, 1.4)[f]
    g.poly([(11.5 - w, 29), (11.5 - w, top), (11.5 + w, top), (11.5 + w, 29)], "Z").poly([(11.5 - w * .55, 29), (11.5 - w * .55, top - 1), (11.5 + w * .55, top - 1), (11.5 + w * .55, 29)], "Zyyyz."[f])
    arc(g, 11.5, 29, 8 + f * .6, 2.2, "YYYyzZ"[f])
    if 0 < f < 5:                                           # two arrowheads rise through the light
        for k in (0, 6): g.path("x" if f < 4 else "Y", (6, 27 - f * 5 + k), (11, 22 - f * 5 + k), (12, 22 - f * 5 + k), (17, 27 - f * 5 + k)).path("Y", (6, 28 - f * 5 + k), (11, 23 - f * 5 + k), (12, 23 - f * 5 + k), (17, 28 - f * 5 + k))
    for i in range(5): star(g, (3, 20, 6, 18, 11)[i], (24, 20, 14, 9, 4)[i] - f * 2, 1, "yYYyzZ"[f])
    out.append(g)
fx("fx_levelup", out)

out = []
for f in range(6):                                          # light gathers, bursts, and leaves a new shape behind
    g = G(32)
    c = 15.5
    if f < 2:
        r = 7 + f * 2
        rays(g, c, c, 15 - f * 3, 11 - f * 3, 12, "eE"[f], f * .4); g.ell(c, c, r * .8, r, "D").ell(c, c, r * .6, r * .8, "e").ell(c, c, r * .35, r * .55, "x")
    elif f == 2: rays(g, c, c, 6, 15.4, 16, "E").ell(c, c, 12, 12, "d").ell(c, c, 10, 10, "E").ell(c, c, 8, 8, "x"); rays(g, c, c, 6, 15.4, 8, "x", .5)
    elif f == 3: g.ell(c, c, 15, 15, "D").ell(c, c, 11, 11, "."); arc(g, c, c, 14, 14, "E", thick=2); rays(g, c, c, 4, 13, 12, "e", .3); g.ell(c, c, 6, 6, "d").ell(c, c, 4.4, 4.4, "x")
    else: arc(g, c, c, 15, 15, "eD"[f - 4], every=f - 2); rays(g, c, c, 9 + f - 4, 13, 12, "eD"[f - 4], .5); g.ell(c, c, 3, 3, "dD"[f - 4])
    for i in range(6):
        a = math.tau * i / 6 + f * .35
        d = (13, 10, 13, 12, 10, 12)[f]
        star(g, round(c + d * math.cos(a)), round(c + d * math.sin(a)), 1 if f > 3 else 2, "E", "e")
    out.append(g)
fx("fx_evolve", out)

out = []
for f in range(6):                                          # a small soul leaves
    g = G(16, 24)
    y = 16 - f * 2.4
    x = 7.5 + math.sin(f * 1.3) * 1.6
    a, b, c = ("Sst", "Sst", "Sst", "sst", "stT", "tTT")[f]
    g.ell(x, y, 3, 3.2, b).ell(x - .4, y - .6, 1.9, 1.9, a)
    for i in range(5): g.ell(x + math.sin(i * .9 + f * 1.2) * 1.2, y + 2 + i * 1.3, 2 - i * .38, 1.2, c)
    if f < 5: g.dots("k", (round(x - 1), round(y)), (round(x + 1), round(y)), (round(x - 1), round(y - 1)), (round(x + 1), round(y - 1)))
    if f < 3: arc(g, 7.5, 21, 3 + f * 1.6, 1 + f * .3, "stT"[f])
    out.append(g)
fx("fx_death", out)

HAND = "6.6.6..\n6.6.6.6\n6.6.6.6\n6666666\n.66666.\n..667..\n..667..\n..667..\n..667..\n..667..\n..667.."
out = []
for f in range(6):                                          # light, a crack, and a hand of bone
    g = G(24)
    up = (0, 2, 5, 8, 10, 11)[f]
    if f: g.poly([(11.5 - 3 - f, 19), (11.5 - 1 - f, 19 - up * 1.5 - 3), (11.5 + 1 + f, 19 - up * 1.5 - 3), (11.5 + 3 + f, 19)], "T").poly([(9 - f * .4, 19), (10, 19 - up * 1.3), (13, 19 - up * 1.3), (14 + f * .4, 19)], "t")
    g.ell(11.5, 19.5, 3 + f, 1.6 + f * .2, "1").ell(11.5, 19.5, 2 + f * .9, 1 + f * .15, "k")
    if f > 1: g.rows(8, 19 - up, "\n".join(HAND.split("\n")[:up]))
    for i in range(6): g.dots("2" if i % 2 else "3", (round(11.5 + (4.4 + f * .8 + i % 3) * (-1 if i < 3 else 1)), 20 + i % 3 - (3 if f in (2, 3) and i % 2 else 0)))
    g.path("k", (6, 21), (4 - f // 2, 22 + f // 4)).path("k", (17, 20), (19 + f // 2, 22)).dots("s", (6 + f, 17 - f * 2), (17 - f, 15 - f), (9, 13 - f))
    out.append(g)
fx("fx_rise", out)

out = []
for f in range(4):                                          # strikes the lower end of the picture
    g = G(16, 48)
    r = np.random.default_rng(20 + f % 3)
    pts, x = [(8, 0)], 8
    for y in range(6, 44, 6):
        x = int(r.integers(2, 6) if x > 7 else r.integers(10, 14))
        pts.append((x, y + int(r.integers(-2, 3))))
    pts.append((7, 45))
    if f < 3:
        for dx in (-1, 2): g.path("L" if f < 2 else "J", *[(a + dx, b) for a, b in pts])
        g.path("x" if f < 2 else "l", *pts).path("x" if f < 2 else "L", *[(a + 1, b) for a, b in pts])
        a, b = pts[3]
        g.path("l" if f < 2 else "L", (a, b), (a + (4 if a < 8 else -4), b + 4), (a + (3 if a < 8 else -3), b + 8))
    else: g.path("J", *pts)
    g.ell(7.5, 45, (4, 7, 6, 4)[f], (1.6, 2.6, 2, 1)[f], "LLJJ"[f])
    if f < 3: g.ell(7.5, 45, 3, 1.2, "xxl"[f])
    if f in (1, 2): g.dots("l", (1, 41), (14, 40), (3, 38), (12, 43), (0, 44))
    out.append(g)
fx("fx_lightning", out)

out = []
for f in range(5):
    g = G(24)
    h = (8, 16, 21, 21, 21)[f]
    for x, w in ((3, .8), (8, 1.2), (13, 1.3), (18, .9)): g.poly([(x - w + 2, 0), (x + w + 2, 0), (x + w, h), (x - w, h)], "JJLJJ"[f])
    if f: arc(g, 11.5, 5, 5.4, 1.9, "LllLJ"[f]); arc(g, 11.5, 20.5, 5 + f, 1.6 + f * .2, "LllLJ"[f])
    for i, (x, y) in enumerate(((5, 4), (17, 7), (11, 11), (7, 16), (16, 15))):
        if (i + f) % 2 == 0: star(g, x, y + f, 1 if f in (0, 4) else 2, "l", "L")
        else: g.px(x, y + f, "L")
    out.append(g)
fx("fx_bless", out)

out = []
for f in range(5):
    g = G(24)
    for k in range(3):
        a = f * .32 + k * 2 / 3
        arc(g, 11.5, 13 + k, 10 - f * .7, 5.6 - f * .4, "qpppQ"[f], a, a + .42, 2)
    c, d = "QpPPq"[f], "QqppQ"[f]
    if f: g.rows(7, 5 - f // 2, ".ccccccc.\nccccccccc\nckkcccKKc\nckkcccKKc\ncccckcccc\n.ccckccc.\n..dkdkd..\n..d.d.d..".replace("K", "k").replace("c", c).replace("d", d))
    for i in range(5): g.px((3, 8, 13, 18, 21)[i], (20, 22, 21, 22, 18)[i] - (f * 3 + i) % 7, "P" if i % 2 else "p")
    out.append(g)
fx("fx_curse", out)

out = []
for f in range(6):                                          # drawn on the ground first, then it lights up
    g = G(32)
    grow = min(1, (f + 1) / 3)
    c1, c2 = "deEEed"[f], "DdeedD"[f]
    if f in (3, 4): g.ell(15.5, 19, 13, 7.4, "D").poly([(5, 19), (7, 3 if f == 3 else 7), (24, 3 if f == 3 else 7), (26, 19)], "D")
    arc(g, 15.5, 19, 15, 9, c1, -.5, -.5 + 2 * grow); arc(g, 15.5, 19, 12.4, 7.2, c2, .5, .5 - 2 * grow)
    if f:
        p = [(15.5 + 12.4 * math.cos(math.tau * i / 6 + .52), 19 + 7.2 * math.sin(math.tau * i / 6 + .52)) for i in range(6)]
        q = [(round(a), round(b)) for a, b in p]
        g.path(c2, q[0], q[2], q[4], q[0])
        if f > 1: g.path(c2, q[1], q[3], q[5], q[1])
    if f > 1:
        for i in range(8): g.px(round(15.5 + 13.7 * math.cos(math.tau * i / 8)), round(19 + 8.1 * math.sin(math.tau * i / 8)), "E" if f < 5 else "d")
        g.ell(15.5, 19, 2.6, 1.6, c1)
    if f in (3, 4):
        g.ell(15.5, 19, 1.6, 1, "x")
        for x, y in ((8, 14), (12, 9), (19, 11), (23, 15), (16, 5)): g.px(x, y - (f - 3) * 3, "E").px(x, y + 1 - (f - 3) * 3, "e")
    out.append(g)
fx("fx_summon", out)

CRACKS = (((15, 16), (11, 14), (8, 16), (4, 13), (1, 14)), ((16, 16), (19, 13), (23, 14), (27, 10), (30, 11)), ((15, 17), (13, 21), (15, 24), (12, 28), (13, 30)),
          ((17, 17), (21, 20), (24, 19), (28, 23), (31, 22)), ((15, 15), (14, 11), (17, 8), (15, 3)), ((8, 16), (6, 20), (2, 21)), ((23, 14), (25, 17), (29, 17)))
out = []
for f in range(5):
    g = G(32)
    n = (2, 3, 5, 5, 5)[f]
    for p in CRACKS[:5 if f < 1 else 7]:
        g.path("K" if f == 4 else "2", *[(x, y + 1) for x, y in p[:n]]).path("K" if f == 4 else "k", *p[:n])
        if f in (1, 2): g.path("k", *[(x + 1, y) for x, y in p[:min(n, 3)]])
    if f in (1, 2, 3, 4):
        for i in range(8):
            a = math.tau * i / 8 + .3
            d = 5 + f * 2.2
            g.ell(15.5 + d * math.cos(a), 16 + d * .7 * math.sin(a) - f, 1.4 + f * .5, 1.1 + f * .35, "4" if f < 3 else "5")
    if f in (1, 2, 3):
        for i in range(7):
            x, y = 6 + i * 3.4, 14 + (i * 5) % 7 - (0, 4, 7, 3)[f] - i % 2 * 2
            g.dots("2", (x, y), (x + 1, y)).px(x, y - 1, "3").px(x + 1, y + 1, "1")
    out.append(g)
fx("fx_quake", out)

# ---- small signs above the head
fx("fx_star", [G(12).rows(0, 0, a) for a in (
    "............\n.....xx.....\n.....YY.....\n....YYYY....\n.yYYYxxYYYy.\n..yYYxxYYy..\n...yYYYYy...\n...YYyyYY...\n..YYy..yYY..\n..y......y..",
    "......v.....\n.....xx.....\n....xYYx....\n....YYYY....\n.xYYYxxYYYx.\n..YYxxxxYY..\n...YYxxYY...\n...YYYYYY...\n..YYY..YYY..\n.vy......yv.",
    ".....XX.....\n.....xx.....\n.X..xYYx..X.\n....YYYY....\nXxYYYxxYYYxX\n..YYxxxxYY..\n...YYxxYY...\nX..YYYYYY..X\n..YYY..YYY..\n..x......x..",
    "............\n.....xx.....\n.....YY.....\n....YYYY....\n.yYYYYYYYYy.\n..yYYxxYYy..\n...yYYYYy...\n...YYyyYY...\n..YYy..yYY..\n..y......y..")], outline=LINE, legend=FX.replace("@0.9~", "").replace("=4~", "=4").replace("x:#ffffff~", "x:#ffffff"))

SIGN = ("g:gold=3 G:gold=2 h:gold=1 y:gold=4 x:#ffffff X:#ffffff@0.7~ E:element=4 e:element=3 d:element=1 s:iron=3 S:iron=2 c:iron=1 a:iron=4 ")
out = []
for f in range(4):                                          # guardian of the core: a high golden crown with a core crystal
    g = G(16).rows(1, 1, "......EE......\n.....EEee.....\ng....Eeed....g\ngg...eeed...gg\nggg..gedg..ggg\ngygg.gggg.ggGg\ngyggggggggggGg\n.gEggyEegGgeG.\n.gggggggggGGG.\n.hhhhhhhhhhhh.")
    if f: star(g, *[(3, 5), (8, 3), (13, 6)][f - 1], 1 if f != 2 else 2, "x", "X")
    out.append(g)
fx("fx_crown_guardian", out, outline=LINE, legend=SIGN)
out = []
for f in range(4):                                          # keeper of a floor: a plain silver circlet
    g = G(12).rows(1, 2, "....ss....\ns...ee...s\nss.aees.Ss\nsassssssSS\n.sasesSSS.\n.cccccccc.")
    if f: star(g, *[(2, 4), (6, 3), (10, 5)][f - 1], 1, "x")
    out.append(g)
fx("fx_crown_keeper", out, outline=LINE, legend=SIGN)

# ---- effects for tamers and summoners
SECTION[0] = "effects"
HEARTS = ".cc.cc.\ncoccccc\nccccccc\n.ccccc.\n..ccc..\n...c..."
out = []
for f in range(5):
    g = G(24)
    c = ("e", "E", "E", "e", "d")[f]
    arc(g, 11.5, 20, 9.5, 2.9, c); arc(g, 11.5, 20, 6.6, 1.9, "dedDD"[f])
    if f: g.path(c, (11, 18), (8, 21)).path(c, (12, 18), (15, 21)).path(c, (8, 19), (15, 19))
    h = (0, 1, 1, 1, 0)[f]
    for i, (x, y) in enumerate(((2, 15), (15, 13), (8, 11))):
        yy = y - f * 2 - i % 2
        if f in (1, 2, 3) and i == 2: g.rows(x, yy, HEARTS.replace("c", "r" if f < 3 else "R").replace("o", "x"))
        elif f < 4 or i < 2: g.rows(x, yy, ".r.r.\nrxrrr\n.rrr.\n..r..".replace("r", "r" if f < 3 else "R") if f else ".r.\nrrr\n.r.")
    out.append(g)
fx("fx_tame", out, legend=FX.replace("r:red=3~ R:red=2@0.7~", "r:#f0607c~ R:#f0607c@0.55~"))

out = []
for f in range(4):                                          # a piece of a thread of light: put several in a row
    g = G(16)
    for x in range(16):
        y = 7.5 + 1.8 * math.sin((x / 16 + f / 4) * math.tau)
        k = (x + f * 4) % 16
        if x % 4 == 0: g.ell(x, y, 1, 1, "e").px(round(x), round(y), "x" if k in (0, 4) else "E")
        elif x % 2 == 0: g.px(x, round(y), "d")
    out.append(g)
fx("fx_bond", out)

out = []
for f in range(6):                                          # opens, stands, closes
    g = G(32)
    w, h = ((.8, 6), (2.4, 11), (5, 14.4), (5.8, 15), (3.4, 14), (1, 9))[f]
    jag = np.random.default_rng(3).uniform(-1, 1, 40)
    for y in range(int(16 - h), int(16 + h) + 1):
        k = 1 - ((y - 16) / h) ** 2
        half = w * max(0, k) ** .8 + jag[y] * .7 * (w > 1)
        x = 15.5 + 1.6 * math.sin(y * .7 + 1)
        for i in range(round(x - half - 2), round(x + half + 3)):
            d = abs(i - x) - half
            g.px(i, y, "k" if d < -1.6 else "0" if d < -.6 else "x" if d < .3 and f < 5 else "E" if d < 1 else "e" if d < 1.8 else "D")
    if f in (2, 3): g.dots("P", (14, 10), (17, 14), (15, 19), (16, 23), (14, 16)).dots("x", (16, 12), (15, 21), (17, 18)).path("p", (13, 13), (16, 16), (14, 19))
    for i in range(7):
        a = i / 7 * math.tau + f * .5
        d = (8, 10, 13, 11, 8, 5)[f]
        g.px(round(15.5 + d * math.cos(a)), round(16 + d * 1.1 * math.sin(a)), "E" if i % 2 else "e").px(round(15.5 + (d + 1.4) * math.cos(a)), round(16 + (d + 1.4) * 1.1 * math.sin(a)), "D")
    out.append(g)
fx("fx_rift", out)

out = []
for f in range(5):                                          # light that falls from high above and spreads on the ground
    g = G(24, 48)
    low = (16, 34, 43, 43, 43)[f]
    w = (2, 3.4, 5, 5.4, 4)[f]
    for r_, ch in ((1.0, "J"), (.62, "JLLLJ"[f]), (.3, "LlllJ"[f])): g.poly([(11.5 - w * r_ * .5, 0), (11.5 + w * r_ * .5, 0), (11.5 + w * r_ * 1.5, low), (11.5 - w * r_ * 1.5, low)], ch)
    if f > 1: arc(g, 11.5, 43, 6 + f, 2 + f * .3, "LLllL"[f]); arc(g, 11.5, 43, 3 + f, 1 + f * .2, "l" if f < 4 else "L")
    for i, (x, y) in enumerate(((5, 4), (17, 10), (10, 17), (15, 24), (7, 30), (18, 36), (12, 39))):
        yy = (y + f * 5) % 44
        if yy < low: star(g, x, yy, 1 + (i + f) % 2, "l", "L")
    for i in range(4):                                      # small feathers
        yy = i * 11 + f * 4 - 3
        if 0 <= yy < low: g.dots("x", (3 + i * 5, yy), (4 + i * 5, yy + 1)).px(4 + i * 5, yy, "X")
    out.append(g)
fx("fx_grace", out)

# ---- words that travel, and a price that is paid
SECTION[0] = "effects"
out = []
for f in range(4):
    g = G(24)
    for i, (x, y) in enumerate(((4, 16), (12, 12), (17, 6))):
        k = (f + i * 2) % 4
        c = "vXxX"[k]
        y -= k
        g.rows(x - 3, y - 1, [".v.v.v.", ".xxxxx.\nxxxxxxx\nx9x9x9x\nxxxxxxx\n.xxxxx.\n.xx....\n.x.....", ".xxxxx.\nxxxxxxx\nx9x9x9x\nxxxxxxx\n.xxxxx.\n.xx....\n.x.....", ".XXXXX.\nXXXXXXX\nX.X.X.X\nXXXXXXX\n.XXXXX.\n.X....."][k].replace("x", c if k else "x"))
    g.path("v", (2, 21 - f), (5, 19 - f)).dots("v", (20, 14 - f), (8, 8 - f), (22, 3 + f % 2))
    out.append(g)
fx("fx_rumour", out)

out = []
for f in range(4):                                          # coins and a loaf fall into an open palm
    g = G(24)
    for i, (x, y0) in enumerate(((8, 0), (13, -5), (16, 1))):
        y = y0 + f * 4 + i
        if y < 13:
            if i == 1: g.ell(x - 2, y, 2.6, 1.7, "4").path("c", (x - 3, y - 1), (x - 2, y)).path("c", (x - 1, y - 1), (x, y))
            else: g.ell(x, y, 1.7, 1.9 if (f + i) % 2 else 1.2, "y").px(x, round(y), "Y")
    g.rows(3, 10, """
.....66.66.66.....
.....66.66.66.66..
.....66.66.66.66..
.....67.67.67.66..
66...66.66.66.67..
.66..6666666666...
.666.6666666666...
..6666677777666...
...666777777766...
....6667777666....
.....66666666.....
......666666......
""")
    if f > 0: g.ell(9, 18, 1.8, 1.4, "y").px(9, 17, "Y")
    if f > 1: g.ell(14, 19, 1.8, 1.4, "y").px(14, 18, "Y")
    if f == 3: g.ell(11.5, 15.6, 2.9, 1.8, "4").dots("c", (11, 15), (13, 15)); star(g, 4, 8, 1, "Y"); star(g, 20, 9, 1, "Y")
    out.append(g)
fx("fx_toll", out, outline="#33272a", legend=FX.replace("y:gold=3@0.9~", "y:gold=3").replace("Y:gold=4~", "Y:gold=4").replace("4:tan=3@0.5~", "4:tan=3") + "6:stone=4 7:stone=3 c:wood=2 ")

# ================================================================ floor decoration
SECTION[0] = "props"
PROP = ("s:stone S:stone=1 z:stone=4 b:bone=3 B:bone=2 k:#17131f E:element=4 e:element=2 G:element=3 g:element=3@0.1~ m:tan=4 M:tan=2 w:white=2@0.6~ "
        "f:flame=4~ F:flame=3~ h:flame=2~ H:flame=1@0.6~ x:#141018~ p:blue=1@0.65~ P:blue=2@0.7~ q:blue=4@0.9~ r:wood=2 R:wood=1 t:wood=3 c:#262027~ C:#6a6070~ ")


def prop(id, a, b, outline=LINE):
    for i, art in enumerate((a, b)): add(f"prop_{id}_{i}", art if isinstance(art, G) else G(16).rows(0, 0, art), PROP, outline=outline)


a, b = G(16), G(16)
a.ell(6, 8, 6, 5, "g").rows(1, 3, "..GGGG...\n.GEGGEG..\nGGGGGGGG.\n...mm....\n...mm..G.\n...mM.GEG\n...mM.GGG\n.......m.\n.......M.")
b.ell(9, 8, 6, 5.6, "g").rows(4, 1, "....GGG...\n...GEGGG..\n..GGGGEGG.\n.....m....\n.GG..m....\nGEGG.mM.G.\n..m..mM.GG\n..m..mM.m.\n..M.....m.")
prop("mushroom", a, b)
a, b = G(16), G(16)
for grid, cs in ((a, ((5, 12, 6, 1.5, -1.6), (9.4, 12, 9, 1.8, 1), (12.6, 13, 4, 1.2, 1.4))), (b, ((4, 11, 4, 1.2, -1), (8, 13, 7, 1.7, -.6), (11, 12, 5, 1.4, 1.8)))):
    for x, y, h, w, l in cs: crystal(grid, x, y, h, w, l, "G", "e", "E")
prop("crystal", a, b)
prop("bones", """
................
................
..bb............
.bbbb....b...b..
..bkb.....bbb...
...........B....
................
....b...........
....bb....bbb...
.....bbb.bbbbb..
......bBbbkbkb..
.....bb..bbkbb..
.....b....bkb...
""", """
................
.......b.b.b....
......b.b.b.b...
......b.b.b.b...
......BbBbBbB...
................
..b.............
..bb............
...bB.....bb....
....bb...bkbb...
.....b...bbb....
................
....b.bb........
....bb..........
""")
prop("stalagmite", """
................
......z.........
......s.........
.....zs.........
.....zss........
.....zsS........
....zssS..z.....
....zssS..s.....
....zssSS.zs....
...zssssS.zsS...
...zssssSzssS...
..zssssssSssSS..
..SSSSSSSSSSSS..
""", """
................
................
..........z.....
..........s.....
.........zsS....
...z.....zsS....
...s.....zss....
..zsS...zssS....
..zsS...zssSS...
..zssS.zssssS...
.zssSSszssssSS..
.SSSSSSSSSSSSS..
""")
prop("web", """
w..w....w......w
.w..w...w....ww.
..w..w..w..ww...
w..wwwwwwww.....
.ww.w.w.w..w...w
...www.w...wwww.
wwwwwwww..w.....
...w..w.www.....
...w.w..w..w....
..www...w...w...
.w.w....w.......
w..w............
""", """
...............w
..............ww
.............w.w
...........ww.ww
..........w..w.w
........ww..ww.w
......ww..ww.w.w
....ww...w..ww.w
..ww...ww..w.w.w
ww..www...w..w.w
..ww....ww..w..w
ww...www...w...w
""", outline=None)
prop("ember", """
................
...x............
...hx...........
....Fx......x...
....fFx....hx...
.H...fhx..hF....
......FfxFf.....
.......fFf...H..
......xFhx......
.....xhf.xhx....
....xF.....hx...
...xh..H....x...
...x............
""", """
................
............x...
...........hx...
..xx......xF....
...hFx...xfh....
....xfFxxFf.....
..H...hffh......
.......Ff...H...
......xFh.......
......xf........
.....xFh........
.....hx...H.....
.....x..........
""", outline=None)
prop("puddle", """
................
................
.....ppppp......
...ppPPPPPpp....
..pPPqqPPPPPp...
..pPqPPPPPPPPp..
.pPPPPPPPPqPPp..
.pPPPPPPPqqPPp..
..ppPPPPPPPPp...
....pppPPppp....
.......pp.......
..pp............
.pqPp...........
..pp............
""", """
................
..........ppp...
.........pPqPp..
..........ppp...
................
....pppp........
..ppPPPPpppp....
.pPqqPPPPPPPp...
.pPqPPPPPPPPPp..
.pPPPPPPPqqPPp..
..pPPPPPPPPpp...
...ppppPPpp.....
.......pp.......
""", outline=None)
prop("roots", """
r...............
tr......t.......
.tr....tr.......
..trr.tr........
...ttrR.........
....trr......r..
...tR.trr...tr..
..tr....ttrtr...
.tR......trr....
.r......tR.tr...
.......tr....tr.
.......r......r.
""", """
.......r........
.......tr.......
..r.....tr......
..tr....tR......
...tr..tr.......
....ttrr.....r..
.....trtr...tr..
....tR..ttrtr...
...tr.....tR....
..tR.......tr...
..r.........tr..
.............r..
""")
prop("rubble", """
................
................
..........zz....
.........zssS...
..zz.....sssS...
.zssS.....SS....
.sssS...........
..SS..zzz.......
.....zssss..z...
.....sssssS.sS..
.....ssssSS.....
..z...SSSS......
..sS.........z..
.............S..
""", """
................
...zz...........
..zsss......z...
..sssSS.....sS..
...SSS..........
................
.z......zzz.....
.sS....zssssS...
.......ssssssS..
.......sssssSS..
...zz...sSSSS...
..zssS..........
..ssSS.....zs...
...S.......SS...
""")
prop("rune", """
................
..CCCCCCCCCC....
..CccccccccccC..
..CccccGcccccC..
..CcccGcGccccC..
..CccGcccGcccC..
..CccGcEcGcccC..
..CcccGcGccccC..
..CccccGcccccC..
..CcccGGGccc....
..CccccGccc.....
..CccccGcccc.C..
...CCCC.CCCCCC..
""", """
................
...CCCCCCCCCCC..
..CcccccccccccC.
..CcGcccccccGcC.
...ccGcccccGccC.
....ccGGGGGcccC.
..CccccGcGccccC.
..CcccGcEcGcccC.
..CccccGcGccccC.
..CcccccGcccccC.
..CccGGGGGGGcc..
..Cccccccccc....
...CCCCCCCC..C..
""", outline=None)

# ---------------------------------------------------------------- helpers for pictures that are painted pixel by pixel
class P:
    """A picture with colours, for walls and other flat things."""

    def __init__(self, w, h, fill=None):
        self.w, self.h = w, h
        self.a = np.zeros((h, w, 4), float)
        if fill: self.rect(0, 0, w, h, fill)

    def rect(self, x, y, w, h, c, alpha=1.0):
        x0, y0, x1, y1 = max(0, x), max(0, y), min(self.w, x + w), min(self.h, y + h)
        if x1 <= x0 or y1 <= y0: return self
        part = self.a[y0:y1, x0:x1]
        old = part[..., 3:] / 255
        both = alpha + old * (1 - alpha)
        part[..., :3] = (np.array(rgb(c), float) * alpha + part[..., :3] * old * (1 - alpha)) / both
        part[..., 3:] = both * 255
        return self

    def px(self, x, y, c, alpha=1.0): return self.rect(x, y, 1, 1, c, alpha)
    def dots(self, c, *pts, alpha=1.0):
        for x, y in pts: self.px(x, y, c, alpha)
        return self

    def frame(self, i, c, alpha=1.0, w=1):
        """A line all around, i pixels inside the edge."""
        W, H = self.w - 2 * i, self.h - 2 * i
        return self.rect(i, i, W, w, c, alpha).rect(i, self.h - i - w, W, w, c, alpha).rect(i, i + w, w, H - 2 * w, c, alpha).rect(self.w - i - w, i + w, w, H - 2 * w, c, alpha)

    def bevel(self, i, light, dark, w=1):
        """Light from the top left: the upper and left line is light, the others dark."""
        W, H = self.w - 2 * i, self.h - 2 * i
        return self.rect(i, self.h - i - w, W, w, dark).rect(self.w - i - w, i, w, H, dark).rect(i, i, W - w, w, light).rect(i, i, w, H - w, light)

    def clear(self, *pts):
        for x, y in pts: self.a[y, x] = 0
        return self

    def corners(self, n=1):
        """Cuts the corners off."""
        for y in range(n):
            for x in range(n - y):
                for q, p in ((x, y), (self.w - 1 - x, y), (x, self.h - 1 - y), (self.w - 1 - x, self.h - 1 - y)): self.a[p, q] = 0
        return self

    def art(self, x, y, text, colors, flip=False, flop=False):
        rows = text.strip("\n").split("\n")
        if flop: rows = rows[::-1]
        for j, r in enumerate(rows):
            for i, ch in enumerate(r[::-1] if flip else r):
                if ch != "." and ch != " ": self.px(x + i, y + j, colors[ch])
        return self

    def four(self, text, colors, x=0, y=0):
        """The same ornament in all four corners, mirrored."""
        rows = [r for r in text.strip("\n").split("\n")]
        w, h = max(map(len, rows)), len(rows)
        rows = "\n".join(r.ljust(w, ".") for r in rows)
        for fx in (False, True):
            for fy in (False, True): self.art(self.w - w - x if fx else x, self.h - h - y if fy else y, rows, colors, fx, fy)
        return self

    def texture(self, x, y, w, h, arr):
        """Fills an area with a repeating picture that starts at the corner of the area."""
        for j in range(h):
            for i in range(w): self.a[y + j, x + i] = (*arr[j % arr.shape[0], i % arr.shape[1]][:3], 255)
        return self


def speckle(w, h, base, spread, seed, soft=1):
    """A calm, repeating surface."""
    r = np.random.default_rng(seed).normal(0, 1, (h, w))
    for _ in range(soft): r = (r * 2 + np.roll(r, 1, 0) + np.roll(r, -1, 0) + np.roll(r, 1, 1) + np.roll(r, -1, 1)) / 3.2
    r = np.round(r / r.std() * 1.1) / 1.1
    return np.clip(np.array(rgb(base), float)[None, None] + r[..., None] * spread, 0, 255)


def shift(c, k):
    """k above 0: towards white, below 0: towards black."""
    v = rgb(c)
    return "#%02x%02x%02x" % tuple(int(round(a + (255 - a) * k if k > 0 else a * (1 + k))) for a in v)


def over(dst, src, x, y, alpha=1.0):
    """Puts a picture with transparency onto another."""
    h, w = src.shape[:2]
    x0, y0, x1, y1 = max(0, x), max(0, y), min(dst.shape[1], x + w), min(dst.shape[0], y + h)
    if x1 <= x0 or y1 <= y0: return
    s, d = src[y0 - y:y1 - y, x0 - x:x1 - x].astype(float), dst[y0:y1, x0:x1]
    k = s[..., 3:] / 255 * alpha
    b = d[..., 3:] / 255
    both = k + b * (1 - k)
    d[..., :3] = (s[..., :3] * k + d[..., :3] * b * (1 - k)) / np.maximum(both, 1e-6)
    d[..., 3:] = both * 255

# ================================================================ biomes: the ground of every landscape, and what stands on it
SECTION[0] = "biomes"


def biome_moss(tone):
    """The three moss pictures in the colours of another landscape. tone: dark, middle, light, shadow."""
    leg = f"a:{tone[0]} b:{tone[1]} c:{tone[2]} d:{tone[3]} "
    return {c.split(":")[0]: c.split(":")[1] for c in leg.split()}


def biome_ground(id, floor, weights, detail, colors, wall, rock, moss, floor_fn=None):
    """floor: tones of the ground, detail: three lists of (x, y, art), wall and rock: the five colours of stones()."""
    for v in range(3):
        a = grain(200 + v + sum(map(ord, id)), floor, weights) if floor_fn is None else floor_fn(v)
        for x, y, art in detail[v]: put(a, x, y, art, colors)
        add_rgb(f"biome_{id}_floor_{v}", a, ground=True)
        add_rgb(f"biome_{id}_wall_{v}", stones(300 + v + sum(map(ord, id)), wall, 2), ground=True)
        add_rgb(f"biome_{id}_rock_{v}", stones(400 + v + sum(map(ord, id)), rock, 2), ground=True)
    names = {rgb(c): k for k, c in biome_moss(("#2f4c3a", "#3b5e40", "#54784a", "#243a30")).items()}
    new = biome_moss(moss)
    for i in (1, 2, 3):
        old = FILES[SPRITES[f"moss_{i}"]["layers"][0]["file"]].copy()
        for color, k in names.items():
            hit = (old[..., 0] == color[0]) & (old[..., 1] == color[1]) & (old[..., 2] == color[2])
            old[hit, :3] = rgb(new[k])
        add_rgb(f"biome_{id}_moss_{i}", old)


def slabs(v):
    """Paving: large slabs whose joints are the same in every variant, worn in different places."""
    r = np.random.default_rng(700 + v)
    a = np.zeros((N, N, 3))
    for row in range(2):
        for col in range(3):
            x0 = [[0, 6, 11], [0, 4, 10]][row][col]; x1 = [[6, 11, 16], [4, 10, 16]][row][col]
            a[row * 8:row * 8 + 8, x0:x1] = rgb(["#514b48", "#4b4644", "#554e4a", "#4e4846"][(row * 3 + col + v) % 4])
            a[row * 8, x0:x1] = rgb("#625b56"); a[row * 8 + 7, x0:x1] = rgb("#2f2b2c"); a[row * 8:row * 8 + 8, x1 - 1] = rgb("#36312f")
    for _ in range(9):
        y, x = r.integers(1, 15, 2)
        a[y, x] = np.clip(a[y, x] * r.choice([0.86, 1.12]), 0, 255)
    return a


def ripples(v):
    """Sand with the traces of a wind."""
    a = grain(720 + v, ["#80694a", "#866f4f", "#7a6346", "#8d7655"], [6, 5, 3, 1.4])
    for y in range(N):
        for x in range(N):
            k = (y + 1.6 * math.sin((x + v * 0) * 2 * math.pi / N)) % 5.334
            if k < 1: a[y, x] = rgb("#9b8360")
            elif k < 1.9: a[y, x] = rgb("#6b573e")
    return a


biome_ground("moss", ["#38402f", "#3c4533", "#343b2c", "#424b38"], [6, 5, 2, 1.2],
             [[(4, 4, "g.g/ggg/.d."), (10, 10, "g/d")], [(3, 9, "g.g/.g."), (11, 5, "gg/dd"), (6, 12, "f")], [(9, 9, "g.g/ggg/.d."), (4, 5, "f/g")]],
             {"g": "#5d7a48", "d": "#262d22", "f": "#d8cf9a"}, ["#29352b", "#3a4a3a", "#455644", "#4d604b", "#64785c"], ["#121914", "#161e18", "#18211a", "#1b241d", "#212b23"], ("#36602f", "#467a38", "#6b9e4c", "#294a2a"))
biome_ground("fungal", ["#3b3344", "#3f3748", "#372f40", "#463d50"], [6, 5, 2, 1.2],
             [[(4, 4, ".p./ppp/.s."), (11, 11, "p/s")], [(3, 9, "p/s"), (10, 4, ".p./ppp/.s.")], [(9, 9, "o.o/.s."), (4, 5, "p/s")]],
             {"p": "#8a5d86", "s": "#c9b79a", "o": "#6d5b7c"}, ["#2f2636", "#43384b", "#4d4157", "#554860", "#6d5d78"], ["#141019", "#19141f", "#1b1622", "#1e1926", "#241e2d"], ("#45406b", "#56508a", "#7d73b4", "#332f52"))
biome_ground("jungle", ["#2c3626", "#303b29", "#283222", "#37432e"], [6, 5, 2.5, 1.3],
             [[(3, 4, "l..l/.ll./..d."), (10, 10, "ll/.d")], [(9, 4, "l.l/.l."), (4, 10, "bb/dd")], [(5, 8, "l..l/.ll./..d."), (11, 3, "b/d")]],
             {"l": "#4f7d3a", "d": "#1c2418", "b": "#5a4530"}, ["#1f2a1b", "#2e3d26", "#37482d", "#3f5233", "#557043"], ["#0e130c", "#11180f", "#131b11", "#161f13", "#1b2617"], ("#275c2c", "#317536", "#4f9a45", "#1d4423"))
biome_ground("water", ["#2f3d45", "#33424a", "#2b3840", "#3a4a53"], [6, 5, 2, 1.2],
             [[(4, 4, "ww./..w"), (10, 10, "s/d")], [(3, 9, ".ww/w.."), (11, 4, "s/d")], [(9, 9, "ww"), (4, 5, "ss/dd")]],
             {"w": "#5f8797", "s": "#647680", "d": "#1f292f"}, ["#24333d", "#334754", "#3c5261", "#445c6c", "#5a7788"], ["#0f171d", "#131c23", "#151f27", "#18232b", "#1e2b35"], ("#2a5a5a", "#347070", "#4f9488", "#204444"))
biome_ground("crystal", ["#3a3650", "#3e3a56", "#36324a", "#464162"], [6, 5, 2, 1.2],
             [[(4, 4, "c./ec/.e"), (11, 11, "c/e")], [(3, 9, "c/e"), (10, 4, ".c/ce/e.")], [(9, 9, "c/e"), (5, 5, "c./ec")]],
             {"c": "#b9c9f2", "e": "#7480c0"}, ["#2b2744", "#403b66", "#4c4678", "#565088", "#7e78b8"], ["#12101f", "#171427", "#19162b", "#1c1930", "#232039"], ("#353d5a", "#404a6c", "#5a688f", "#2a304a"))
biome_ground("ruins", None, None, [[(3, 3, "d.d/.d.")], [(9, 11, "dd./..d")], [(5, 10, "m/m"), (12, 3, "m")]], {"d": "#2b2728", "m": "#4f6141"},
             ["#3d3532", "#554a45", "#61554f", "#6b5e57", "#887a70"], ["#171413", "#1c1817", "#1f1b19", "#221e1c", "#2a2522"], ("#46502f", "#566338", "#768450", "#353d25"), slabs)
biome_ground("sand", None, None, [[(11, 10, "s/d")], [(4, 5, "ss/dd")], [(10, 4, "b.b/.b.")]], {"s": "#a89272", "d": "#574630", "b": "#cbbd9a"},
             ["#5a452f", "#7b6142", "#8a6e4b", "#967a54", "#b3966c"], ["#1f1811", "#271f16", "#2b2218", "#2f261b", "#392e21"], ("#5a6236", "#6f7842", "#929a5b", "#454b2a"), ripples)
biome_ground("frost", ["#8397a6", "#8a9fae", "#7c909f", "#96aab8"], [6, 5, 2, 1.4],
             [[(3, 4, "w..../.ww../...ww"), (10, 11, "s/s")], [(9, 3, "..w/.w./w.."), (4, 11, "ss")], [(5, 9, "w.w/.w./w.w"), (12, 4, "s")]],
             {"w": "#cfe2ec", "s": "#66798a"}, ["#5b7286", "#7d97ab", "#8daabd", "#9bb8ca", "#d2e6f0"], ["#19232d", "#1f2b37", "#222f3c", "#263441", "#2f3f4e"], ("#5f8288", "#7ba0a2", "#a9c8c4", "#4b686e"))
biome_ground("ember", ["#33282a", "#382c2d", "#2e2426", "#403233"], [6, 5, 2.5, 1.2],
             [[(3, 4, "o..../.oo../...yo"), (11, 11, "o")], [(9, 9, ".o./oy./..o"), (4, 4, "d/d")], [(5, 8, "..o/.yo/o.."), (11, 4, "o/d")]],
             {"o": "#c2502a", "y": "#f2a23c", "d": "#1f1718"}, ["#241a1c", "#3c2b2c", "#483233", "#523939", "#78504a"], ["#120c0d", "#170f10", "#1a1112", "#1d1314", "#251819"], ("#5a3a26", "#70482c", "#9a6a3a", "#432b1e"))
biome_ground("bone", ["#4f4a48", "#54504d", "#494543", "#5d5855"], [6, 5, 2, 1.3],
             [[(4, 4, "bb./..b"), (10, 10, "b/d")], [(3, 9, ".b./bkb/.b."), (11, 4, "bb")], [(9, 9, "b..b/.bb."), (4, 5, "b")]],
             {"b": "#b9ad97", "d": "#2f2b2a", "k": "#3a3433"}, ["#38332f", "#5a534b", "#696157", "#756c61", "#9a907f"], ["#171513", "#1d1a18", "#201d1a", "#24201d", "#2c2824"], ("#4c4a3c", "#5e5c49", "#7d7a60", "#3a382e"))
biome_ground("silk", ["#3f3b42", "#434047", "#3a373e", "#4b474f"], [6, 5, 2, 1.2],
             [[(2, 3, "w...../.ww.../...www"), (11, 10, "w/.w")], [(8, 4, "...w/..w./ww.."), (4, 11, "ww")], [(4, 7, "w.w.w/.www./w.w.w")]],
             {"w": "#8d8a95"}, ["#35313a", "#4e4a56", "#5a5663", "#64606e", "#a5a2b0"], ["#151318", "#1a181e", "#1d1b21", "#201e25", "#28252d"], ("#48484c", "#5a5a5f", "#7c7c82", "#37373a"))
biome_ground("rot", ["#40392c", "#453e30", "#3a3428", "#4e4637"], [6, 5, 2.5, 1.3],
             [[(4, 4, ".g./ggd/.d."), (11, 11, "g")], [(3, 9, "g/d"), (10, 4, "gg./.gd")], [(9, 9, "r.r/.r."), (4, 5, "g/d")]],
             {"g": "#8a9438", "d": "#28231b", "r": "#7a4a44"}, ["#332a22", "#4d4032", "#594a39", "#645440", "#807050"], ["#15110d", "#1a1511", "#1d1813", "#201b15", "#28221a"], ("#56602a", "#6c7832", "#94a044", "#414820"))
biome_ground("storm", ["#434c55", "#48515b", "#3e464f", "#515b66"], [6, 5, 2, 1.2],
             [[(2, 5, "wwww../...www"), (11, 11, "s/d")], [(7, 9, "wwwww"), (4, 4, "s/d")], [(3, 10, "..wwww/ww...."), (11, 4, "ss/dd")]],
             {"w": "#67757f", "s": "#7f8d98", "d": "#2a3138"}, ["#363f48", "#505c68", "#5d6a77", "#687684", "#8a9aa8"], ["#151a1f", "#1a2026", "#1d242a", "#20282f", "#28313a"], ("#48645a", "#587a6c", "#7da08e", "#364c44"))
biome_ground("void", ["#191622", "#1c1926", "#16131e", "#221e2e"], [6, 5, 2.5, 1],
             [[(4, 4, "s"), (11, 10, "t")], [(3, 11, "t"), (10, 5, "s")], [(8, 8, "t.s"), (4, 3, "t")]],
             {"s": "#8c84c8", "t": "#4a4470"}, ["#1d1830", "#2b2446", "#332b52", "#3a315d", "#564a85"], ["#08070d", "#0b0911", "#0c0b13", "#0e0c16", "#13101d"], ("#2c2850", "#383368", "#554e96", "#211e3c"))


def pool(id, tones, shine):
    """Shallow water, ice, lava: calm, so that a whole lake of it does not flicker."""
    a = np.zeros((N, N, 3)); a[:] = rgb(tones[0])
    for y in range(N):
        for x in range(N):
            k = math.sin((x * 1 + y * 2) * 2 * math.pi / N) + math.sin((x * 2 - y) * 2 * math.pi / N + 1.3)
            if k > 1.1: a[y, x] = rgb(tones[1])
            elif k < -1.2: a[y, x] = rgb(tones[2])
    put(a, 4, 5, "ss../..s", {"s": shine}); put(a, 10, 11, "ss", {"s": shine})
    add_rgb(f"biome_{id}_pool", a, ground=True)


pool("water", ["#234a5e", "#285267", "#1e4153"], "#5b8ea5")
pool("moss", ["#2f6068", "#356b72", "#29555d"], "#79aea8")
pool("jungle", ["#2b4f3d", "#305846", "#254536"], "#6b9a6c")
pool("frost", ["#a5c6da", "#b2d2e4", "#98b9ce"], "#eaf6fb")
pool("ember", ["#a63f1d", "#c56524", "#822c19"], "#ffd269")
pool("rot", ["#6c7a2a", "#7c8b32", "#5c6824"], "#b8c65a")

PROP2 = PROP + ("1:#3f6b34 2:#5a8c42 3:#7fb055 4:#2c4c28 5:#c94f4f 6:#e8c95c 7:#d98ab8 8:#f2ead6 9:#8a5a8a 0:#b57aa8 "
                "A:#6b625c D:#857a71 I:#4a4340 J:#a39789 K:#b0623e L:#8a4630 N:#d08a5a O:#dff1f8 Q:#a9cfe2 T:#7ba6c0 U:#c65a5a V:#e38a72 W:#8f3b46 X:#3a3560 Y:#8f86d8 Z:#e4e0ff y:#c9c5d2 j:#9894a4 ")


def prop2(id, a, b, outline=LINE):
    for i, art in enumerate((a, b)): add(f"prop_{id}_{i}", art if isinstance(art, G) else G(16).rows(0, 0, art), PROP2, outline=outline)


prop2("fern", """
................
.......3........
..3....2...3....
...22..2.22.....
.3...222....3...
..222.22.222....
....22222.......
.33..222..33....
...22222222.....
.....424........
......4.........
......4.........
""", """
................
................
....3......3....
...3.2....2.3...
......2..2......
..33..2.22..3...
....22.222.2....
.3...22222......
..222.222.2233..
.....22422......
.......4........
.......4........
""")
prop2("flower", """
................
................
....8.8.........
...88688........
....8.8...7.....
.....2...767....
.....2....7.....
...2.2..2.2.....
....22...22.....
.....2....2.....
.....4....4.....
""", """
................
..........6.....
.........666....
...7......6.....
..767.....2.....
...7...8..2.....
...2..868.2.2...
...2...8..22....
...22..2..2.....
...2..22..2.....
...4...4..4.....
""")
prop2("toadstool", """
................
......5555......
....55585555....
...5555555855...
...5855555555...
..W5555585555W..
...WWWWWWWWWW...
......8J8.......
......8J8.......
......88J..55...
......88J.5855..
.....888J..8J...
......JJJ..8J...
""", """
................
................
................
....000.........
..0090000.......
.000000090......
.999999999......
....8J....000...
....8J...00900..
....8J...99999..
....88J....8J...
...888J....8J...
....JJJ....JJ...
""")
prop2("vine", """
2...............
12....2.........
.1...21.........
.12..1..........
..1.31...3......
.312.1..21......
..1..12.1.......
..12..1.1.......
...1..112.......
.3.12..1........
..2.1..1........
....1...........
""", """
..........2.....
.........21.....
...2.....1......
..21....31......
...1....1.3.....
...12...121.....
....1.3.1.......
....121.1.......
.....1.12.......
.....1.1........
.....112........
......1.........
""")
prop2("coral", """
................
................
...U.....U......
...U..U.UU......
..UU..U.U..V....
...UU.UUU.VV....
....UUUU..V.....
.....WU..VV.V...
.....WU...VVV...
.....WW...WV....
....WWWW..WW....
""", """
................
.....VVV........
...VVVVVVV......
..VVWVVWVVV.....
..VWVVVVVWV.....
...VVVWVVV......
.....WWW...U....
......W..U.U....
......W..UUU....
......W...W.....
.....WWW..W.....
""")
a, b = G(16), G(16)
for grid, cs in ((a, ((5, 12, 8, 1.1, 2.4), (9, 13, 11, 1.3, 1.4), (12, 13, 5, 1, 2.6))), (b, ((4, 13, 6, 1.1, -2), (8, 13, 9, 1.4, -3), (12, 12, 7, 1.1, -1)))):
    for x, y, h, w, l in cs: crystal(grid, x, y, h, w, l, "Q", "T", "O")
prop2("shard", a, b)
prop2("pillar", """
................
....JJJJJJJJ....
....DDDDDDDD....
.....DJDADA.....
.....DJDADA.....
.....DJDADA.....
.....DJDADA.....
.....DJDADA.....
.....DJDADA.....
.....DJDAAA.....
....JJJJJJJJ....
....DDDDDDAA....
...DDDDDDDDAA...
""", """
................
................
................
......J.........
.....DJD.A......
.....DJDADA.....
.....DJDADA.....
.....DJDADA.JJ..
....JJJJJJJJDDA.
....DDDDDDAADAA.
...DDDDDDDDAAA..
""")
prop2("urn", """
................
......KKK.......
.....LLLLL......
......NK........
.....NKKKL......
....NKKKKKL.....
....NK6K6KL.....
....KKKKKKL.....
....KKKKKLL.....
.....KKKLL......
......LLL.......
""", """
................
................
................
................
.....K..........
....NKK...K.....
...NKKKL.LK.....
...K6KKL........
...KKKLL..NK....
....KLL..NKKL...
.....LL...LL....
""")
prop2("cactus", """
................
......22........
.....2321.......
.....2321..2....
..2..2321.21....
.231.2321.21....
.231.232121.....
.2322232 1......
..222232........
.....2321.......
.....2321.......
.....2321.......
.....2211.......
""", """
................
................
................
....7...........
...222..........
..23221.........
..232231..6.....
..2322311.22....
..232231.2321...
...2221..2321...
....11....11....
""")
a, b = G(16), G(16)
for grid, cs in ((a, ((5, 13, 7, 1.2, 0), (8, 13, 11, 1.7, 0), (11.6, 13, 6, 1.2, 0))), (b, ((4, 13, 9, 1.3, .4), (8, 13, 5, 1.2, 0), (11.6, 13, 10, 1.5, -.4)))):
    for x, y, h, w, l in cs: crystal(grid, x, y, h, w, l, "O", "Q", "w")
prop2("icicle", a, b)
prop2("snowdrift", """
................
................
................
................
................
................
................
......OOO.......
....OOOOOOO.....
...OOOOOOOQOO...
..OOOOOOQQQOOO..
.OOOQQQQQQQQQQQ.
..QQQQTTTTTQQQ..
""", """
................
................
................
................
................
.........OO.....
........OOOO....
..OOO..OOOOOQ...
.OOOOOOOOOQQQ...
.OOQQQQOQQQQQQ..
..QQTTTQQTTTQ...
""", None)
prop2("vent", """
................
.......f........
......f.f.......
.......F........
......IFI.......
.....IFhFI......
.....IIFII......
....IAIFIAI.....
....IAAIIAI.....
...IAAIIIIAI....
...IIAAIIIII....
..IIIIIIIIIII...
""", """
................
................
................
................
....f.....f.....
.....f...f......
....IFI..FI.....
...IIFII.IFI....
...IAIIAIIII....
..IAAIIIIAAII...
..IIIIIIIIIII...
""")
prop2("ribs", """
................
...b.......b....
..b..b...b..b...
..b.b.....b.b...
.b..b.b.b.b..b..
.b.b..b.b..b.b..
.b.b..b.b..b.b..
.B.B..b.b..B.B..
..B.B.B.B.B.B...
...BBBBBBBBB....
......BBB.......
""", """
................
................
..........b.....
.......b...b....
....b...b..b....
..b..b...b..b...
...b..b..b..b...
...b..b..b..b...
...B..B..B..B...
..BBBBBBBBBBBB..
...B..B..B......
""")
prop2("cocoons", """
.....y..........
.....y...y......
....yyy..y......
...yyjyy.y......
...yjyyj.yy.....
...yyyjy.yyy....
...yjyyjyyjy....
...yyjyy.yyj....
....yyyj.yjy....
.....yj...y.....
................
""", """
..........y.....
...y......y.....
...y.....yyy....
...yy...yyjyy...
..yyjy..yjyyj...
..yjyy..yyyjy...
..yyjy..yjyyj...
...yy...yyjyy...
...y.....yyj....
..........y.....
................
""")
prop2("star", """
................
................
.......Y........
.......Y........
......YZY.......
....YYZZZYY.....
......YZY.......
.......Y........
.......Y....X...
...X.......XYX..
..........X.X...
...........X....
""", """
................
....X...........
...XYX..........
....X....Y......
........YZY.....
.........Y......
................
..Y.............
.YZY......X.....
..Y......XYX....
..........X.....
""", None)

# A standing stone with a word on it that nobody outside the guild can read.
add("waystone", G(16).rows(0, 0, """
................
......JJJJ......
.....JDDDDA.....
.....JDDDDA.....
.....JDQQDA.....
.....JQDDQA.....
.....JDQQDA.....
.....JDQDDA.....
.....JDQQDA.....
.....JDDDDA.....
.....JQQQQA.....
.....JDDDDA.....
....JDDDDDDA....
...IIIIIIIIII...
"""), PROP2)


def sheet_biomes(path):
    """A corner of every landscape, put together like the game does it."""
    ids = "moss fungal jungle water crystal ruins sand frost ember bone silk rot storm void".split()
    decor = {"moss": "fern flower", "fungal": "toadstool mushroom", "jungle": "fern vine", "water": "coral puddle", "crystal": "crystal shard", "ruins": "pillar urn", "sand": "cactus bones", "frost": "icicle snowdrift",
             "ember": "vent ember", "bone": "ribs bones", "silk": "cocoons web", "rot": "ribs toadstool", "storm": "shard stalagmite", "void": "star rune"}
    w, h, big = 14, 9, 3
    im = Image.new("RGB", (4 * (w * 16 + 8) * big // 2, 4 * (h * 16 + 8) * big // 2), (0, 0, 0))
    pic = lambda id: Image.fromarray(FILES[SPRITES[id]["layers"][0]["file"]], "RGBA")
    for n, id in enumerate(ids):
        r = np.random.default_rng(n)
        part = Image.new("RGBA", (w * 16, h * 16))
        for y in range(h):
            for x in range(w):
                d = math.hypot(x - 6, (y - 4) * 1.5) + r.uniform(-.8, .8)
                kind = "floor" if d < 5.6 else "wall" if d < 6.9 else "rock"
                part.paste(pic(f"biome_{id}_{kind}_{r.integers(3)}"), (x * 16, y * 16))
                if kind == "floor" and f"biome_{id}_pool" in SPRITES and x > 8: part.paste(pic(f"biome_{id}_pool"), (x * 16, y * 16)); continue
                if kind == "floor" and x < 5: part.alpha_composite(pic(f"biome_{id}_moss_{1 + r.integers(3)}"), (x * 16, y * 16))
        for i, p in enumerate((decor[id] + " " + decor[id]).split()):
            q = compose(f"prop_{p}_{i // 2}"); part.alpha_composite(q, (int([5, 7, 4, 7][i] * 16 - q.width / 2 + 8), int([3, 3, 5, 5][i] * 16 - q.height / 2 + 8)))
        part = part.resize((part.width * big // 2, part.height * big // 2), Image.NEAREST)
        im.paste(part.convert("RGB"), (n % 4 * (w * 16 + 8) * big // 2, n // 4 * (h * 16 + 8) * big // 2))
    im.save(path)


# ================================================================ the town: ground, roofs and walls
# Daylight colours, a little faded, so that people and houses stand out from the ground.
SECTION[0] = "town_ground"


def calm(seed, base, spread=2.2, soft=2):
    return speckle(16, 16, base, spread, seed, soft)


def mark(arr, x, y, text, colors, wrap=True):
    for j, r in enumerate(text.split("/")):
        for i, ch in enumerate(r):
            if ch != ".": arr[(y + j) % arr.shape[0], (x + i) % arr.shape[1]] = rgb(colors[ch])
    return arr


def variants(id, pictures, **more):
    """One id with several pictures. The Variant of the Look picks one, so give every tile its own number."""
    files = []
    for i, a in enumerate(pictures):
        if a.shape[2] == 3: a = np.dstack([a, np.full(a.shape[:2], 255.0)])
        files.append(save(f"{id}_{i}", a))
    SPRITES[id] = {"layers": [{"files": files, "pick": "style"}], **more}


# Meadow colours for every season: ground, light blade, middle, dark, and the calmness of the noise.
MEADOW = {"": ("#75825d", "#909d6a", "#828f64", "#616f4c"), "_autumn": ("#878258", "#a69c64", "#968c5c", "#706a48"), "_winter": ("#d3d9dd", "#eef1f3", "#e2e7ea", "#b4bdc6")}
BLADES = ["l.l/.m.", ".l/lm", "l../ml.", "m.m/.d."]
for season, (ground_, light_, mid_, dark_) in MEADOW.items():
    grasses = []
    GRASS = {"l": light_, "m": mid_, "d": dark_, "w": "#ece6d2", "y": "#dcc078", "p": "#c0939c", "b": "#8c98b8", "f": "#b8683c", "F": "#cc9048", "g": "#8a9478"}
    for v in range(8):
        a = calm(300 + v, ground_, 1.6)
        r = np.random.default_rng(400 + v)
        for _ in range((0, 1, 2, 2, 3, 3, 2, 1)[v]): mark(a, int(r.integers(2, 12)), int(r.integers(2, 12)), BLADES[int(r.integers(4))] if season != "_winter" or v % 3 else "g.g/.g.", GRASS)
        if v == 6 and not season: mark(mark(mark(a, 4, 5, "w", GRASS), 9, 10, "y", GRASS), 11, 4, "w", GRASS)
        if v in (4, 6) and season == "_autumn": mark(mark(mark(a, 4, 5, "f", GRASS), 9, 10, "F.", GRASS), 11, 4, "fF", GRASS)
        if v == 7: mark(mark(a, 5, 9, "lm/dd", GRASS), 11, 5, "d", GRASS)
        grasses.append(a)
    # Mostly plain, now and then a tuft or a few flowers.
    variants("tile_grass" + season, [grasses[i] for i in (0, 0, 1, 1, 2, 3, 4, 5, 6, 7)], ground=True)

PATHC = {"l": "#bba682", "m": "#ad9874", "d": "#8b7656"}
paths = []
for v in range(4):
    a = calm(320 + v, "#a3906d", 2.4)
    for x, y, t in [[(4, 5, "lm/dd")], [(9, 9, "l/d"), (4, 11, "m")], [(10, 4, "lm/.d"), (5, 10, "l")], []][v]: mark(a, x, y, t, PATHC)
    paths.append(a)
variants("tile_path", paths, ground=True)


cobble = [stones(330 + v, ["#716b63", "#8a847b", "#969087", "#9d968b", "#aca599"], 5, 2.8) for v in range(4)]
variants("tile_cobble", cobble, ground=True)

for name, shift_ in (("a", 0), ("b", 2)):
    a = calm(340, "#5b86a0", 1.2, 3)
    WATER = {"l": "#9cc0cc", "m": "#7aa4b8", "d": "#4d7690"}
    for x, y, t in ((2, 3, ".mm./m..l"), (9, 7, "mlm"), (4, 12, "dddd"), (11, 13, ".mm"), (12, 2, "ddd")): mark(a, x + shift_, y + (shift_ // 2), t, WATER)
    add_rgb(f"tile_water_{name}", a, ground=True)

soil = np.zeros((16, 16, 3))
for y in range(16): soil[y] = rgb(["#86684c", "#8e7054", "#866a4e", "#765a42", "#685040", "#5f483a", "#685040", "#765c44"][y % 8])
soil += np.random.default_rng(350).integers(-3, 4, (16, 16, 1))
add_rgb("tile_soil", soil, ground=True)
CROP = {"g": "#8ba05c", "G": "#6b8248", "y": "#dcbc6c", "Y": "#b89250", "d": "#554236", "n": "#5a7040"}
for stage, art_, step in ((1, "../g./.g/.d", 4), (2, ".g./gGg/.Gg/.n./.d.", 4), (3, ".y./yYy/.Y./gYg/.G./.d.", 4)):
    a = soil.copy()
    h = len(art_.split("/"))
    for row in range(2):
        for x in range(0, 16, step): mark(a, x + row * 2, row * 8 + 3 - h, art_, CROP)
    add_rgb(f"tile_crop_{stage}", a, ground=True)

# Soft borders: laid over a path, cobble or water tile on every side where grass begins. Corners are for tiles that
# touch grass only diagonally.
def fringe(side, seed, colors, deep, line=None):
    r = np.random.default_rng(seed)
    a = np.zeros((16, 16, 4))
    depth = np.clip(np.round(deep + np.cumsum(r.choice([-1, 0, 0, 1], 16)) * .6), 1, deep + 2).astype(int)
    depth[[0, 15]] = deep
    for i in range(16):
        for j in range(depth[i]):
            c = rgb(colors[0] if j < depth[i] - 1 else colors[1])
            a[j, i] = (*c, 255)
        if line: a[depth[i], i] = (*rgb(line), 255)
        elif (i + seed) % 3 == 0: a[depth[i], i] = (*rgb(colors[2]), 255)
    return np.rot90(a, {"n": 0, "w": 1, "s": 2, "e": 3}[side])


for season, (ground_, light_, mid_, dark_) in MEADOW.items():
    for kind, colors, deep, line_ in (("grass", (ground_, mid_, dark_), 2, None), ("shore", (ground_, "#a3906d", "#a3906d"), 3, "#86a8b0")):
        for side in "nesw": add_rgb(f"edge_{kind}_{side}{season}", fringe(side, 360 + ord(side), colors, deep, line_), ground=True)
        for k, corner in enumerate(("nw", "sw", "se", "ne")):
            a = np.zeros((16, 16, 4))
            for y in range(6):
                for x in range(6):
                    d = math.hypot(x, y)
                    if d < deep + 1.2: a[y, x] = (*rgb(colors[0] if d < deep else colors[1]), 255)
                    elif line_ and d < deep + 2.2: a[y, x] = (*rgb(line_), 255)
            add_rgb(f"edge_{kind}_{corner}{season}", np.rot90(a, k), ground=True)

# The shadow of a house on the ground: _s on the tiles below the front wall, _e on the tiles to its right (_ne beside the
# uppermost row of the roof), _se at the corner between both.
def cast(id, alpha): add_rgb(id, np.dstack([np.full((16, 16, 3), rgb("#241c24"), float), alpha * 255]), ground=True)


yy, xx = np.mgrid[0:16, 0:16]
right = np.where(xx < 4, .34, np.where(xx < 6, .2, 0.0))
below = np.where(yy < 2, .34, np.where(yy < 4, .2, 0.0))
cast("house_shadow_e", right)
cast("house_shadow_ne", np.where(yy + 0 > 3 + xx, right, 0))
cast("house_shadow_s", below)
cast("house_shadow_se", np.where((xx < 4) & (yy < 2) & (xx + yy < 5), .34, np.where((xx < 6) & (yy < 4) & (xx + yy < 7), .2, 0.0)))

# ---- roofs. Drawn once as three by three tiles, whose middle repeats, and then cut into nine pieces.
SECTION[0] = "town_houses"


def tiles_texture(rows_h, widths, tones, seed, gap, round_=False):
    """Overlapping tiles in staggered rows, 16 pixels in both directions."""
    r = np.random.default_rng(seed)
    a = np.zeros((16, 16, 3))
    n = 16 // rows_h
    for row in range(n):
        x = (row % 2) * (widths[0] // 2)
        for w in widths:
            c = np.array(rgb(tones[int(r.integers(len(tones)))]), float)
            for i in range(w):
                for j in range(rows_h):
                    k = 1.0
                    if j == 0: k = .74                      # in the shadow of the row above
                    elif j == rows_h - 1: k = 1.13
                    if i == w - 1: k *= .84
                    if round_ and j == rows_h - 1 and i in (0, w - 1): k = .72
                    a[row * rows_h + j, (x + i) % 16] = c * k
            x += w
    return a


def thatch_texture(seed):
    r = np.random.default_rng(seed)
    a = np.zeros((16, 16, 3))
    col = r.uniform(.88, 1.1, 16)
    for y in range(16):
        for x in range(16):
            j = (y + (0, 1, 1, 2, 3, 3, 2, 1, 1, 0, 0, 1, 2, 2, 1, 0)[x]) % 8
            a[y, x] = np.array(rgb("#c2a05c"), float) * col[x] * (.8 if j == 0 else .9 if j == 1 else 1.07 if j == 7 else 1) * r.uniform(.95, 1.05)
    return a


def make_roof(name, texture, ridge, trim, burnt=False):
    a = np.zeros((48, 48, 4))
    a[..., 3] = 255
    a[..., :3] = np.tile(texture, (3, 3, 1))
    yy = np.arange(48)[:, None, None]
    a[..., :3] *= np.where(yy < 16, 1.1 - yy / 16 * .1, np.where(yy >= 32, 1 - (yy - 32) / 16 * .13, 1.0))
    # the ridge: a narrow strip of the far side, then the cap
    a[0, :, :3] = rgb("#33272a")
    a[1:3, :, :3] = np.array(rgb(ridge)) * .66
    for x in range(48):
        c = np.array(rgb(ridge), float)
        seam = x % 8 == 7
        a[3, x, :3] = c * (1.0 if seam else 1.28); a[4, x, :3] = c * (.8 if seam else 1.06); a[5, x, :3] = c * .74
        a[6, x, :3] *= .74
    # boards along both gables
    for i, k in ((0, None), (1, 1.18), (2, .92)):
        for side in (i, 47 - i):
            a[:46, side, :3] = rgb("#33272a") if k is None else np.array(rgb(trim)) * (k if side < 24 else k * .8)
    a[2:46, 3, :3] *= .82
    # the lower edge and its shadow
    a[44, :, :3] *= 1.12
    a[45, :, :3] = np.array(rgb(ridge)) * .6
    a[46, :] = (*rgb("#33272a"), 255)
    a[47, :] = (*rgb("#241c24"), 120)
    def worn(arr, seed):
        """A few tiles that are older, newer or mossy, and holes in a burnt roof. Nothing touches the border of the piece."""
        q, b = np.random.default_rng(seed), arr.copy()
        for _ in range(int(q.integers(1, 4))):
            x, y, w = int(q.integers(4, 10)), int(q.integers(0, 3)) * 4 + 1, int(q.integers(2, 5))
            b[y:y + 3, x:x + w, :3] *= q.choice([.86, .92, 1.08, 1.14])
        if not burnt and q.random() < .3:
            x, y = int(q.integers(4, 10)), int(q.integers(4, 11))
            for dx, dy in ((0, 0), (1, 0), (2, 1), (1, 1), (0, 1)): b[y + dy, x + dx, :3] = b[y + dy, x + dx, :3] * .6 + np.array(rgb("#7c8a58")) * .4
        if burnt and seed % 3:
            cx, cy, rx, ry = q.uniform(6, 10), q.uniform(6, 9), q.uniform(2.6, 4.6), q.uniform(2, 3.8)
            for y in range(2, 14):
                for x in range(2, 14):
                    if ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 < 1 + q.uniform(-.25, .2): b[y, x, :3] = rgb("#1c161a")
            for x in range(2, 14):
                if tuple(b[round(cy), x, :3]) == tuple(np.array(rgb("#1c161a"), float)): b[round(cy), x, :3] = rgb("#54423a")
        return b
    def pieces(img, names):
        for j, v in enumerate(names):
            for i, h in enumerate("w.e"):
                key = (v + h).replace(".", "") or "c"
                part = img[j * 16:j * 16 + 16, i * 16:i * 16 + 16]
                if h == ".": variants(f"{name}_{key}", [part, part] + [worn(part, 50 + n) for n in range(1, 6)] if v != "n" else [part], ground=True)
                else: add_rgb(f"{name}_{key}", part, ground=True)
    pieces(a, "n.s")
    # For deep houses: the far side of the roof, turned away from the light, and a ridge in the middle.
    b = a.copy()
    b[..., :3] = np.tile(texture[::-1], (3, 3, 1)) * .8
    b[:, 0] = b[:, 47] = (*rgb("#33272a"), 255)
    for i, k in ((1, 1.0), (2, .8)): b[:, i, :3] = np.array(rgb(trim)) * k; b[:, 47 - i, :3] = np.array(rgb(trim)) * k * .78
    b[0, :, :3] = rgb("#33272a"); b[1, :, :3] = np.array(rgb(ridge)) * .62; b[2, :, :3] *= .8
    c = a.copy()
    c[:8] = b[16:24]
    c[8:12] = a[2:6]; c[12:16] = a[12:16]
    for j, group in ((b[:16], "back_n"), (b[16:32], "back_"), (c[:16], "ridge_")):
        for i, h in enumerate("w.e"):
            key = (group + h).replace(".", "")
            add_rgb(f"{name}_{key if h != '.' or group == 'back_n' else key + 'c'}", j[:, i * 16:i * 16 + 16], ground=True)


make_roof("roof_thatch", thatch_texture(5), "#b0905a", "#8a6644")
make_roof("roof_shingle", tiles_texture(4, (5, 6, 5), ("#96714f", "#8c6848", "#a07a56", "#85644a"), 6, .7), "#8a6646", "#6e4e38")
make_roof("roof_tile", tiles_texture(4, (4, 4, 4, 4), ("#b8644a", "#b05c44", "#c07054", "#a85a46"), 7, .7, True), "#ac5a44", "#8a6248")
make_roof("roof_slate", tiles_texture(4, (5, 5, 6), ("#74808e", "#6c7886", "#7c8896", "#687484"), 8, .7), "#6c7888", "#7a6654")
make_roof("roof_burnt", tiles_texture(4, (5, 6, 5), ("#4c4244", "#443c3e", "#544848", "#3e3638"), 10, .7), "#463c3e", "#40322e", True)

# Snow for any roof: laid over the nine pieces (use _c over ridge_ and back_ pieces too).
snow = np.zeros((48, 48, 4))
r = np.random.default_rng(77)
deep = 41 + np.array([int(v) for v in np.tile(r.integers(0, 4, 16), 3)])
for y in range(1, 48):
    for x in range(1, 47):
        if y > deep[x]: continue
        c, k = "#eef2f5", .8
        if y % 4 == 3: c, k = "#d6dee5", .62 if (x * 5 + y) % 16 > 5 else .4
        if (x % 16, y % 16) in ((5, 9), (6, 9), (7, 9), (12, 2), (13, 2), (6, 10)): c, k = "#fbfdfe", .92
        if y == deep[x]: c, k = "#b8c4d0", .95
        if y < 3 or x < 3: c = "#fbfdfe"
        if x > 44: c = "#c8d2dc"
        snow[y, x] = (*rgb(c), 255 * k)
for j, v in enumerate("n.s"):
    for i, h in enumerate("w.e"): add_rgb("roof_snow_" + ((v + h).replace(".", "") or "c"), snow[j * 16:j * 16 + 16, i * 16:i * 16 + 16], ground=True)

p = P(16, 16)
p.rect(4, 13, 9, 2, "#241c24", .35).rect(4, 3, 8, 11, "#33272a").rect(5, 4, 6, 9, "#a08478").rect(5, 4, 6, 1, "#c4aa9a").rect(10, 5, 1, 8, "#7c645c")
for y in (7, 10): p.rect(5, y, 6, 1, "#84695f")
p.dots("#84695f", (7, 8), (9, 9), (6, 11), (8, 12), (8, 6)).rect(3, 1, 10, 3, "#33272a").rect(4, 2, 8, 1, "#b89c8c").rect(6, 2, 4, 1, "#241c1e")
add_rgb("roof_chimney", p.a)


# ---- front walls: one row of tiles under the roof
def wall_base(kind):
    p = P(48, 16)
    if kind == "wood":
        for x in range(48):
            c = shift(["#9a7654", "#927050", "#a07c5a", "#8c6a4c"][(x % 16) // 4], (0, .06, 0, -.22)[x % 4])
            p.rect(x, 0, 1, 16, c)
        for x, y in ((2, 7), (9, 10), (13, 5), (6, 12)):
            for t in range(3): p.px(x + t * 16, y, "#7c5c42").px(x + t * 16, y + 1, "#7c5c42")
    elif kind == "stone":
        r = np.random.default_rng(12)
        tones_ = [["#a09a90", "#958f86", "#aaa398"][int(r.integers(3))] for _ in range(12)]
        p.rect(0, 0, 48, 16, "#77716a")
        for row in range(4):
            for i in range(-1, 7):
                x = i * 8 + (row % 2) * 4
                c = tones_[(row * 2 + i % 2) % 12]
                p.rect(x, row * 4, 7, 3, c).rect(x, row * 4, 7, 1, shift(c, .16)).rect(x + 6, row * 4 + 1, 1, 2, shift(c, -.12))
    else:
        for y in range(16):
            for x in range(48): p.px(x, y, shift("#e2d3b4", ((x * 7 + y * 13 + (x % 16) * y) % 11 - 5) * .008))
        p.rect(0, 3, 48, 2, "#7e5c42").rect(0, 3, 48, 1, "#94704f")
        for t in range(3): p.rect(t * 16, 0, 2, 14, "#7e5c42").rect(t * 16, 0, 1, 14, "#94704f")
    p.rect(0, 13, 48, 3, "#7c766e").rect(0, 13, 48, 1, "#98928a")     # footing
    for x in range(0, 48, 5): p.rect(x, 14, 1, 2, "#645e58")
    p.rect(0, 15, 48, 1, "#4a4448")
    return p


def shade_top(p):
    for y, k in ((0, .5), (1, .36), (2, .22), (3, .1)): p.rect(0, y, p.w, 1, "#241c24", k)
    return p


def window(lit):
    p = P(8, 8)
    p.rect(0, 0, 8, 8, "#4a342a").rect(0, 0, 8, 1, "#6e4e3a").rect(1, 1, 6, 6, "#ffd98a" if lit else "#6f8ea0")
    if lit: p.rect(1, 1, 6, 2, "#ffe9b4").rect(1, 5, 6, 2, "#f4bc64")
    else: p.rect(1, 1, 3, 2, "#a4c0cc").rect(4, 4, 3, 3, "#587688")
    return p.rect(3, 1, 1, 6, "#5c4232").rect(1, 4, 6, 1, "#5c4232")


FLOWERS = "p.y.p.y./gpgygpgy/bbbbbbbb".split("/")
DOORS = {"wood": ("#7a4c38", "#94614a"), "stone": ("#54694e", "#6c8464"), "plaster": ("#4c6274", "#647e90")}
for kind in ("wood", "stone", "plaster"):
    base = wall_base(kind)
    def piece(x0=16):
        q = P(16, 16)
        q.a = base.a[:, x0:x0 + 16].copy()
        return q
    post = "#6a4a36" if kind != "stone" else "#8a847b"
    w = piece(0); w.rect(0, 0, 3, 15, post).rect(0, 0, 1, 15, "#33272a").rect(1, 0, 1, 15, shift(post, .22))
    e = piece(0); e.rect(13, 0, 3, 15, post).rect(15, 0, 1, 15, "#33272a").rect(13, 0, 1, 15, shift(post, .1)).rect(14, 0, 1, 15, shift(post, -.18))
    if kind == "plaster": e.rect(0, 0, 2, 15, "#7e5c42").rect(0, 0, 1, 14, "#94704f")
    pieces = {"w": w, "c": piece(), "e": e}
    for lit in (False, True):
        q = piece()
        over(q.a, window(lit).a, 4, 3)
        q.rect(3, 11, 10, 1, "#5c4232")
        q.art(4, 9, "\n".join(FLOWERS), {"p": "#cc7c84", "y": "#e4c070", "g": "#6f8850", "b": "#6e4e3a"})
        if lit: q.rect(3, 2, 10, 1, "#ffd98a", .3).rect(2, 4, 1, 5, "#ffd98a", .22).rect(13, 4, 1, 5, "#ffd98a", .22)
        pieces["window_lit" if lit else "window"] = q
    q = piece()
    d0, d1 = DOORS[kind]
    q.rect(3, 2, 10, 14, "#4a342a").rect(3, 2, 10, 1, "#7c5c46").rect(4, 3, 8, 12, d0)
    for x in (4, 7, 10): q.rect(x, 3, 1, 12, d1)
    q.rect(4, 5, 8, 1, "#33272a", .5).rect(4, 11, 8, 1, "#33272a", .5).dots("#ecc868", (10, 9)).rect(3, 15, 10, 1, "#a8a298").rect(2, 14, 12, 1, "#8c867e")
    pieces["door"] = q
    q = piece()
    over(q.a, window(False).a, 4, 3)
    q.rect(5, 4, 6, 6, "#1f181c")
    for y, s in ((4, 0), (7, 1)):
        for x in range(2, 14): q.px(x, y + (x // 5 if s else 2 - x // 5), "#a07c58").px(x, y + 1 + (x // 5 if s else 2 - x // 5), "#7a5a40")
    q.dots("#33272a", (3, 6), (12, 5), (3, 8), (12, 10))
    pieces["boarded"] = q
    for key, q in pieces.items(): add_rgb(f"wall_{kind}_{key}", shade_top(q).a, ground=True)

# ================================================================ the town: things, trees and animals
SECTION[0] = "town_props"
VIL = ("W:wood w:wood=1 V:wood-1 v:wood=3 u:wood=4 S:townstone s:townstone=1 z:townstone=4 T:townstone i:iron I:iron-1 j:iron=1 g:gold G:gold=1 B:#5b86a0 b:#9cc0cc D:#4d7690 k:#241c24 0:#241c24@0.28~ R:#b85f50 r:#d08470 C:#5f7ea2 c:#86a4c2 "
       "N:#6f8c5c n:#94ae78 L:#e8dcc0 l:#c8b898 h:tan H:tan=1 y:tan=4 p:#cc8088 P:#a86070 Y:#e0be70 e:#6f8850 E:#566c40 f:flame=4 F:flame=3 q:flame=4@0.2~ Q:flame=4@0.12~ x:#fff8dc a:linen A:linen=1 m:#7c8a58 ")


def shade(g, cx, cy, rx, ry):
    """A soft shadow on the ground, only where nothing stands yet."""
    return g.ell(cx, cy, rx, ry, "0", only=".")


def thing(id, g, leg="", **more):
    add(id, g, VIL + leg, outline="#33272a", **more)


g = G(20)
g.ell(9.5, 13, 7, 4.6, "S").ell(9.5, 12, 5, 2.8, "k").ell(9.5, 12.6, 4, 1.8, "D").dots("b", (8, 12), (11, 13)).dots("s", (4, 14), (7, 16), (11, 17), (15, 14), (9, 16), (13, 16)).rect(3, 4, 2, 9, "W").rect(15, 4, 2, 9, "W").poly([(9.5, -1), (19, 5.6), (0, 5.6)], "R").path("r", (3, 3), (9, 0)).path("r", (6, 4), (13, 4)).rect(5, 7, 10, 1, "v").path("l", (10, 8), (10, 11)).rect(9, 10, 3, 2, "w")
shade(g, 11, 17, 8, 2.4)
thing("prop_well", g)

g = G(32)
g.ell(15.5, 19, 14.6, 11, "S").ell(15.5, 18, 12, 8.6, "s").ell(15.5, 18.6, 11.4, 8, "B").ell(15.5, 17.4, 5, 3.4, "S").ell(15.5, 16.4, 3.6, 2.2, "B").rect(14, 7, 4, 9, "S").ell(15.5, 7, 4.6, 2.2, "S").ell(15.5, 6.6, 3.2, 1.2, "b").rect(15, 2, 2, 4, "z")
g.path("b", (11, 8), (9, 12), (9, 16)).path("b", (20, 8), (22, 12), (22, 16)).path("b", (15, 1), (12, 3)).path("b", (16, 1), (19, 3)).dots("x", (9, 17), (22, 17), (16, 0), (12, 13), (20, 14)).path("b", (6, 20), (9, 21)).path("b", (20, 23), (24, 22)).path("D", (10, 24), (15, 25)).path("D", (7, 16), (8, 15)).path("z", (3, 15), (7, 11)).dots("s", (3, 23), (8, 27), (15, 29), (22, 28), (28, 23)).dots("m", (5, 26), (6, 26), (26, 26))
shade(g, 17, 24, 15, 7)
thing("prop_fountain", g)

for lit in (False, True):
    g = G(24)
    if lit: g.ell(11.5, 6, 11, 6.4, "Q").ell(11.5, 6, 6.6, 5, "q")
    g.rect(11, 9, 2, 12, "I").rect(9, 20, 6, 2, "I").rect(9, 3, 6, 6, "f" if lit else "D").rect(8, 2, 8, 1, "I").rect(10, 1, 4, 1, "I").rect(8, 9, 8, 1, "I").rect(11, 3, 1, 6, "F" if lit else "j").dots("x" if lit else "b", (10, 5), (13, 5)).rect(10, 14, 4, 1, "i")
    shade(g, 13, 21, 5, 1.6)
    thing("prop_lantern_lit" if lit else "prop_lantern", g)

for color, a_, b_ in (("red", "R", "r"), ("blue", "C", "c"), ("green", "N", "n")):
    g = G(32, 24)
    g.rect(3, 8, 2, 14, "W").rect(27, 8, 2, 14, "W").rect(3, 14, 26, 7, "W").rect(3, 14, 26, 2, "v").rect(4, 17, 24, 1, "w").rect(4, 19, 24, 1, "w")
    for i in range(7):
        c = a_ if i % 2 == 0 else "L"
        g.poly([(3 + i * 4 - .5, .5), (7 + i * 4 - .5, .5), (6.6 + i * 4.3 - 1.8, 9), (2.3 + i * 4.3 - 1.8, 9)], c).ell(3.6 + i * 4.3, 9, 1.8, 1.8, c)
    g.rect(2, 1, 28, 1, "u")
    goods = {"red": ("pPp", "Y"), "blue": ("cLc", "y"), "green": ("neY", "p")}[color]
    for i in range(6): g.ell(6 + i * 4, 13, 1.7, 1.3, goods[0][i % 3]).px(6 + i * 4, 12, goods[1])
    shade(g, 17, 22, 15, 1.8)
    thing(f"prop_stall_{color}", g)

thing("prop_crates", """
......vvvvvv....
......VWWWWV....
......WVWWVW....
......WWVVWW....
......WVWWVW....
.vvvvvvVVVVV....
.VWWWWVvvvvvvv..
.WVWWVWVWWWWWV..
.WWVVWWWVWWVWW..
.WVWWVWWWVVWWW..
.VWWWWVWVWWVWW..
.VVVVVVVVVVVVV..
.000000000000000
""")
thing("prop_barrel", """
...uvvvvw...
..uvWWWWvw..
..WwvvvvwW..
..WWWWWWWw..
.iIIIIIIIIj.
.vWWvWWwWWw.
.vWWvWWwWWw.
.vWWvWWwWWw.
.iIIIIIIIIj.
..vWvWWwWw..
...wwwwww...
...00000000.
""")
thing("prop_bench", """
................
.vvvvvvvvvvvvvv.
.WWWWWWWWWWWWWW.
.wwwwwwwwwwwwww.
.V.V......V..V..
.vvvvvvvvvvvvvv.
.WWWWWWWWWWWWWW.
.V............V.
.V............V.
..00000000000000
""")
g = G(20)
g.poly([(9.5, 0), (19.6, 4), (0, 4)], "R").rect(1, 3, 18, 1, "r").rect(2, 4, 2, 15, "W").rect(16, 4, 2, 15, "W").rect(3, 5, 14, 9, "h").rect(3, 13, 14, 1, "H").rect(4, 6, 4, 5, "L").rect(9, 6, 3, 3, "L").rect(13, 7, 3, 5, "L").rect(9, 10, 3, 3, "l").path("A", (5, 8), (6, 8)).path("A", (5, 9), (7, 9)).path("A", (13, 9), (15, 9)).dots("R", (5, 6), (10, 6), (14, 7), (10, 10))
shade(g, 11, 18, 9, 1.4)
thing("prop_notice_board", g)
g = G(20)
g.rect(9, 12, 2, 7, "W").rect(6, 18, 8, 1, "V").rect(2, 7, 16, 2, "v").rect(7, 6, 6, 8, "h").ell(9.5, 3.2, 2.9, 2.9, "l").rect(6, 8, 8, 1, "H").rect(6, 11, 8, 1, "H").dots("k", (8, 3), (11, 3), (9, 5), (10, 5)).ell(9.5, 9.5, 2.2, 2.2, "R").ell(9.5, 9.5, 1.2, 1.2, "L").rect(9, 9, 2, 2, "R").path("H", (4, 9), (3, 11)).path("H", (15, 9), (16, 11)).dots("y", (2, 6), (1, 9), (17, 6), (18, 9))
shade(g, 11, 18.6, 5, 1.2)
thing("prop_dummy", g)
g = G(24)
g.rect(3, 8, 16, 7, "W").rect(3, 8, 16, 1, "u").rect(3, 11, 16, 1, "w").rect(2, 6, 2, 9, "V").rect(18, 6, 2, 9, "V").ell(7, 6.4, 3.4, 2.6, "h").ell(12, 5.4, 3.6, 3, "h").ell(16, 7, 2.6, 2, "h").path("v", (19, 12), (23, 15)).path("W", (19, 13), (23, 16))
for x in (6, 15): g.ell(x, 16, 3.8, 3.8, "V").ell(x, 16, 2.6, 2.6, "h").ell(x, 16, 1.2, 1.2, "V").path("V", (x - 3, 16), (x + 3, 16)).path("V", (x, 13), (x, 19))
g.dots("y", (6, 5), (11, 4), (13, 6), (9, 7))
shade(g, 12, 20, 11, 1.8)
thing("prop_cart", g)
g = G(20)
g.poly([(9.5, 0), (15, 6), (18.6, 17.6), (.6, 17.6), (4, 6)], "h").path("H", (7, 5), (5, 10), (4, 16)).path("H", (10, 4), (10, 10), (9, 16)).path("H", (13, 6), (14, 11), (15, 16)).path("y", (8, 3), (7, 8)).path("y", (12, 5), (12, 9)).path("y", (6, 11), (6, 15)).rect(3, 11, 14, 1, "H").dots("y", (2, 18), (17, 18), (9, 1), (5, 18), (13, 18)).path("w", (9, 0), (9, 3))
shade(g, 11, 17.6, 9.4, 1.8)
thing("prop_haystack", g)
g = G(20, 16)
for row, n in ((2, 3), (1, 4), (0, 5)):
    for i in range(n): g.ell(3.6 + (5 - n) * 1.6 + i * 3.3, 11.6 - row * 3.4, 1.9, 1.9, "W").ell(3.6 + (5 - n) * 1.6 + i * 3.3, 11.6 - row * 3.4, 1.1, 1.1, "y")
g.path("i", (15, 4), (18, 2)).path("v", (14, 5), (12, 8))
shade(g, 11, 14, 9, 1.4)
thing("prop_firewood", g)
for fresh in (False, True):
    g = G(16, 20)
    g.ell(7.5, 15, 5.4, 3.4, "H" if fresh else "m")
    g.rect(4, 5, 8, 9, "S").ell(7.5, 5, 4, 3.6, "S").path("s", (7, 4), (7, 9)).path("s", (6, 6), (9, 6)).dots("s", (5, 11), (9, 11), (7, 11))
    if fresh: g.dots("p", (4, 14), (7, 15), (11, 14)).dots("Y", (5, 16), (9, 16)).dots("L", (6, 14), (10, 15), (8, 17)).dots("e", (5, 15), (8, 16), (10, 16), (6, 17), (3, 15), (12, 15))
    else: g.dots("m", (4, 8), (4, 9), (5, 12), (11, 13), (11, 6)).dots("e", (3, 15), (12, 15), (8, 17))
    shade(g, 9, 16, 6.4, 2.6)
    thing("prop_grave_new" if fresh else "prop_grave", g)

g = G(24, 32)
g.rect(4, 23, 16, 7, "S").rect(3, 22, 18, 2, "z").rect(3, 29, 18, 2, "S").rect(8, 25, 8, 3, "g").rect(9, 26, 6, 1, "G")
g.poly([(8, 9), (4, 22), (19, 22), (15, 9)], "s")
figure(g, 11.5, 9.4, 3.8, 6, 6, body="S", arm="S", hand="S", legs_="S", foot="S", thick=1.7, gap=.9, bow=.8)
g.swap("0", "s").ell(11.5, 5, 2.6, 2.9, "S").rect(9, 2, 6, 2, "z").rect(9, 15, 6, 1, "z").dots("k", (11, 5), (13, 5)).tube("S", [(16, 10), (18, 7), (18, 5)], 1.4, 1.1).path("z", (18, 3), (18, -1)).path("z", (19, 3), (19, 0)).rect(16, 4, 6, 1, "z").dots("m", (5, 27), (4, 28), (18, 30), (4, 30), (19, 23), (7, 21))
g.dots("p", (3, 31), (6, 31)).dots("Y", (5, 31))
shade(g, 13, 30, 11, 1.8)
thing("prop_statue_hero", g)
g = G(24)
for x in (2, 11, 20): g.rect(x, 1, 2, 21, "W")
for y in (6, 14): g.rect(0, y, 24, 2, "v").rect(0, y + 1, 24, 1, "w")
g.path("w", (3, 21), (11, 15)).path("w", (20, 13), (12, 7)).path("l", (7, 8), (7, 21)).path("l", (9, 8), (9, 21))
for y in range(9, 22, 2): g.px(8, y, "l")
g.rect(14, 11, 4, 3, "S").rect(15, 3, 3, 3, "h")
shade(g, 12, 22, 12, 1.4)
thing("prop_scaffold", g)

FENCE = "h:wood=3 H:wood=1 o:#33272a 0:#241c24@0.25~ y:wood=4 "
def fence(id, art_): add(id, G(16).rows(0, 0, art_), FENCE, outline=None)
fence("prop_fence_h", """
................
................
................
..oo......oo....
.oyho....oyho...
.oyho....oyho...
oyyhyyyyyyyhyyyy
hhhhhhhhhhhhhhhh
.oyHo....oyHo...
oyyhyyyyyyyhyyyy
hhhhhhhhhhhhhhhh
.oyHo....oyHo...
.oyHo....oyHo...
.oooo....oooo...
00000000000000.0
""")
fence("prop_fence_v", """
......oyyh......
......oyhH......
......oyhH......
......oyhH......
.....ooyhoo.....
.....oyyhHo.....
.....oyyhHo.....
.....oyyhHo0....
.....oyyhHo0....
.....oyyhHo0....
.....ooooooo....
......oyhH0.....
......oyhH0.....
......oyhH0.....
......oyhH0.....
......oyhH......
""")
fence("prop_fence_corner", """
................
................
................
.....oooooo.....
.....oyyhHo.....
.....oyyhHo.....
.....oyyhHyyyyyy
.....oyyhHhhhhhh
.....oyyhHo.....
.....oyyhHyyyyyy
.....oyyhHhhhhhh
.....oyyhHo.....
.....oyyhHo.....
.....oooooo.....
......oyhH000000
......oyhH......
""")
g = G(20, 16)
g.rect(1, 5, 18, 9, "S").rect(2, 6, 16, 7, "V")
for i, (x, y) in enumerate(((3, 6), (6, 8), (9, 6), (12, 8), (15, 6), (4, 10), (8, 11), (13, 11), (16, 10), (10, 9), (17, 8), (2, 8))): g.dots("e", (x, y + 1), (x + 1, y + 2)).dots("pYLcrpYL"[i % 8], (x, y), (x + 1, y)).px(x, y - 1, "pYLcrpYL"[i % 8])
shade(g, 11, 14, 9, 1.2)
thing("prop_flowerbed", g)
p = P(16, 16)
for y in range(16): p.rect(0, y, 16, 1, "#9a7654" if y % 4 not in (0, 3) else "#b08c66" if y % 4 == 0 else "#6c4e38")
for x in (0, 1, 14, 15): p.rect(x, 0, 1, 16, "#5c4030" if x in (0, 15) else "#a8825e")
p.dots("#7c5c42", (5, 2), (10, 6), (6, 9), (11, 13), (3, 5), (12, 1))
add_rgb("prop_bridge", p.a, ground=True)


# Strong places. All pieces repeat: _h from left to right, _v from top to bottom.
def pales(w, h, x0=0):
    g = G(w, h)
    for i in range(w // 4):
        x = x0 + i * 4
        g.rect(x, 4, 4, h - 6, "W").rect(x, 4, 1, h - 6, "v").rect(x + 3, 4, 1, h - 6, "w").rect(x + 1, 2, 2, 2, "v").rect(x + 1, 1, 1, 1, "u").px(x + 2, 3, "W")
    return g.rect(0, 8, w, 1, "V").rect(0, h - 5, w, 1, "V")


g = pales(16, 20); g.rect(0, 18, 16, 2, "0")
add("prop_palisade_h", g, VIL, outline=None)
g = G(16, 20)
for y in range(-2, 20, 4): g.ell(7.5, y + 2, 3.4, 2.6, "w").ell(7.5, y + 1, 3, 2, "W").ell(7.5, y + .6, 1.8, 1.1, "u")
g.rect(11, 0, 2, 20, "0")
add("prop_palisade_v", g, VIL, outline=None)


def masonry(g, x, y, w, h, off=0):
    """Blocks of stone inside a rectangle."""
    g.rect(x, y, w, h, "T")
    for j in range(h):
        for i in range(w):
            if (j + off) % 4 == 3 or (i + ((j + off) // 4 % 2) * 4) % 8 == 7: g.px(x + i, y + j, "s")
            elif (j + off) % 4 == 0: g.px(x + i, y + j, "t")
    return g


WALLC = VIL + "T:townstone=2 t:townstone=3 s:townstone=1 o:#33272a U:townstone=4 "
g = G(16, 24)
masonry(g, 0, 9, 16, 13).rect(0, 2, 16, 7, "t").rect(0, 8, 16, 1, "o").rect(0, 2, 16, 1, "o")
for x in (0, 8): g.rect(x, 0, 5, 3, "U").rect(x, 2, 5, 1, "t").rect(x, 5, 5, 4, "U").rect(x, 8, 5, 1, "s").rect(x + 5, 6, 1, 3, "o")
g.rect(0, 22, 16, 2, "0").dots("m", (3, 20), (4, 21), (11, 19), (12, 20), (12, 21))
add("prop_citywall_h", g, WALLC, outline=None)
g = G(16, 24)
g.rect(2, 0, 12, 24, "t").rect(2, 0, 1, 24, "o").rect(13, 0, 1, 24, "o").rect(14, 0, 2, 24, "0")
for y in (0, 8, 16): g.rect(3, y, 3, 5, "U").rect(3, y + 5, 3, 1, "s").rect(10, y, 3, 5, "U").rect(10, y + 5, 3, 1, "s")
for y in range(3, 24, 6): g.path("T", (6, y), (9, y))
add("prop_citywall_v", g, WALLC, outline=None)
g = G(24, 40)
masonry(g, 3, 12, 18, 26).rect(1, 5, 22, 8, "t").rect(1, 12, 22, 1, "s")
for x in (1, 7, 13, 19): g.rect(x, 2, 4, 5, "U").rect(x, 6, 4, 1, "t")
g.rect(10, 18, 4, 7, "k").rect(10, 17, 4, 1, "U").rect(10, 29, 4, 5, "k").rect(3, 12, 2, 26, "t").rect(19, 12, 2, 26, "s").rect(11, 0, 1, 3, "W").dots("m", (4, 36), (5, 36), (5, 35), (17, 34), (18, 35), (18, 36))
shade(g, 13, 38, 11, 1.8)
add("prop_tower", g, WALLC, outline="#33272a")
g = G(48, 40)
masonry(g, 13, 14, 22, 24).rect(12, 9, 24, 6, "t")
for x in (13, 20, 27): g.rect(x, 7, 4, 4, "U").rect(x, 10, 4, 1, "s")
for x0 in (1, 33):
    masonry(g, x0, 12, 14, 26).rect(x0 - 1, 5, 16, 8, "t").rect(x0 - 1, 12, 16, 1, "s").rect(x0, 12, 2, 26, "t").rect(x0 + 12, 12, 2, 26, "s").rect(x0 + 5, 18, 3, 6, "k").rect(x0 + 5, 17, 3, 1, "U")
    for x in (0, 6, 12): g.rect(x0 - 1 + x, 2, 4, 5, "U").rect(x0 - 1 + x, 6, 4, 1, "t")
    g.rect(x0 + 5, 25, 4, 8, "R").rect(x0 + 5, 25, 4, 1, "u").rect(x0 + 6, 27, 2, 3, "g").poly([(x0 + 4.6, 33), (x0 + 9, 33), (x0 + 6.8, 35.4)], "R")
g.ell(23.5, 25, 7.4, 7.4, "k").rect(16, 25, 16, 13, "k").ell(23.5, 25, 6.4, 6.4, "W").rect(17, 25, 14, 13, "W")
for x in (17, 20, 26, 29): g.rect(x, 22, 1, 16, "w")
g.rect(23, 19, 2, 19, "k").rect(17, 26, 14, 1, "j").rect(17, 33, 14, 1, "j").dots("i", (21, 30), (26, 30)).rows(20, 12, "g.gg.g.g\ngggggggg".replace(".", "g"))
shade(g, 25, 38, 23, 1.8)
add("prop_gate", g, WALLC, outline="#33272a")

# ---- signs, in the style of those that exist
SECTION[0] = "town"
sign("sign_smith", """
..........
.bbbbbb...
.bbbbbbbb.
bbbbbbbb..
..ccccc...
...ccc....
...ccc....
.ccccccc..
""")
sign("sign_bakery", """
..........
...hhhh...
..hyhyhh..
.hhhhhhhh.
hhyhhyhhhH
hhhhhhhhHH
.HHHHHHHH.
""", "y:#f0d49c h:#c89050 H:#94602e ")
sign("sign_carpenter", """
.bb....hh.
bbbb..hh..
.bbbbhh...
...bhh....
..hhbbb...
.hh..bbbb.
hh....bbb.
h......bb.
""")

# ---- trees. Several shapes each; the Variant of the Look picks one. The trunk stands at the lower edge of the picture.
SECTION[0] = "town_trees"
SUMMER = {"oak": "#3c4c34 #50633c #677c47 #839657 #a2b06c", "birch": "#4c5a38 #66783f #83954e #a3b062 #c4cc82", "pine": "#2e4238 #3d5846 #4f6e54 #688866 #8ba380", "bush": "#42523a #586b42 #71854f #8c9e60 #aab878"}
AUTUMN = {"oak": "#603628 #8a4a2e #b06838 #cc8a4a #e4ae68", "birch": "#6c5028 #987030 #c0953c #dab654 #f0d480", "bush": "#5c382c #844a34 #a86a40 #c48c54 #dcae74"}
SNOW = "#8c98ac #b0bccb #d0d9e2 #e8edf2 #fbfcfd"


def leafy(w, h, blobs, colors, seed, snow=0.0):
    """A crown made of clumps of leaves. Clumps further down lie in front; each is lit from the top left and ragged at its edge."""
    r = np.random.default_rng(seed)
    cs, ws = [rgb(c) for c in colors.split()], [rgb(c) for c in SNOW.split()]
    a = np.zeros((h, w, 4))
    for bx, by, rx, ry in sorted(blobs, key=lambda b: b[1]):
        rough = r.uniform(-.13, .13, 24)
        for y in range(h):
            for x in range(w):
                dx, dy = (x - bx) / rx, (y - by) / ry
                edge = 1 + rough[int((math.atan2(dy, dx) + math.pi) / math.tau * 23.9)]
                d = math.hypot(dx, dy)
                if d > edge: continue
                v = 2.1 - dx * .9 - dy * 1.25 + r.normal(0, .34)
                if d > edge - .2 and dy > .1: v -= 1.1
                if (x * 3 + y * 5 + int(bx)) % 7 == 0: v += .7
                k = int(np.clip(round(v), 0, 4))
                a[y, x] = (*(ws if snow and v > 3.4 - snow * 2 and dy < .25 else cs)[k], 255)
    solid = a[..., 3] > 0
    edge = np.zeros_like(solid)
    edge[1:] |= solid[:-1]; edge[:-1] |= solid[1:]; edge[:, 1:] |= solid[:, :-1]; edge[:, :-1] |= solid[:, 1:]
    a[edge & ~solid] = (*[int(c * .55) for c in cs[0]], 255)
    return a


def trunk(w, h, x, top, wide, colors, marks=None):
    a = np.zeros((h, w, 4))
    dark, mid, light = [rgb(c) for c in colors.split()]
    for y in range(top, h - 2):
        spread = 1 if y > h - 5 else 0
        for i in range(-spread - 1, wide + spread + 1):
            a[y, x + i] = (*(rgb("#33272a") if i in (-spread - 1, wide + spread) else light if i <= spread * -1 + wide * .3 else dark if i >= wide * .7 else mid), 255)
        if marks and y % 3 == 0: a[y, x + (y // 3) % wide] = (*rgb(marks), 255)
    a[h - 2, x - 1:x + wide + 1] = (*rgb("#33272a"), 255)
    return a


def ground_shadow(w, h, cx, cy, rx, ry):
    yy, xx = np.mgrid[0:h, 0:w]
    a = np.zeros((h, w, 4))
    a[((xx - cx) / rx) ** 2 + ((yy - cy) / ry) ** 2 < 1] = (*rgb("#241c24"), 66)
    return a


def bare(w, h, x, seed, bark, snow, length=8.5, white=False):
    """A tree without leaves: branches that fork, with snow on their upper side."""
    r = np.random.default_rng(seed)
    pts = []
    def grow(px_, py_, angle, n, depth):
        for _ in range(int(n)):
            px_ += math.cos(angle); py_ += math.sin(angle)
            pts.append((round(px_), round(py_), depth))
        if depth < 3:
            for s in ((-1, 1) if depth else (-1, 0, 1)): grow(px_, py_, angle + s * r.uniform(.5, .85) + r.uniform(-.1, .1), n * r.uniform(.68, .86), depth + 1)
    grow(x, h - 9, -math.pi / 2, length, 0)
    a = np.zeros((h, w, 4))
    dark, mid, light = [rgb(c) for c in bark.split()]
    inside = [(q, p, d) for q, p, d in pts if 0 <= q < w - 1 and 1 <= p < h]
    for q, p, d in inside:
        for i in range(2 if d < 2 else 1): a[p, q + i] = (*(light if i == 0 and d < 2 else mid if d < 3 else dark), 255)
    if snow:
        for q, p, d in inside:
            if a[p - 1, q, 3] == 0 and d and r.random() < .75: a[p - 1, q] = (*rgb("#eef2f6"), 255)
    return a


def tree(kind, season, seed):
    r = np.random.default_rng(seed)
    w, h = (32, 32) if kind == "oak" else (24, 32)
    c = w / 2 - .5
    out = ground_shadow(w, h, c + 2, h - 3, w * .36, 2.6)
    j = lambda s: r.uniform(-s, s)
    if kind == "pine":
        over(out, trunk(w, h, int(c - .5), h - 9, 3, "#4a362c #6a4e3c #84644c"), 0, 0)
        cols, layers_ = SUMMER["pine"], []
        for i in range(5):
            y, half = 5.6 + i * 4.5, 3 + i * 1.75 + j(.3)
            layers_ += [(c + j(.4), y, half * .75, 3.4), (c - half * .55, y + 1.7, half * .55, 2.3), (c + half * .55, y + 1.7, half * .55, 2.3)]
        over(out, leafy(w, h, layers_ + [(c, 2.4, 1.7, 2.4)], cols, seed, .75 if season == "winter" else 0), 0, 0)
        return out
    bark = ("#8c8880 #c4c0b6 #ece8de", "#3c3434") if kind == "birch" else ("#4c382e #6e5340 #8c6c52", None)
    over(out, trunk(w, h, int(c - (.5 if kind == "birch" else 1)), h - 14, 3 if kind == "birch" else 4, bark[0], bark[1]), 0, 0)
    if season == "winter":
        over(out, bare(w, h, int(c), seed, bark[0] if kind != "birch" else "#7c766e #a8a298 #dcd8ce", True, 7.4 if kind == "birch" else 9), 0, 0)
        return out
    cols = (AUTUMN if season == "autumn" else SUMMER)[kind]
    if kind == "oak": blobs = [(c + j(1), 6.6 + j(.8), 7.6, 5.6), (c - 8 + j(1), 10.6 + j(1), 6.2, 5.2), (c + 8 + j(1), 10 + j(1), 6.2, 5.2), (c - 4 + j(1), 14 + j(.8), 6.4, 4.8), (c + 5 + j(1), 14.6 + j(.8), 6.6, 4.8), (c + j(2), 9.6, 6, 4.6), (c - 10 + j(.6), 15.4 + j(.6), 4, 3.4), (c + 10.4 + j(.6), 15 + j(.6), 4, 3.4)]
    else: blobs = [(c + j(.6), 5.4, 4.8, 4.6), (c - 3.8 + j(.6), 9.8 + j(.7), 4.6, 4.2), (c + 4 + j(.6), 10.4 + j(.7), 4.6, 4.2), (c - 2 + j(.8), 14.6, 5.2, 4), (c + 3.6 + j(.8), 16, 4.4, 3.6), (c - 5.4 + j(.5), 15.4, 3, 2.8)]
    crown = leafy(w, h, blobs, cols, seed)
    if season == "autumn":                                  # gaps in the crown and fallen leaves
        for _ in range(9): crown[int(r.integers(4, 18)), int(r.integers(4, w - 4)), 3] = 0
        for _ in range(9): out[int(r.integers(h - 5, h)), int(r.integers(3, w - 3))] = (*rgb(cols.split()[int(r.integers(2, 5))]), 255)
    over(out, crown, 0, 0)
    return out


for kind, seasons in (("oak", ("", "autumn", "winter")), ("birch", ("", "autumn", "winter")), ("pine", ("", "winter"))):
    for season in seasons: variants(f"prop_tree_{kind}" + (f"_{season}" if season else ""), [tree(kind, season, 700 + v * 13 + len(kind)) for v in range(4)])


def bush(season, seed):
    r = np.random.default_rng(seed)
    out = ground_shadow(20, 16, 11, 13, 8.6, 2.2)
    j = lambda s: r.uniform(-s, s)
    over(out, leafy(20, 16, [(9.5 + j(1), 6 + j(.5), 5, 4.2), (5.4 + j(.6), 9 + j(.4), 4.2, 3.8), (13.8 + j(.6), 8.8 + j(.4), 4.4, 3.8), (9.8 + j(1), 10.4, 4.6, 3)], (AUTUMN if season == "autumn" else SUMMER)["bush"], seed, .8 if season == "winter" else 0), 0, 0)
    for _ in range(5):
        x, y = int(r.integers(4, 16)), int(r.integers(4, 12))
        if season != "winter" and seed % 2 and out[y, x, 3] == 255: out[y, x] = (*rgb("#c06468" if season == "autumn" else ["#d8949c", "#ecdcc0", "#c06468"][int(r.integers(3))]), 255)
    return out


for season in ("", "autumn", "winter"): variants("prop_bush" + (f"_{season}" if season else ""), [bush(season, 800 + v) for v in range(4)])

# ---- smoke above a chimney: put the middle about one tile above it
SECTION[0] = "effects"
for f in range(4):
    a = np.zeros((32, 24, 4))
    yy, xx = np.mgrid[0:32, 0:24]
    for i in range(5):
        t = (i + f / 4) / 5
        x, y, rad = 11.5 + math.sin(t * 4 + 1) * 2.4 + t * 3, 29 - t * 27, 1.5 + t * 3.4
        for rr, tone, k in ((rad, "#a8a4a4", 165 * (1 - t) + 20), (rad * .66, "#ccc8c4", 180 * (1 - t) + 16)):
            m_ = np.hypot(xx - x, yy - y) < rr
            a[m_] = (*rgb(tone), k)
    add_rgb(f"fx_smoke_{f}", a)

# ---- animals of the town
SECTION[0] = "town_animals"
ANI = "F:coat f:coat+1 d:coat=1 l:coat=4 k:#241c24 o:#241c24 r:#c85048 R:#8c3438 y:#e4ac48 Y:#b47c30 p:#d8989c w:white=3 n:#3c2c2c c:#b84848 g:gold=4 0:#241c24@0.28~ "
def animal(id, art_): add(id, G(16).rows(0, 0, art_), ANI, outline="#33272a")
animal("chicken", """
................
................
................
.........rr.....
........rlll....
........lllol...
...l....llllyy..
..lll..lllrr....
..lllFFFFll.....
...lFdddFFl.....
...FFFdFFFl.....
....FFFFFl......
.....F.FF.......
.....y..y.......
....yy.yy0000...
................
""")
animal("dog", """
................
................
................
..F.......FFF...
.FF......dFFFF..
.F.......dFFoFF.
.F.......dFFFFFn
.FF.....cccFFF..
..FFFFFFFgcl....
..FFFFFFFFll....
..FFFFFFFFll....
..FdFlllFFl.....
..FF.F..FF.F....
..F..F..F..F....
..FF.FF.FF.FF...
...0000000000...
""")
animal("cat", """
................
................
................
.FF......F..F...
F.F......FFFF...
F........FFFFF..
F.......FFoFoF..
FF......FFFpF...
.FFdFFdFFFlFF...
.FFFdFFdFFll....
..FFFFFFFFl.....
..FFFlllFF......
..FF.F..FF.F....
..F..F..F..F....
..FF.FF.FF.FF...
...000000000....
""")


# ================================================================ last forms, and side roads on the way there
SECTION[0] = "high_forms"


def sparks(g, art_, *pts):
    for x, y in pts: g.rows(x, y, art_)
    return g


# ---- bears
g = G(24); ursine(g, .85, 0, 1.6)                           # a hill that has decided to be a bear, or the other way round
g.swap("F", "m", lambda x, y: y < 11 + (x * 7 % 3)).swap("G", "m", lambda x, y: y < 12 + (x * 5 % 3)).swap("H", "m", lambda x, y: y < 8)
g.dots("M", (4, 10), (7, 8), (11, 7), (14, 5), (9, 10), (17, 7)).dots("V", (6, 12), (12, 11), (15, 10)).path("m", (3, 15), (3, 18)).path("m", (8, 14), (8, 17)).path("m", (13, 13), (13, 15))
g.rect(6, 4, 1, 4, "w").rows(4, 2, ".RRR.\nRRwRR").rect(11, 3, 1, 3, "w").rows(10, 1, "RR.\nRwR").dots("y", (14, 8), (4, 12)).path("v", (9, 6), (8, 3)).path("v", (15, 4), (16, 1)).dots("M", (8, 2), (16, 0), (17, 2))
add("moss_bear", g, coat("fur").replace("w:white=4", "w:bone=4"))

g = G(28)                                                   # rears up and claps
g.tube("D", [(10, 20), (8.6, 25)], 3, 2.6).tube("D", [(17, 20), (18.4, 25)], 3, 2.6).rect(5, 25, 7, 2, "D").rect(16, 25, 7, 2, "D")
g.ell(13.5, 17, 7.4, 8, "F").ell(13.5, 18.4, 4.6, 5.8, "L")
g.twin(lambda t: t.tube("G", [(7.6, 12), (3, 10), (4, 4)], 2.9, 2.6).ell(4.4, 3.4, 2.7, 2.4, "G").dots("w", (2, 0), (4, 0), (6, 0)))
g.twin(lambda t: t.ell(9.2, 4.8, 1.7, 1.7, "H").px(9, 5, "e")); front(g, lambda t: t.ell(13.5, 8, 5, 4.6, "H")); g.ell(13.5, 10, 3, 2.4, "l").rect(13, 8, 2, 1, "n").dots("E", (11, 6), (16, 6)).dots("k", (10, 6), (17, 6), (11, 5), (16, 5)).rect(12, 10, 4, 2, "m").dots("w", (12, 10), (15, 10))
g.twin(lambda t: t.path("E", (1, 7), (3, 9), (1, 11), (4, 14)).path("a", (7, 0), (9, 1), (8, 3))).path("E", (10, 15), (13, 17), (12, 20), (16, 23)).dots("x", (13, 17), (3, 9), (24, 9))
add("thunderpaw", g, BEAR)

g = G(40)                                                   # sits like an old man in front of a stove, and it is snowing
g.twin(lambda t: t.poly([(9, 12), (0, 26), (1, 39), (12, 39)], "D"))
g.ell(19.5, 26, 14.6, 13.6, "F").rect(5, 34, 30, 5, "F").ell(19.5, 27, 9, 10.6, "L")
g.twin(lambda t: t.ell(8, 35.6, 6.6, 3.6, "G").dots("a", (3, 38), (6, 38), (9, 38)).tube("G", [(8.6, 19), (5, 25), (10, 29)], 4.4, 3.4).dots("a", (11, 31), (13, 30), (14, 28)))
g.twin(lambda t: t.ell(11.4, 6, 2.8, 2.8, "H").ell(11.6, 6.4, 1.4, 1.4, "e")).ell(19.5, 12, 9.4, 8, "H").ell(19.5, 15, 4.6, 3.4, "L").rect(18, 12, 4, 2, "n")
g.twin(lambda t: t.path("d", (13, 9), (16, 9)).path("k", (14, 11), (16, 11)))
front(g, lambda t: t.poly([(12, 17), (27, 17), (25, 25), (22, 24), (20, 31), (17, 25), (14, 26)], "x"))
for x, y, h in ((14, 25, 4), (17, 25, 6), (20, 30, 5), (23, 24, 5), (26, 21, 4)): g.path("a", (x, y), (x, y + h)).px(x, y + h, "E")
for x, y, h, l in ((13, 5, 6, -3), (17, 4, 8, -1), (22, 4, 8, 1), (26, 5, 6, 3)): crystal(g, x, y + 1, h, 1.5, l, "a", "b", "E")
g.dots("x", (2, 4), (6, 12), (35, 7), (38, 17), (1, 20), (33, 1), (4, 1), (37, 26), (30, 3), (9, 1), (2, 13), (36, 12))
add("old_winter", g, BEAR.replace(":fur", ":white").replace("n:#1f1a29", "n:#2c3450"))

# ---- deer
g = G(24); deer(g, .84, .4, 4.6)
for x, y, h, l in ((4, 12, 4, -2), (6, 11, 5, -1), (8, 11, 5, -1), (10, 11, 5, 0), (12, 10, 4, -1)): g.path("t", (x, y), (x + l, y - h)).px(x + l, y - h, "b")
g.path("v", (3, 15), (6, 13), (9, 16), (12, 13)).dots("m", (4, 14), (7, 14), (10, 15), (12, 12)).dots("r", (5, 13), (9, 15), (11, 14))
for s in ((14, 9, 10, 4), (15, 9, 18, 3)): g.path("t", s[:2], s[2:])
g.path("t", (12, 6), (8, 6)).path("t", (11, 5), (12, 1)).path("t", (17, 5), (21, 5)).path("t", (18, 3), (17, 0)).path("t", (18, 4), (22, 1)).dots("r", (12, 1), (8, 5), (22, 0)).dots("m", (10, 3), (20, 4), (17, 1), (9, 7))
add("thorn_buck", g, DEE.replace("t:tan", "t:wood=3"))

g = G(28); deer(g, 1.06, .6, 4.6)                           # it only shows itself to those who are lost already
g.poly([(17, 11), (12, 16), (13, 20), (16, 18)], "u").poly([(4, 17), (0, 20), (1, 26), (5, 22)], "u")
front(g, lambda t: t.path("E", (18, 8), (14, 5), (14, 1)).path("E", (14, 5), (10, 4), (9, 0)).path("E", (20, 8), (22, 4), (20, 0)).path("E", (22, 4), (26, 4), (27, 1)))
for x, y in ((14, 0), (9, 0), (20, 0), (26, 1)): g.ell(x, y, 1.7, 1.5, "q").px(x, y, "x")
g.swap("n", "a").dots("E", (20, 10), (20, 11)).path("U", (2, 27), (9, 26), (17, 27), (25, 26)).dots("q", (1, 9), (25, 14), (6, 6), (23, 21), (11, 24), (20, 24)).dots("E", (6, 20), (9, 19), (12, 20))
add("pale_hart", g, DEE.replace(":deerhide", ":white"))

g = G(40)                                                   # carries the sun between its antlers, and is careful with it
for i in range(16):
    a = math.pi * i / 8
    g.path("q", (round(25 + 9 * math.cos(a)), round(9 + 9 * math.sin(a))), (round(25 + 13 * math.cos(a)), round(9 + 13 * math.sin(a))))
g.ell(25, 8.6, 7.4, 7.4, "O").ell(25, 8.6, 5.6, 5.6, "o").ell(25, 8.6, 3.4, 3.4, "x")
deer(g, 1.4, 1.4, 8.6)
front(g, lambda t: (t.tube("g", [(24, 16), (17, 12), (14, 5), (16, 0)], 1.2, .6), t.tube("g", [(26, 16), (33, 12), (36, 5), (34, 0)], 1.2, .6)))
g.path("g", (16, 11), (11, 11), (9, 8)).path("g", (14, 7), (10, 4)).path("g", (14, 5), (18, 2)).path("g", (34, 11), (39, 11)).path("g", (36, 7), (39, 4)).path("g", (36, 4), (32, 2)).dots("o", (9, 7), (10, 3), (16, 0), (34, 0), (39, 10), (39, 3))
g.poly([(20, 22), (12, 22), (10, 26), (15, 25), (18, 29), (21, 26)], "y").path("G", (12, 23), (18, 26)).path("y", (6, 24), (9, 26)).path("y", (8, 22), (12, 23))
for x in (7, 11, 19, 22): g.dots("M", (x, 38), (x + 2, 37), (x + 1, 39)).px(x + 1, 38, "m")
g.dots("e", (6, 37), (15, 38), (24, 37)).dots("x", (27, 18), (4, 30), (31, 24), (2, 18), (35, 30), (13, 32))
add("first_morning", g, DEE.replace(":deerhide", ":linen") + "G:gold=1 ")

# ---- foxes
g = G(24); vulpine(g, .96, .6, 1.6)                         # a thief with good taste
g.swap("F", "K").swap("G", "K").swap("D", "K").swap("H", "K").swap("T", "K").ell(9, 15.6, 3.6, 1.8, "w", only="K")
g.path("y", (15, 14), (17, 16)).dots("y", (16, 17), (17, 16)).px(16, 18, "r").rows(20, 11, "yy.\ny.y\n.yy").dots("E", (22, 14)).dots("y", (3, 8), (4, 12), (2, 5)).path("y", (6, 10), (6, 13)).px(6, 14, "y").px(5, 14, "y").dots("y", (19, 9))
add("magpie_fox", g, FOX + "K:dark ")

g = G(28)                                                   # walks upright, and the face is not the face
brush(g, [(11, 22), (4, 24), (1.6, 17), (5, 11)], 3.6)
brush(g, [(10, 23), (5, 27), (1, 26), (0, 22)], 2)
g.poly([(12, 13), (8, 26), (20, 26), (18, 13)], "c").poly([(14, 14), (12, 26), (17, 26), (16, 14)], "C").rect(9, 19, 10, 2, "R").tube("c", [(17, 14), (21, 16), (20, 19)], 1.8, 1.8).ell(20, 20, 1.3, 1.3, "n").rect(10, 26, 3, 1, "n").rect(15, 26, 3, 1, "n")
g.poly([(9, 7), (9, 0), (13, 4)], "H").poly([(17, 4), (21, 0), (21, 7)], "H").poly([(10, 5), (10, 2), (12, 4)], "k").poly([(18, 4), (20, 2), (20, 5)], "k").ell(15, 8.6, 6, 5.2, "H")
front(g, lambda t: t.poly([(10, 5), (20, 5), (20, 10), (15.4, 15.4), (10, 10)], "x"))
g.path("k", (11, 8), (13, 9)).path("k", (17, 9), (19, 8)).path("r", (11, 6), (13, 7)).path("r", (19, 6), (17, 7)).dots("r", (15, 11), (15, 12), (11, 10), (19, 10)).path("k", (14, 14), (16, 14)).path("r", (8, 9), (6, 11), (7, 14)).path("r", (22, 9), (23, 12))
add("masked_fox", g, FOX, hand=[20, 20])

g = G(40)                                                   # it has given all nine away; the flames are receipts
for i in range(9):
    a = math.pi * (.94 + i * .1375)
    x, y = 19.5 + 17 * math.cos(a), 21 + 18 * math.sin(a)
    g.ell(x, y, 2.6, 2.8, "q").poly([(x - 2, y + 1), (x - .6, y - 4), (x + .8, y - 1.4), (x + 1.8, y - 2.6), (x + 2, y + 1), (x, y + 2.6)], "a").px(round(x), round(y), "x").px(round(x), round(y) - 1, "E")
g.ell(17, 33, 9.4, 5.6, "F").tube("G", [(12, 31), (10, 36), (15, 38)], 3.6, 1.8)
g.poly([(15, 18), (12, 32), (16, 38), (24, 38), (25, 28), (23, 18)], "F").poly([(19, 20), (17, 30), (20, 35), (24, 29), (23, 20)], "l").tube("F", [(20, 32), (20, 38)], 1.9, 1.5).tube("H", [(24, 31), (24, 38)], 1.8, 1.4).rect(19, 38, 4, 1, "l").rect(23, 38, 4, 1, "l")
g.poly([(16, 12), (15, 1), (21, 8)], "D").poly([(21, 9), (24, 0), (27, 10)], "H").poly([(22, 8), (24, 3), (25.6, 9)], "p").ell(21, 13, 5.6, 5, "H").poly([(23, 10), (32, 15), (24, 18)], "H").poly([(21, 15), (31, 15.6), (24, 19)], "l").dots("k", (31, 15), (30, 15)).path("r", (23, 12), (26, 12)).px(25, 13, "r").path("k", (23, 13), (24, 13))
g.rows(20, 8, ".r.\nrxr\n.r.").path("g", (16, 21), (20, 24), (24, 21)).ell(20.5, 25, 1.4, 1.5, "g").px(20, 25, "x")
add("fox_of_no_tails", g, FOX.replace(":foxfur", ":white").replace("l:white+1", "l:white=4").replace("E:element=4 a:element=3", "E:soul=4 a:soul=3").replace("q:element", "q:soul"))

# ---- mantises
g = G(24)                                                   # a flower, except for the arms
g.poly([(9, 15), (0, 12), (2, 18), (8, 19)], "B").poly([(9, 14), (1, 5), (8, 8), (11, 12)], "A").poly([(8, 17), (2, 22), (9, 21), (11, 18)], "A").poly([(11, 12), (9, 3), (14, 8), (14, 12)], "B")
mantis(g, .94, 1.4, 1.6)
g.poly([(6, 17), (1, 15), (4, 19)], "A").poly([(9, 21), (6, 23), (12, 22)], "B").ell(8, 16, 2, 1.6, "y").dots("Y", (8, 16), (7, 15)).twin(lambda t: t).dots("A", (13, 12), (12, 11), (14, 13)).poly([(19, 7), (23, 5), (22, 13), (19, 15)], "A").path("B", (20, 13), (22, 6))
add("blossom_mantis", g, INS.replace("A:beetle", "A:pink=4") + "B:pink=3 ")

g = G(28)                                                   # carries the arms like two scythes
g.poly([(12, 11), (5, 18), (3, 27), (17, 27), (17, 12)], "R").poly([(10, 14), (6, 26), (9, 26), (12, 16)], "0")
mantis(g, 1.08, 1, 2, blade="b")
for s, (x, y) in ((1, (20, 14)), (-1, (12, 13))):
    front(g, lambda t: t.path("P", (x, y), (x + 3 * s, y - 6)).path("P", (x + 1, y), (x + 1 + 3 * s, y - 6)))
front(g, lambda t: t.poly([(21, 8), (25, 3), (21, -1), (11, 0), (20, 2.6), (22, 5)], "t").poly([(9, 8), (3, 5), (0, 14), (3, 20), (3.4, 12), (6, 8.4)], "t"))
g.path("T", (12, 0), (20, 1), (23, 4)).path("T", (1, 14), (3, 7), (7, 7)).dots("r", (17, 6), (20, 6)).dots("m", (3, 20), (2, 17))
add("red_harvester", g, INS.replace("P:mantis p:mantis+1 Q:mantis=1 J:mantis-1", "P:mantis p:mantis+1 Q:mantis=1 J:mantis-1"))

g = G(40)                                                   # sits. The blades stand behind it, where it left them
for i in range(9):
    a = math.pi * (1.0 + i * .125); c_, s_ = math.cos(a), math.sin(a)
    x0, y0, x1, y1 = 19.5 + 8 * c_, 19 + 8 * s_, 19.5 + 19.4 * c_, 19 + 18.6 * s_
    g.poly([(x0 - s_ * 1.5, y0 + c_ * 1.5), (x0 + (x1 - x0) * .6 - s_ * 2, y0 + (y1 - y0) * .6 + c_ * 2), (x1, y1), (x0 + s_ * 1.2, y0 - c_ * 1.2)], "t").px(round(19.5 + 10 * c_), round(19 + 10 * s_), "g")
g.ell(19.5, 35, 17, 4, "q")
front(g, lambda t: t.twin(lambda u: u.tube("P", [(16, 31), (6, 30), (7, 35), (18, 35.6)], 2, 1.5)))
front(g, lambda t: t.poly([(15, 18), (12.6, 32), (26.4, 32), (24, 18)], "c"))
g.poly([(18, 17), (19.5, 25), (21.4, 17)], "P").path("g", (16, 18), (19, 26)).path("g", (23, 18), (20, 26)).rect(13, 30, 14, 2, "g")
front(g, lambda t: t.twin(lambda u: u.tube("P", [(15, 19), (10.4, 24), (17.4, 27.4)], 1.5, 1.1)))
g.ell(19.5, 26, 2, 2, "E").rect(19, 25, 2, 2, "x")
front(g, lambda t: t.poly([(11.6, 7), (27.8, 7), (22, 16.6), (17, 16.6)], "P"))
g.twin(lambda t: t.path("k", (13, 9), (15, 10), (16, 9)).path("a", (17, 6), (14, 2), (10, 1))).rows(18, 6, ".gg.\ngEEg\n.gg.").path("Q", (19, 14), (20, 14))
add("empty_hand", g, INS)

# ---- centipedes
g = G(28)                                                   # one can watch its lunch travel
row = centipede(g, lambda t: (4 + 18.6 * t, 13 - 8 * math.sin(t * 6.4 + .4)), 14, 2.1, 2.9, plate="Z", dark="Y", leg="a", reach=3)
for i, (x, y) in enumerate(row[:-1]): g.px(round(x - .8), round(y - .9), "x").px(round(x), round(y), "R" if i in (5, 6) else "E" if i % 3 == 0 else "n")
g.ell(row[-1][0], row[-1][1], 3.6, 3.2, "Z").ell(row[-1][0], row[-1][1], 1.8, 1.6, "e"); fangs(g, round(row[-1][0]), round(row[-1][1]), "x"); g.dots("x", (3, 5), (24, 5), (9, 24), (15, 2))
add("glass_centipede", g, CEN.replace("a:dark=3", "a:mana=3") + "Z:mana=4@0.85 Y:mana=1@0.9 n:mana=3 ")

g = G(28)                                                   # every joint is a little oven door
row = centipede(g, lambda t: (3.6 + 17 * t, 14.4 - 8 * math.sin(t * 5.2 + .9)), 12, 2.5, 3.4, plate="S", leg="l", reach=2.4)
for x, y in row[:-1]: g.rect(round(x) - 1, round(y), 3, 1, "O").px(round(x), round(y), "o").px(round(x), round(y) + 1, "f")
hx, hy = round(row[-1][0]), round(row[-1][1])
g.ell(hx, hy, 4.4, 4, "S").path("O", (hx - 2, hy + 1), (hx + 3, hy + 1)).path("o", (hx - 1, hy + 1), (hx + 2, hy + 1)).dots("o", (hx, hy - 1), (hx + 2, hy - 1)).path("a", (hx + 1, hy - 4), (hx + 2, hy - 7)).path("a", (hx + 3, hy - 3), (hx + 5, hy - 6)).path("m", (hx + 3, hy + 3), (hx + 4, hy + 6)).path("m", (hx, hy + 4), (hx + 1, hy + 7))
g.dots("f", (2, 3), (25, 4), (13, 1), (26, 26), (3, 25)).dots("O", (17, 25), (8, 1), (13, 25))
add("kiln_crawler", g, CEN + "S:earth o:flame=4 O:flame=3 f:flame=2~ ")

g = G(40)                                                   # a spiral, paved
way = lambda t: (19.5 + (17 - 11 * t) * math.cos(math.pi * (3.5 * t + .3)), 20 + (16.6 - 10.6 * t) * math.sin(math.pi * (3.5 * t + .3)))
row = [way((i / 33) ** .86) for i in range(34)]
for i, (x, y) in enumerate(row[:-1]):
    ux, uy = row[i + 1][0] - x, row[i + 1][1] - y; d = math.hypot(ux, uy); ux, uy = ux / d, uy / d
    for s in (-1, 1): g.path("L", (round(x), round(y)), (round(x - uy * s * 3.6 - ux), round(y + ux * s * 3.6 - uy)))
for i, (x, y) in enumerate(row[:-1]):
    c_ = "OZ"[i % 2]
    g.ell(x, y, 2.5, 2.5, "s").ell(x + .2, y - .1, 1.9, 1.9, c_).px(round(x - .6), round(y - .8), "X")
    if i % 6 == 2: g.dots("E", (round(x), round(y)))
    if i % 5 == 0: g.dots("p", (round(x) + 1, round(y) + 1), (round(x), round(y) + 1))
front(g, lambda t: t.ell(19.5, 20, 4.8, 4.6, "S"))
g.path("h", (16, 17), (19, 16), (22, 17)).dots("E", (17, 19), (18, 19), (21, 19), (22, 19)).rect(18, 22, 4, 1, "k").path("b", (16, 23), (16, 26), (18, 27)).path("b", (23, 23), (23, 26), (21, 27)).path("a", (17, 15), (15, 12)).path("a", (22, 15), (24, 12))
add("endless_road", g, CEN + "O:stone Z:stone+1 X:stone=4 S:centipede p:green=2 E:ember=4 L:dark=2 ")

# ---- mimics
g = G(20); g.rows(3, 2, """
....WWWWWW....
..WWVWWVWWVW..
.iiiiiiiiiiii.
.WVWWVWWVWWVW.
WWVWWVWWVWWVWW
WWVWWVggVWWVWW
BBBBBBggBBBBBB
WWVWWVkgVWWVWW
WWVWWVWWVWWVWW
.WVWWVWWVWWVW.
.iiiiiiiiiiii.
..WVWWVWWVWV..
...WWWWWWWW...
.....G..G.....
""").rows(8, 14, "ss\n.s")
add("thirsty_barrel", g, MIM)
g = G(24)
g.rows(4, 1, """
......WWWW......
...WWWWVWWWWW...
..iiiiiiiiiiii..
.WVyyWWVWWyyVWW.
.WVyoWWVWWyoVWW.
.WVWWWWVWWWWVWW.
BtBtBtBtBtBtBtBB
.kkkkkkkkkkkkkk.
.nnnnppppppnnnn.
.kknprrrrrrpnkk.
BtBttprrrrptBtBB
.WVWWVprrrpWVWW.
.WVWWVWprrpWVWW.
.WVWWVWWprrpVWW.
..iiiiiiiprri...
...WVWWVWWprp...
....WWWWWWWprp..
""").path("p", (15, 17), (18, 20), (21, 19)).dots("s", (13, 17), (9, 14), (6, 15), (9, 16), (12, 20), (11, 21), (13, 21), (12, 22)).path("P", (4, 9), (1, 12), (2, 16)).path("P", (19, 9), (22, 7), (22, 3))
add("thirsty_barrel_open", g, MIM)

g = G(28)
g.rect(8, 2, 12, 20, "k").poly([(8, 3), (1, 6), (1, 25), (8, 22)], "W").poly([(20, 3), (27, 6), (27, 25), (20, 22)], "W").poly([(6, 6), (3, 7.4), (3, 13), (6, 12)], "V").poly([(6, 14), (3, 15), (3, 22), (6, 20)], "V").poly([(22, 6), (25, 7.4), (25, 13), (22, 12)], "V").poly([(22, 14), (25, 15), (25, 22), (22, 20)], "V")
g.rect(7, 1, 14, 2, "B").rows(11, -1, "g.gg.g\n.gggg.").rect(7, 22, 14, 3, "W").rect(9, 23, 10, 1, "V").rect(7, 25, 3, 2, "w").rect(18, 25, 3, 2, "w")
g.poly([(9, 5), (12, 5), (12, 15), (9, 17)], "c").poly([(16, 5), (18.6, 5), (18.6, 16), (16, 14)], "R").path("i", (8, 4), (19, 4)).dots("y", (13, 7), (15, 7), (13, 8), (15, 8)).dots("o", (13, 8), (15, 8))
for y in (5, 8, 11, 14, 17, 20): g.dots("t", (7, y), (8, y), (19, y), (20, y))
g.tube("p", [(14, 13), (14, 19), (16, 24), (21, 26)], 1.8, 1.1).path("r", (14, 14), (14, 19), (16, 24), (20, 26)).path("t", (9, 21), (9, 20)).dots("t", (11, 21), (13, 21), (16, 21), (18, 21))
add("walking_wardrobe", g, MIM + "c:cloth ")

g = G(32)                                                   # a door in a wall that has no other side
g.rect(3, 6, 26, 25, "S").poly([(3, 7), (7, 1), (24, 1), (28.6, 7)], "S")
for y in range(3, 31, 4):
    for x in range(3 + (y // 4 % 2) * 3, 29, 6): g.path("z", (x, y), (x, y + 2))
    g.path("z", (3, y + 3), (28, y + 3))
g.ell(15.5, 14, 9.6, 10, "k").rect(6, 14, 20, 17, "k").rect(7, 26, 18, 5, "n")
for i in range(7):
    a = math.pi * (1.06 + i * .147); x, y = 15.5 + 9.4 * math.cos(a), 14 + 9.8 * math.sin(a)
    g.poly([(x - 1.6, y), (x + 1.6, y), (x + (15.5 - x) * .35, y + (17 - y) * .42)], "t")
for y in (17, 21, 25): g.poly([(6, y - 1.6), (6, y + 1.8), (10, y)], "t").poly([(25.6, y - 1.6), (25.6, y + 1.8), (21.6, y)], "t")
g.poly([(12, 30), (12, 25), (15.5, 21), (19, 25), (20, 31), (12, 31)], "p").path("r", (15, 23), (15, 30)).path("r", (16, 23), (17, 30)).dots("y", (10, 12), (11, 12), (20, 12), (21, 12), (10, 13), (21, 13)).dots("o", (11, 13), (20, 13))
g.rect(1, 12, 1, 9, "V").poly([(-.4, 12), (3.4, 12), (1.6, 7)], "f").px(1, 10, "F").rect(30, 12, 1, 9, "V").poly([(28.6, 12), (31.8, 12), (30, 7)], "f").px(30, 10, "F").dots("h", (5, 29), (4, 28), (27, 27), (6, 3), (22, 2), (26, 6)).rows(13, 0, "gggggg\ngkgkgg")
add("dead_end", g, MIM + "S:stone z:stone=1 f:flame=3 F:flame=4 h:green=2 ")

g = G(40)                                                   # warm light, soft beds, no survivors
g.rect(28, 1, 4, 8, "z").dots("S", (29, 2), (30, 4), (28, 6)).rows(27, -1, "u.uu\n.uu.")
g.poly([(0, 16), (7, 4), (32, 4), (39.6, 16)], "R")
for y in range(6, 16, 3): g.path("n", (0 + (16 - y) // 2, y), (39 - (16 - y) // 2, y))
for i, x in enumerate(range(5, 36, 4)): g.dots("n", (x, 7), (x + 2, 10), (x, 13))
g.path("r", (7, 4), (32, 4)).rect(3, 16, 34, 20, "L").rect(3, 16, 34, 1, "V")
for x in (3, 12, 27, 36): g.rect(x, 16, 1, 20, "V")
g.rect(3, 24, 34, 1, "V").path("V", (4, 34), (11, 25)).path("V", (35, 34), (28, 25))
for x in (5, 29): g.rect(x, 18, 6, 5, "V").rect(x + 1, 19, 4, 3, "F").rect(x + 2, 19, 2, 3, "o").px(x + 2, 19, "x")
g.rect(14, 9, 12, 6, "V").rect(15, 10, 10, 4, "F").rect(19, 10, 2, 4, "o").px(19, 10, "x").poly([(12, 9.6), (20, 4), (27.6, 9.6)], "R")
g.rect(13, 19, 14, 17, "k").ell(19.5, 19, 7, 3.4, "k").rect(14, 31, 12, 5, "n")
for x in (13, 16, 19, 22, 25): g.poly([(x - 1, 17), (x + 1.8, 17), (x + .4, 23)], "t")
for x in (14, 17.4, 21, 24.4): g.poly([(x - 1.4, 36), (x + 1.4, 36), (x, 31.6)], "t")
for y in (24, 28): g.poly([(13, y - 1.4), (13, y + 1.6), (16, y)], "t").poly([(26.6, y - 1.4), (26.6, y + 1.6), (23.6, y)], "t")
front(g, lambda t: t.poly([(17, 27), (23, 27), (24, 34), (30, 39.6), (11, 39.6), (16, 34)], "p"))
g.path("r", (20, 28), (20, 35), (21, 39)).path("P", (17, 36), (15, 39)).path("P", (24, 36), (26, 39))
g.rect(33, 24, 6, 1, "V").rect(35, 25, 5, 5, "W").rows(35, 26, ".g.g\nggg.\n.g..").rect(0, 36, 12, 2, "z").rect(28, 36, 12, 2, "z").dots("m", (1, 35), (3, 35), (36, 35), (38, 35), (6, 23), (31, 23)).dots("q", (12, 26), (27, 26))
add("friendly_inn", g, MIM + "L:linen S:stone z:stone=2 F:flame=4 m:green=2 u:white=3@0.4~ q:flame=4@0.4~ 0:#1d1a24 ")

# ---- spiders
g = G(24)                                                   # the floor has hinges
g.ell(11.5, 17, 11.4, 6, "O").ell(11.5, 17, 9, 4.4, "k")
g.twin(lambda t: t.path("L", (9, 14), (5, 11), (2, 17)).path("L", (9, 15), (4, 14), (3, 20)).path("L", (10, 16), (7, 16), (6, 22)).dots("J", (5, 11), (4, 14)))
g.ell(11.5, 15.4, 4.4, 3.8, "H").dots("r", (9, 13), (10, 12), (13, 12), (14, 13), (10, 14), (13, 14)).path("w", (10, 18), (10, 20)).path("w", (13, 18), (13, 20))
front(g, lambda t: t.ell(11.5, 5.6, 9.6, 4.8, "O"))
g.ell(11.5, 4.6, 7.4, 3, "m").dots("M", (7, 4), (10, 3), (14, 5), (16, 4)).dots("Q", (3, 7), (6, 9), (17, 9), (20, 7), (12, 10)).path("W", (4, 10), (3, 13)).path("W", (19, 10), (20, 13)).dots("Q", (1, 18), (21, 19), (8, 22), (15, 22))
add("trapdoor_spider", g, SPI.replace(":shade", ":fur").replace("m:bone=3 M:bone=4", "m:green=2 M:green=3") + "O:earth Q:earth=4 ")

g = G(28)                                                   # in mourning, eleven times
spider_legs(g, 13.5, 14, 13.2, c="k", joint="J", lift=1.1); spider_legs(g, 13.5, 15, 12.2, c="L", joint="J", lift=1.1)
g.ell(13.5, 19.6, 6, 6.6, "K").ell(13.5, 11, 3.4, 3.2, "K").rows(11, 16, "RRRRRR\n.RrrR.\n..RR..\n..RR..\n.RrrR.\nRRRRRR")
g.poly([(7, 12), (13.5, 3), (20, 12), (17, 10), (13.5, 8), (10, 10)], "v").poly([(7, 12), (4, 20), (9, 15), (10, 10)], "v").poly([(20, 12), (23, 20), (18, 15), (17, 10)], "v").path("V", (13, 3), (8, 11), (5, 18)).path("V", (14, 3), (19, 11), (22, 18))
g.dots("r", (12, 11), (15, 11), (11, 10), (16, 10)).dots("w", (12, 14), (15, 14)).rows(12, 3, ".rr.\nrRRr\n.rr.").dots("g", (3, 9), (24, 9), (13, 25))
add("grey_widow", g, SPI.replace("L:shade=2 J:shade=3", "L:shade=1 J:white=3") + "K:shade-1 v:white=3@0.45 V:white=4@0.85 ")

g = G(40)                                                   # eight hands, one web, and everybody is in it
c = (19.5, 19.5)
for i in range(12):
    a = math.pi * i / 6; g.path("W", (20, 20), (round(19.5 + 21 * math.cos(a)), round(19.5 + 21 * math.sin(a))))
for r in (18.4, 13.6):
    p = [(round(19.5 + r * math.cos(math.pi * i / 6)), round(19.5 + r * math.sin(math.pi * i / 6))) for i in range(13)]; g.path("W", *p)
    g.dots("E" if r > 15 else "g", *p[::3])
for s in (-1, 1):
    for q in (((3, 13), (9, 6), (16, 9), (17, 14)), ((4, 16), (12, 13), (18, 18)), ((4, 19), (12, 20), (17, 28)), ((3, 21), (9, 26), (12, 36))): g.tube("L", [(19.5 + s * x, y) for x, y in q], 1.2, .7).px(round(19.5 + s * q[1][0]), q[1][1], "g")
g.ell(19.5, 28, 8, 8.6, "A").poly([(15, 23), (24, 23), (20.6, 28), (24, 33), (15, 33), (18.4, 28)], "0").poly([(16, 24), (23, 24), (19.6, 27.6)], "E").poly([(16, 32.6), (23, 32.6), (19.6, 29.6)], "E").rect(15, 23, 10, 1, "g").rect(15, 33, 10, 1, "g").rect(19, 27, 1, 3, "E")
front(g, lambda t: t.poly([(15, 12), (16, 21), (23, 21), (24, 12)], "c").twin(lambda u: u.tube("S", [(15, 12.6), (11, 15), (14, 18)], 1.3, 1)))
g.path("g", (15, 13), (19, 16), (20, 16), (24, 13)).path("E", (14, 18), (17, 19), (22, 19), (25, 18))
g.poly([(14, 3), (11, 15), (15, 16), (16, 5)], "h").poly([(25, 3), (28, 15), (24, 16), (23, 5)], "h")
front(g, lambda t: t.ell(19.5, 7, 4.4, 5, "S"))
g.poly([(14, 7), (15, 1), (24, 1), (25, 7), (19.5, 4)], "h").dots("k", (17, 8), (18, 8), (21, 8), (22, 8)).dots("E", (17, 6), (22, 6), (19, 5), (20, 5)).rows(13, -1, "g...gg...g..\ngg.gEEg.gg..\n.ggggggggg..".replace("g..\n", "g..\n")).path("c", (15, 10), (16, 11))
add("tomorrow_weaver", g, SPI.replace("A:shade H:shade L:shade=2", "A:white H:white L:white=2") + "S:snow_skin h:pale_hair c:shade W:gold=3@0.75~ ", hand=[25, 18])

# ---- moths
g = G(24)                                                   # wears what it once slept in
g.twin(lambda t: t.poly([(11, 9), (3, 6), (0, 12), (4, 14), (1, 19), (6, 20), (5, 23), (11, 22)], "W").path("w", (3, 8), (9, 12)).path("w", (2, 12), (9, 15)).path("w", (3, 18), (9, 18)).path("w", (6, 21), (10, 20)).path("x", (2, 9), (5, 7)))
g.ell(11.5, 14, 2.8, 6.6, "f").ell(11.5, 7.4, 3, 2.7, "f").ell(11.5, 10, 3.8, 1.8, "x").dots("k", (10, 7), (13, 7)).twin(lambda t: t.path("a", (10, 5), (8, 2), (5, 1)).dots("a", (8, 1), (6, 3), (6, 0), (7, 3)))
for y in (13, 16, 19): g.path("d", (10, y), (13, y))
add("silk_moth", g, INS.replace("W:white=4@0.62~", "W:linen").replace("w:white=3@0.45~", "w:linen=1"))

g = G(28); moth(g, 1.16, .2, .4, up="K", low="s", body="K")
g.twin(lambda t: t.path("L", (0, 4), (7, 5), (12, 9)).path("L", (1, 11), (7, 14)).ell(4.6, 9, 2, 2, "0").px(4, 9, "E").px(5, 9, "E").path("L", (6, 22), (10, 19)).dots("E", (1, 6), (7, 21)))
front(g, lambda t: t.rows(9, 11, ".bbbbbbbb.\nbbbbbbbbbb\nbbbbbbbbbb\nbkkkbbkkkb\nbkEkbbkEkb\nbkkkbbkkkb\nbbbbkkbbbb\n.bbbbbbbb.\n..bkbbkb..\n..bkbbkb.."))
g.dots("x", (10, 12), (11, 12)).dots("E", (12, 7), (15, 7))
add("skull_moth", g, INS + "E:soul=4 ")

g = G(40)                                                   # it flew into the flame, and the flame apologised
g.ell(19.5, 18, 19, 17, "q")
g.twin(lambda t: t.poly([(18, 14), (12, 4), (9, 7), (6, 0), (4, 6), (0, 3), (1, 11), (-.4, 17), (5, 18), (3, 23), (9, 22), (18, 22)], "f").poly([(18, 20), (9, 22), (4, 29), (8, 29), (6, 36), (11, 33), (13, 39), (16, 32), (18, 28)], "f")
       .poly([(18, 15), (12, 8), (8, 9), (5, 6), (4, 12), (4, 16), (9, 17), (18, 20)], "O").poly([(18, 22), (11, 24), (8, 28), (11, 30), (14, 34), (17, 28)], "O").poly([(18, 16), (12, 12), (8, 13), (10, 16), (18, 19)], "o").poly([(18, 23), (13, 25), (13, 29), (17, 27)], "o"))
front(g, lambda t: t.twin(lambda u: u.ell(8, 12.4, 2.6, 2.6, "K")).tube("K", [(19.5, 12), (19.5, 30)], 2.8, 1.2).ell(19.5, 10, 3.6, 3.2, "K"))
g.twin(lambda t: t.ell(8, 12.4, 1.4, 1.4, "o").px(8, 12, "x").path("K", (18, 7), (15, 3), (11, 1)).dots("o", (11, 1), (13, 3), (15, 1)).px(18, 10, "x"))
for y in (15, 18, 21, 24): g.path("O", (18, y), (21, y)).dots("o", (19, y), (20, y))
g.dots("o", (2, 30), (36, 31), (1, 25), (38, 24), (19, 35), (20, 38), (27, 1), (12, 0)).dots("f", (3, 34), (35, 36), (17, 1), (22, 3))
add("last_light", g, INS + "O:flame=3 o:flame=4 f:flame=2 q:flame=3@0.14~ ")

# ---- goblins
g = G(24); g.rows(3, 2, """
......iii.........
....LLLLLLLL......
...LLLLLLLLLL.....
G..LgggLLgggL..G..
GGGgEEEggEEEgGGG..
.GeGgggGGgggGeG...
...GGGGeGGGGG.....
....GwdddwdG......
...LLLGGGLLL......
..AALWWWWWLAA.....
.AAAWWgWWWWAAA....
.AA.WWWWWiW.AA....
.AA.WbbbbbW.AA....
.HH.WWWgWWW.HH....
....WWWWWWW.......
.....LL.LL........
.....LL.LL........
....bbb.bbb.......
""").rows(17, 10, "..iii\n.iiii\niig..\ni.i..").path("i", (17, 13), (17, 17)).path("I", (18, 12), (18, 18)).ell(3, 17, 2.4, 2.4, "I").ell(3, 17, 1, 1, "0").px(2, 14, "O").px(3, 13, "o").dots("f", (4, 12), (2, 11)).path("t", (3, 15), (3, 14))
add("goblin_tinker", g, GOB + "L:leather g:gold E:mana=4 W:earth i:iron I:iron-1 t:wood 0:#1d1a24 O:flame=3~ o:flame=4~ f:flame=2~ ", hand=[17, 15])

g = G(32); boar(g, 1.12, .6, 7.4, 1.6)                      # neither of them is steering
g.poly([(7, 17), (15, 16), (16, 20), (8, 21)], "c").path("g", (7, 21), (16, 20)).path("t", (20, 20), (15, 15)).path("i", (19, 16), (25, 19))
front(g, lambda t: t.poly([(8, 9), (7, 17), (14, 17), (14, 9)], "L").tube("A", [(13, 10), (17, 13), (18, 15)], 1.4, 1.2).tube("A", [(8, 10), (5, 8), (4, 4)], 1.4, 1.2).tube("X", [(11, 17), (13, 20), (12, 23)], 1.6, 1.2).rect(11, 23, 4, 2, "Z"))
front(g, lambda t: t.rows(4, 1, "....XXXXXX....\n...XXXXXXXX...\nX..XXXXXXXX..X\nXXXXyoXXyoXXXX\n.XXXXXXeXXXXX.\n...XwdddwX....\n....XXXXX....."))
g.rows(6, -1, "...iiiii..\n..iiiiiii.\n.wiiiiiiiw").path("Z", (8, 13), (13, 13)).path("t", (4, 9), (3, 0)).path("t", (4, 6), (4, 0)).poly([(2, 2), (-1, 6), (2, 6)], "R")
add("boar_rider", g, BOA + "X:goblin A:goblin L:leather Z:wood=1 y:#ffe060 o:#17131f e:goblin=1 d:goblin=1 R:red ".replace("d:goblin=1 ", "") , hand=[18, 15])

# ---- wolves
g = G(24)                                                   # thin, long, always already there
for q in (((6, 13), (3, 16), (0, 20)), ((8, 13), (6, 17), (3, 21)), ((16, 12), (20, 15), (23, 17)), ((15, 13), (19, 17), (21, 21))): g.tube("D" if q[0][0] in (6, 16) else "F", list(q), 1.5, .8)
g.tube("F", [(6, 12), (11, 11.4), (16, 10.6)], 3, 2.9).tube("T", [(5, 11), (1, 9), (-1, 10)], 1.5, .8).tube("H", [(16, 10), (19, 8)], 2.3, 1.9).ell(19.6, 7.6, 2.4, 2, "H").poly([(20, 6), (24, 7.6), (23.6, 9.4), (19, 9.6)], "H").poly([(18, 6), (15, 3), (19.6, 5.4)], "D").poly([(19.4, 6), (17, 1.6), (21, 5.4)], "H").dots("y", (20, 7)).px(23, 7, "n").path("L", (7, 14), (14, 13)).path("s", (6, 10), (9, 9), (15, 8)).path("s", (8, 11), (10, 13)).path("s", (11, 11), (13, 12))
g.path("q", (0, 6), (7, 6)).path("q", (0, 13), (3, 13)).path("q", (0, 3), (10, 4)).path("q", (0, 17), (2, 17)).path("q", (8, 21), (13, 21))
add("grey_runner", g, BEAST)

g = G(28)                                                   # lies down, and three small ones do not
g.ell(14, 19, 11.4, 5.6, "F").ell(6.4, 19.6, 5.6, 5.4, "G").tube("T", [(4, 23), (10, 25.4), (17, 25)], 2.2, 1.2).tube("F", [(19, 21), (25, 24.4)], 2, 1.5)
g.poly([(12, 16), (14, 7), (19, 5), (23, 12), (22, 20), (16, 21)], "L").poly([(11, 14), (13, 8), (16, 10)], "D").ell(20.4, 8.6, 3.9, 3.5, "H").poly([(21, 6.6), (27.6, 10), (27, 12), (21, 13)], "H").poly([(20, 11.4), (26, 12), (22, 13.6)], "L").poly([(17, 7), (15.6, 1), (19.6, 5)], "D").poly([(19.6, 6), (20, .4), (23, 5.4)], "H").rows(21, 8, "yk").px(27, 10, "n").path("m", (18, 4), (17, 2))
for x, y, c_ in ((6, 12, "l"), (9, 21, "l"), (19, 21, "l")):
    front(g, lambda t: t.ell(x, y + 1, 2.7, 2, c_).ell(x + 2.4, y - 1, 2, 1.9, c_).poly([(x + 1, y - 2), (x + .6, y - 5), (x + 2.6, y - 2.4)], c_).poly([(x + 2.6, y - 2), (x + 3.4, y - 5), (x + 4.2, y - 2)], c_).px(x + 3, y - 1, "y").px(x + 4, y, "n").px(x - 3, y, c_))
add("den_mother", g, BEAST.replace("T:pelt e", "T:pelt-1 e"))

g = G(40)                                                   # you have been warned about it all your life
g.poly([(19.5, 6), (5, 12), (0, 24), (1, 39), (38, 39), (39, 24), (34, 12)], "D")
for x, y in ((6, 11), (3, 17), (1, 24), (9, 8), (2, 31)): g.twin(lambda t: t.poly([(x + 3, y - 2), (x - 3.4, y - 3), (x + 2, y + 5)], "D"))
g.twin(lambda t: t.tube("F", [(9, 25), (6, 32), (6, 37)], 4.4, 3.8).rect(2, 36, 9, 3, "F").dots("w", (2, 39), (5, 39), (8, 39), (10, 39)).poly([(12, 11), (6, -1), (17, 6)], "H").poly([(12, 8), (8.6, 2.4), (15, 6)], "m"))
g.poly([(19.5, 5), (8, 10), (7, 19), (14, 26), (15, 33), (24, 33), (25, 26), (32, 19), (31, 10)], "H").poly([(15, 14), (17, 26), (22, 26), (24, 14), (19.5, 11)], "L")
g.poly([(14, 25), (25, 25), (24, 34), (15, 34)], "m").poly([(15, 26), (24, 26), (22, 32), (17, 32)], "M")
for x in (14, 17, 20, 23): g.poly([(x - .2, 25), (x + 2.4, 25), (x + 1, 29.6)], "w")
for x in (15.4, 18.4, 21.4): g.poly([(x - 1, 35), (x + 1.6, 35), (x + .4, 31.4)], "w")
g.poly([(16, 20), (23, 20), (22, 24.6), (17, 24.6)], "n").dots("x", (17, 21)).twin(lambda t: t.poly([(9, 14), (15, 16.6), (15, 19), (10, 17)], "k").path("E", (11, 16), (14, 18)).path("E", (12, 17), (14, 17)).path("s", (9, 12), (15, 15)))
g.twin(lambda t: t.dots("i", (9, 30), (12, 35), (13, 36))).path("i", (11, 34), (15, 37), (24, 37), (28, 34)).path("I", (11, 35), (15, 38), (24, 38), (28, 35)).rect(18, 36, 4, 3, "g").px(19, 37, "k").px(20, 37, "k")
g.dots("q", (0, 6), (39, 7), (3, 3), (36, 2), (19, 1), (20, 2))
add("wolf_at_the_door", g, BEAST.replace(":pelt", ":dark").replace("L:dark+1", "L:dark+1") + "E:ember=4 ")

# ---- ants
g = G(40)                                                   # nobody moved out of the nest; the nest moved out
legs(g, 30, (10, 15, 22, 27), 38, (-5, -2, 2, 4), thick=3)
g.poly([(0, 28), (5, 15), (9, 5), (12, 1), (15, 4), (19, 13), (25, 28)], "O").ell(12, 28.6, 13, 4, "O")
g.path("Q", (3, 21), (8, 18), (15, 18), (20, 17)).path("Q", (6, 12), (11, 11), (17, 10)).path("Q", (1, 26), (9, 24), (17, 25), (24, 24)).path("Q", (9, 5), (14, 5))
for x, y in ((11, 7), (7, 14), (15, 14), (5, 20), (12, 21), (19, 21), (8, 26), (16, 28)): g.ell(x, y, 1.6, 1.8, "k").px(x, y, "F").px(x, y + 1, "f")
for x, y in ((3, 18), (10, 13), (17, 17), (9, 21), (20, 25), (14, 8), (4, 24)): g.dots("s", (x, y), (x + 2, y)).px(x + 1, y, "A")
g.rect(12, -1, 1, 3, "w").rect(13, -1, 4, 2, "r").rows(1, 25, "p.p\nppp").rows(18, 11, ".p.\nppp")
g.ell(24.6, 26, 4.6, 5.4, "T").ell(32, 24, 7, 7.4, "H").poly([(25, 20), (28, 14), (36, 15), (39, 22), (33, 18)], "I").dots("P", (28, 16), (32, 16), (36, 17))
g.ell(35, 23, 1.7, 1.9, "k").px(35, 22, "y").px(36, 23, "y").path("a", (33, 15), (34, 9), (38, 7)).path("a", (29, 15), (28, 9), (31, 6)).tube("m", [(36, 29), (39, 31), (37, 35)], 1.2, .8).tube("m", [(31, 31), (32, 34), (35, 36)], 1.2, .8)
add("marching_city", g, EANT + "O:earth Q:earth=1 k:#17131f F:flame=4 f:flame=3 r:red=3 w:wood p:green=2 ")

# ---- bats
g = G(40)                                                   # there used to be a sky here
g.twin(lambda t: t.poly([(17, 14), (13, 4), (5, 0), (0, 5), (-1, 22), (3, 19), (4, 29), (8, 24), (10, 34), (14, 27), (17, 36), (19, 26)], "K").path("b", (17, 14), (13, 4), (5, 0), (0, 5)).path("b", (13, 4), (3, 18)).path("b", (13, 4), (9, 32)).path("b", (13, 4), (16, 34)).px(13, 3, "w"))
g.dots("x", (4, 6), (8, 10), (3, 14), (11, 19), (7, 26), (15, 22), (29, 9), (35, 13), (31, 21), (36, 6), (26, 28), (33, 25), (24, 18), (9, 3)).dots("e", (6, 15), (12, 12), (2, 9), (29, 16), (37, 18), (27, 23), (14, 30), (32, 5))
g.ell(32, 9.6, 3, 3, "y").ell(33.2, 8.8, 2.6, 2.6, "K")
front(g, lambda t: t.ell(19.5, 20, 4.2, 8, "F").twin(lambda u: u.poly([(17, 10), (13.4, 0), (20, 7)], "F")).ell(19.5, 11, 4.6, 4.2, "F"))
g.twin(lambda t: t.poly([(17, 8), (15, 3), (18.6, 7)], "R").dots("E", (17, 11), (18, 11)).px(17, 10, "E").path("w", (18, 14), (18, 16)).path("n", (18, 28), (17, 31)).path("g", (16, 18), (19, 21))).ell(19.5, 22, 1.6, 1.6, "E").px(19, 21, "x").dots("k", (19, 13), (20, 13))
add("night_itself", g, BAT.replace("K:dark", "K:blue=1").replace("F:batfur", "F:dark") + "e:mana=3 y:#ffe898 E:#ffe898 b:blue=3 ")

# ---- beetles
g = G(40)                                                   # somebody has to push it up every morning
for i in range(20):
    a = math.pi * i / 10; g.path("q", (round(26 + 13 * math.cos(a)), round(14 + 13 * math.sin(a))), (round(26 + (17 if i % 2 else 15) * math.cos(a)), round(14 + (17 if i % 2 else 15) * math.sin(a))))
g.ell(26, 14, 12.6, 12.6, "f").ell(26, 14, 11, 11, "O").ell(25, 12.6, 8, 8, "o").ell(24, 11, 4.4, 4.4, "x").path("O", (20, 18), (25, 20), (31, 17)).path("f", (30, 22), (35, 17)).path("f", (19, 22), (23, 24))
for q in (((6, 33), (3, 36), (1, 39)), ((10, 34), (10, 37), (13, 39)), ((5, 29), (9, 25), (14, 22))): g.tube("k", list(q), 1.3, 1)
front(g, lambda t: t.poly([(1, 34), (3, 24), (11, 23), (17, 29), (17, 36), (5, 38)], "A").ell(9, 31, 8.4, 6.6, "A").ell(18, 32, 4, 4.4, "K"))
front(g, lambda t: t.tube("K", [(18, 30), (18, 24), (22, 24)], 1.5, 1.2).tube("K", [(20, 33), (25, 31), (28, 27)], 1.6, 1.2))
g.path("0", (3, 28), (10, 28), (15, 33)).path("g", (2, 34), (8, 37), (15, 36)).path("g", (4, 26), (10, 25), (15, 29)).ell(9, 32.6, 1.8, 1.8, "o").px(9, 32, "x").dots("g", (6, 31), (12, 32), (7, 34)).rows(19, 32, ".K.K\nKKKK\n.KKK").dots("r", (20, 31))
g.dots("o", (2, 5), (8, 12), (38, 32), (5, 17), (32, 37)).path("t", (0, 39), (39, 39))
add("sun_roller", g, INS + "O:flame=3~ o:flame=4~ f:flame=2~ q:flame=4@0.4~ t:tan=1 ")

# ---- boars
g = G(40); boar(g, 1.62, 0, 4.6, 1, bristle="Q")            # the valley is its footprint
for x, y, h, w in ((5, 17, 6, 3), (10, 13, 8, 3.4), (16, 10, 9, 3.6), (22, 10, 8, 3)): g.poly([(x - w, y + 3), (x - w * .5, y - h), (x + w * .4, y - h + 1.4), (x + w + .6, y + 3)], "S").poly([(x - w * .5, y - h), (x + w * .4, y - h + 1.4), (x, y - h + 3.4)], "Q")
g.poly([(2, 18), (24, 12), (24, 18), (14, 22), (3, 24)], "S").path("J", (4, 21), (12, 20), (22, 15)).path("J", (9, 16), (10, 22)).path("J", (17, 13), (18, 20)).path("m", (3, 18), (8, 15), (13, 14)).path("m", (15, 12), (20, 11), (24, 13)).dots("M", (6, 15), (11, 14), (18, 11))
for a, b in ((0, "b"), (3, "b")): g.tube(b, [(31 - a, 29 - a), (36 - a, 28 - a), (39 - a, 21 - a), (37 - a, 14 - a)], 1.7, .7)
g.tube("b", [(30, 31), (34, 34), (39, 33)], 1.5, .7).path("B", (32, 30), (36, 29), (38, 23)).dots("E", (30, 21), (31, 21), (30, 22)).path("a", (8, 26), (12, 28), (11, 32)).path("a", (20, 24), (24, 27), (23, 31)).dots("E", (12, 28), (24, 27))
for x, y in ((2, 38), (13, 38), (24, 37), (34, 38)): g.poly([(x - 2, 39.6), (x, y - 2), (x + 4, y - 1), (x + 6, 39.6)], "t")
g.path("T", (0, 39), (39, 39)).dots("t", (36, 32), (38, 35), (1, 33))
add("world_plough", g, BOA)

# ---- rabbits
g = G(40)                                                   # it was told to jump over the moon, and brought it back instead
g.ell(14, 14, 13.6, 13.6, "Y").ell(15, 13, 11.4, 11.4, "y").ell(8, 10, 2.6, 2.2, "Y").ell(16, 5, 1.8, 1.5, "Y").ell(6, 17, 1.7, 1.7, "Y").ell(17, 13, 1.6, 1.4, "Y").ell(12, 19, 2.2, 1.7, "Y").ell(22, 8, 1.4, 1.4, "Y")
front(g, lambda t: hare(t, 1.24, 9.6, 9.6, .8))
g.path("R", (2, 20), (11, 19), (21, 22), (29, 27)).path("R", (2, 21), (11, 20), (21, 23), (28, 28)).ell(28, 28, 1.7, 1.7, "R").dots("g", (11, 20), (2, 20), (21, 22)).path("r", (29, 30), (30, 33)).path("r", (27, 30), (27, 32)).dots("Y", (18, 31), (22, 27), (15, 29), (24, 32))
sparks(g, ".x.\nxEx\n.x.", (33, 4), (1, 31), (36, 18)); g.dots("x", (38, 11), (31, 1), (37, 28), (3, 37), (30, 10), (0, 4), (36, 34)).dots("q", (34, 13), (9, 33))
add("moon_bringer", g, RAB.replace(":coney", ":white") + "y:#fff0b8~ Y:#ecd488~ E:#fff0b8~ ")

# ---- rats
g = G(40)                                                   # empires fall, and somebody has to clean up
g.rect(4, 4, 4, 34, "W").rect(29, 4, 4, 34, "W").rect(4, 22, 29, 4, "W").poly([(4, 5), (2, 0), (8, 3)], "g").poly([(33, 5), (35, 0), (29, 3)], "g").rect(6, 8, 25, 14, "R").rect(6, 8, 25, 1, "g")
g.poly([(0, 39), (3, 33), (10, 35), (14, 31), (24, 33), (31, 31), (38, 35), (39.6, 39)], "B")
for x, y, c_ in ((3, 36, "x"), (8, 37, "g"), (14, 35, "g"), (18, 37, "x"), (27, 36, "g"), (33, 35, "x"), (36, 38, "g"), (23, 38, "g"), (30, 38, "x"), (12, 38, "g")): g.dots(c_, (x, y), (x + 1, y))
g.rows(33, 29, "yyyy.\nyyyyy\ny.yyy\nyyyy.").tube("t", [(12, 33), (4, 32), (1, 26), (3, 20)], 1.1, .6)
front(g, lambda t: t.poly([(14, 15), (7, 34), (30, 34), (23, 15)], "P").ell(18.5, 27, 7.4, 7.4, "F").ell(18.5, 28, 5, 5.6, "L").ell(12, 34, 4, 2, "F").ell(25, 34, 4, 2, "F"))
g.path("k", (10, 28), (12, 31)).rect(9, 24, 3, 3, "c").rect(25, 27, 3, 3, "V").path("w", (12, 17), (8, 33)).path("w", (24, 17), (29, 33)).dots("c", (12, 36), (14, 36), (24, 36), (26, 36), (10, 36), (28, 36))
front(g, lambda t: t.ell(18.5, 18, 6.6, 1.9, "w").tube("F", [(13, 20), (9, 25), (13, 28)], 1.9, 1.5).tube("F", [(24, 20), (29, 21), (31, 17)], 1.9, 1.5))
g.rect(31, 5, 1, 17, "W").path("g", (32, 5), (32, 22)).rows(29, 1, ".yyy.\nyyyyy\ny.yyy\n.yyy.")
front(g, lambda t: t.twin(lambda u: u).ell(12.4, 9, 3.4, 3.2, "F").ell(23.4, 9, 3.4, 3.2, "F").ell(18, 12, 5.4, 4.6, "H").poly([(16, 11), (18, 18.6), (22, 18), (22, 11)], "H"))
g.ell(12.4, 9.2, 1.9, 1.8, "e").ell(23.4, 9.2, 1.9, 1.8, "e").dots("r", (16, 11), (20, 11), (16, 12), (20, 12)).rect(19, 17, 2, 2, "n").path("w", (19, 19), (19, 20)).path("w", (20, 19), (20, 20)).path("q", (15, 16), (11, 15)).path("q", (23, 16), (27, 15)).rows(13, 3, "g...g...g..\ngg.ggg.gg..\nggggrgggg..\n.gggggggg..").dots("j", (17, 4), (21, 6))
add("emperor_of_leftovers", g, BIGRAT + "D:fur H:fur+1 W:wood R:red=1 g:gold B:bone P:purple c:red=2 V:green=2 y:#f8cc50 x:bone=4 q:white=3@0.7~ j:gold=1 0:#1d1a24 ")

# ---- wasps
g = G(40)                                                   # rises, and the swarm rises with it
for x, y in ((3, 8), (34, 5), (1, 22), (37, 20), (5, 33), (33, 33), (9, 2), (28, 1), (36, 28), (2, 15), (11, 37), (28, 38), (37, 12), (6, 27)): g.dots("Y", (x, y)).dots("k", (x - 1, y)).dots("w", (x, y - 1))
g.twin(lambda t: t.poly([(17, 13), (9, 0), (2, 1), (4, 9), (16, 16)], "W").poly([(17, 15), (1, 11), (0, 17), (6, 20), (17, 18)], "w").poly([(17, 17), (5, 22), (5, 28), (11, 27), (18, 20)], "W").path("n", (16, 13), (6, 3)).path("n", (15, 16), (3, 15)).path("n", (16, 19), (8, 25)))
striped(g, [(19.5, 19), (19.5, 26), (18, 33)], 5.4, 1.6, "YK", 9)
g.poly([(16.6, 33), (19.6, 33), (17, 39.6)], "b").dots("V", (17, 39), (17, 38))
front(g, lambda t: t.ell(19.5, 15, 5.4, 4.6, "K").twin(lambda u: u.tube("K", [(15, 17), (11, 20), (13, 24)], 1.2, .9).tube("K", [(15, 14), (10, 13), (9, 9)], 1.2, .9)).ell(19.5, 13.4, 4, 2, "Y"))
front(g, lambda t: t.poly([(14, 4), (25, 4), (24, 10), (19.5, 13.4), (15, 10)], "Y"))
g.twin(lambda t: t.ell(16, 7.4, 1.5, 2.1, "R").px(16, 6, "r").path("a", (17, 4), (15, 0), (11, -1)).path("m", (18, 11), (16, 13), (18, 15)).dots("m", (9, 8), (13, 25))).rows(15, 0, "g...gg...g\ngg.gEEg.gg\n.gggggggg.").path("o", (19, 7), (19, 10)).path("o", (20, 7), (20, 10))
add("black_summer", g, INS.replace("K:dark ", "K:earth-1 ") + "w:white=3@0.6~ ")


# ================================================================ sheets for looking at the result, and writing the files
def board(cells, per_row, cell, scale, back=(33, 29, 29)):
    """cells: (label, image)"""
    from PIL import ImageDraw
    n = math.ceil(len(cells) / per_row)
    step = cell * scale + 6
    im = Image.new("RGBA", (per_row * step, n * (step + 10)), (*back, 255))
    d = ImageDraw.Draw(im)
    for i, (label, p) in enumerate(cells):
        x, y = i % per_row * step, i // per_row * (step + 10)
        p = p.resize((p.width * scale, p.height * scale), Image.NEAREST)
        im.alpha_composite(p, (x + max(0, (step - p.width) // 2), y + max(0, (step - p.height) // 2)))
        d.text((x + 2, y + step - 2), label[:int(step / 6)], fill=(150, 150, 160))
    return im


def sheet(path):
    import random
    rnd = random.Random(3)
    ids = [i for i in SPRITES if "." not in i]
    parts = [board([(i, compose(i)) for i in ids], 40, 24, 1), board([(i, compose(i)) for i in ids], 20, 24, 3)]
    looks = []
    for i in range(80):
        id = ["human", "elf", "dwarf", "goblin", "slime", "rat", "ant_worker", "hobgoblin"][i // 10]
        outfits = [k for k in ids if k.startswith(("class_", "job_"))]
        looks.append((id, picture([id] + ([outfits[i % len(outfits)]] if i < 30 else []), (rnd.random(), rnd.random(), i * 7, "#ffffff", 0)).crop((8, 8, 32, 32))))
    parts.append(board(looks, 20, 24, 3))
    w = max(p.width for p in parts)
    im = Image.new("RGBA", (w, sum(p.height + 12 for p in parts)), (33, 29, 29, 255))
    y = 0
    for p in parts:
        im.paste(p, (0, y))
        y += p.height + 12
    im.convert("RGB").save(path)


def sheet2(path):
    """Only what came after the first set: higher evolutions, dragons, the dead, advanced classes on people, floor decoration."""
    import random
    rnd = random.Random(8)
    def part(folders): return [i for i in SPRITES if "." not in i and (SPRITES[i]["layers"][0].get("file") or SPRITES[i]["layers"][0]["files"][0]).split("/")[0] in folders]
    look = lambda i: (rnd.random(), rnd.random(), i * 7 + 1, "#ffffff", 0)
    classes = [(c[6:], picture([["human", "elf", "dwarf"][i % 3], c], look(i)).crop((5, 5, 35, 35))) for i, c in enumerate(part({"classes"}))]
    extra = ["item_core_shard", "mat_dragon_scale", "mat_dragon_heart", "dungeon_core_broken"]
    dragons = [(f"{i} {e}", compose(i, (0.4, 0.4, 0, ELEMENTS[e], 1))) for i in ("true_dragon", "elder_dragon", "dragon_sovereign") for e in ELEMENTS]
    rows = [board([(i, compose(i)) for i in part({"evolved"})], 10, 40, 3), board([(i, compose(i)) for i in part({"undead"})], 10, 40, 3),
            board([(i, compose(i)) for i in part({"dragons"})] + dragons, 8, 48, 3), board(classes, 12, 30, 3), board([(i, compose(i)) for i in part({"props"}) + extra], 12, 32, 3)]
    im = Image.new("RGB", (max(p.width for p in rows), sum(p.height + 12 for p in rows)), (33, 29, 29))
    y = 0
    for p in rows:
        im.paste(p.convert("RGB"), (0, y))
        y += p.height + 12
    im.save(path)


def sheet4(path):
    """The second wave of races, with their undead, materials and effects."""
    import random
    rnd = random.Random(4)
    def part(*folders): return [i for i in SPRITES if "." not in i and (SPRITES[i]["layers"][0].get("file") or SPRITES[i]["layers"][0]["files"][0]).split("/")[0] in folders]
    look = lambda: (rnd.random(), rnd.random(), rnd.randrange(999), "#ffffff", 0)
    peoples = ["high_elf", "wood_elf", "dark_elf", "snow_elf", "catfolk", "wolfkin", "lizardfolk"]
    outs = [i for i in SPRITES if i.startswith(("class_", "job_")) and "." not in i]
    folk_ = [(p, picture([p] + ([outs[rnd.randrange(len(outs))]] if k > 5 else []), look()).crop((6, 6, 34, 34))) for p in peoples for k in range(12)]
    dead = [f"{a}_{b}" for a in ("orc", "wolf", "bear") for b in ("zombie", "skeleton")]
    mats = ["mat_" + i for i in "orc_tusk wolf_pelt bear_hide spider_silk demon_horn angel_feather spirit_essence heartwood golem_core mimic_tongue".split()]
    new_fx = [i for i in SPRITES if i.startswith(("fx_tame", "fx_bond", "fx_rift", "fx_grace"))]
    spirits = [(f"{i} {e}", compose(i, (.4, .4, 0, ELEMENTS[e], 1))) for i in ("elemental", "spirit_lord", "spirit_monarch") for e in ELEMENTS]
    rows = [board([(i, compose(i, look())) for i in part("orcs", "beasts")], 10, 40, 3), board([(i, compose(i, look())) for i in part("demons", "angels")], 10, 40, 3), board([(i, compose(i)) for i in part("spirits")] + spirits, 10, 40, 3),
            board([(i, compose(i, look())) for i in part("plants", "constructs", "mimics") + ["mimic", "chest_closed"]], 10, 40, 3), board(folk_, 12, 28, 3), board([(i, compose(i)) for i in dead + mats], 16, 20, 3), board([(i, compose(i)) for i in new_fx], 10, 40, 3)]
    im = Image.new("RGB", (max(p.width for p in rows), sum(p.height + 10 for p in rows)), (33, 29, 29))
    y = 0
    for p in rows:
        im.paste(p.convert("RGB"), (0, y))
        y += p.height + 10
    im.save(path)


def sheet3(path):
    """All effects, frame by frame, and the outfits of the advanced classes."""
    from PIL import ImageDraw
    seq = {}
    for i in SPRITES:
        if i.startswith("fx_"): seq.setdefault(i.rsplit("_", 1)[0], []).append(compose(i))
    im = Image.new("RGB", (1300, 3000), (61, 54, 60))
    d = ImageDraw.Draw(im)
    x = y = high = 0
    def place(label, frames):
        nonlocal x, y, high
        w, h = sum(f.width * 4 + 6 for f in frames) + 14, frames[0].height * 4 + 20
        if x + w > im.width: x, y, high = 0, y + high, 0
        d.text((x + 3, y), label, fill=(200, 200, 210))
        at = x
        for f in frames:
            big = f.resize((f.width * 4, f.height * 4), Image.NEAREST)
            im.paste(big, (at, y + 13), big)
            at += big.width + 6
        x, high = x + w, max(high, h)
    for id, frames in seq.items(): place(f"{id} ({len(frames)})", frames)
    x, y, high = 0, y + high, 0
    for n, c in enumerate(i for i in SPRITES if i.startswith("class_") and "." not in i and SPRITES[i]["layers"][0]["file"].startswith("classes/")):
        place(c[6:], [picture([["human", "elf", "dwarf"][n % 3], c], (n * .37 % 1, n * .61 % 1, n * 7, "#ffffff", 0)).crop((6, 6, 34, 34))])
    for i in ("rat_king", "carrion_swarm", "ant_stinger"): place(i, [compose(i)])
    im.crop((0, 0, im.width, y + high)).save(path)


def sheet5(path):
    """Insects and the town."""
    import random
    rnd = random.Random(6)
    def part(*folders): return [i for i in SPRITES if "." not in i and (SPRITES[i]["layers"][0].get("file") or SPRITES[i]["layers"][0]["files"][0]).split("/")[0] in folders]
    look = lambda: (rnd.random(), rnd.random(), rnd.randrange(999), "#ffffff", 0)
    folk_ = [(j, picture([b, j], look()).crop((6, 6, 34, 34))) for j in ("job_farmer", "job_baker", "job_carpenter", "job_trader", "job_guard", "job_child", "job_elder") for b in ("human", "dwarf")]
    insects = part("insects") + ["spider", "cave_spider", "veil_spider", "bear", "cave_bear", "mat_wasp_venom", "mat_beetle_shell", "mat_moth_dust", "mat_mantis_blade"]
    rows = [board([(i, compose(i, look())) for i in insects], 10, 32, 4)] + [board(c, n, z, 3, (117, 130, 93)) for c, n, z in (
        ([(i, compose(i, look())) for i in part("town_trees")], 12, 32), ([(i, compose(i)) for i in part("town_props")], 12, 32),
        ([(i, compose(i, look())) for i in part("town_animals") * 4] + folk_, 13, 28), ([(i, compose(i)) for i in part("town_houses", "town_ground")], 20, 18))]
    im = Image.new("RGB", (max(p.width for p in rows), sum(p.height + 10 for p in rows)), (33, 29, 29))
    y = 0
    for p in rows:
        im.paste(p.convert("RGB"), (0, y))
        y += p.height + 10
    im.save(path)


def sheet6(path):
    """The creatures from the book of ideas."""
    import random
    rnd = random.Random(2)
    look = lambda: (rnd.random(), rnd.random(), rnd.randrange(999), "#ffffff", 0)
    ids = [i for i in SPRITES if (SPRITES[i]["layers"][0].get("file") or "").startswith("strange/")] + ["coin_beetle"]
    small = "item_gold_coin item_ash item_heavy_crown item_claw_dagger item_tusk_axe item_silk_bow item_wolf_cloak item_bearskin item_silk_robe item_moon_pendant mat_moon_fang mat_bear_claw mat_troll_heartstone mat_gold_nugget".split() + [i for i in SPRITES if i.startswith(("fx_rumour", "fx_toll"))]
    dressed = [(b, picture([b, o], look()).crop((6, 6, 34, 34))) for b in ("deepborn", "perfect_copy") for o in ("class_warrior", "class_mage", "job_farmer", "class_ranger", "job_guard")]
    rows = [board([(i, compose(i, look())) for i in ids], 8, 48, 4), board([(i, compose(i)) for i in small] + dressed, 12, 28, 4)]
    im = Image.new("RGB", (max(p.width for p in rows), sum(p.height + 10 for p in rows)), (33, 29, 29))
    y = 0
    for p in rows:
        im.paste(p.convert("RGB"), (0, y))
        y += p.height + 10
    im.save(path)


def sheet7(path):
    """Animals of field and forest."""
    import random
    rnd = random.Random(3)
    look = lambda: (rnd.random(), rnd.random(), rnd.randrange(999), "#ffffff", 0)
    ids = [i for i in SPRITES if (SPRITES[i]["layers"][0].get("file") or "").startswith("animals/")]
    dead = [f"{a}_{b}" for a in ("boar", "deer", "fox") for b in ("zombie", "skeleton")]
    mats = ["mat_" + i for i in "rabbit_fur rabbit_foot boar_hide boar_tusk antler fox_tail bat_wing".split()] + ["item_" + i for i in "horned_helm hellforged_axe feather_cloak spirit_lantern heartwood_staff heartwood_bow golem_plate locksmiths_charm".split()]
    rows = [board([(i, compose(i, look())) for i in ids], 9, 36, 5), board([(i, compose(i, look())) for i in ("rabbit", "boar", "deer", "fox", "bat") for _ in range(7)] + [(i, compose(i, look())) for i in dead + mats], 14, 20, 5)]
    im = Image.new("RGB", (max(p.width for p in rows), sum(p.height + 10 for p in rows)), (33, 29, 29))
    y = 0
    for p in rows:
        im.paste(p.convert("RGB"), (0, y))
        y += p.height + 10
    im.save(path)


def sheet8(path):
    """Every new form beside the one before it."""
    before = dict(moss_bear="bear", thunderpaw="cave_bear", old_winter="mountain_king_bear", thorn_buck="deer", pale_hart="great_stag", first_morning="stag_of_seasons", magpie_fox="fox", masked_fox="mist_fox", fox_of_no_tails="nine_tailed_fox", blossom_mantis="mantis", red_harvester="blade_mantis", empty_hand="mantis_saint", glass_centipede="venom_centipede", kiln_crawler="tunnel_centipede", endless_road="abyss_centipede", thirsty_barrel="mimic", thirsty_barrel_open="mimic_open", walking_wardrobe="greater_mimic_open", dead_end="treasure_horror", friendly_inn="dead_end", trapdoor_spider="spider", grey_widow="huntsman_spider", tomorrow_weaver="arachne", silk_moth="moth_larva", skull_moth="dust_moth", last_light="dream_moth", goblin_tinker="goblin", boar_rider="hobgoblin", grey_runner="wolf", den_mother="dire_wolf", wolf_at_the_door="moon_devourer", marching_city="siege_ant", night_itself="lord_of_the_roost", sun_roller="mountain_beetle", world_plough="forest_lord", moon_bringer="jade_hare", emperor_of_leftovers="plague_lord", black_summer="sky_tyrant")
    ids = [i for new, old in before.items() for i in (old, new)]
    board([(i, compose(i)) for i in ids], 10, 40, 5, (70, 66, 64)).convert("RGB").save(path)


def main():
    # Only the folders this script fills are emptied. Pictures and manifests added by hand elsewhere stay.
    for section in {name.split("/")[0] for name in FILES}: shutil.rmtree(os.path.join(OUT, section), ignore_errors=True)
    os.makedirs(OUT, exist_ok=True)
    open(os.path.join(OUT, ".gdignore"), "w").close()
    for name, a in FILES.items():
        os.makedirs(os.path.dirname(os.path.join(OUT, name)), exist_ok=True)
        Image.fromarray(a, "RGBA").save(os.path.join(OUT, name), optimize=True)

    def lines(d): return "{\n" + ",\n".join(f"    {json.dumps(k)}: {json.dumps(v)}" for k, v in d.items()) + "\n  }"
    with open(os.path.join(OUT, "palettes.json"), "w", newline="\n") as f: f.write('{\n  "palettes": ' + lines(PALETTES) + "\n}\n")
    with open(os.path.join(OUT, "sprites.json"), "w", newline="\n") as f: f.write('{\n  "sprites": ' + lines(SPRITES) + "\n}\n")
    print(f"{len(SPRITES)} sprites, {len(FILES)} images")
    if "--biomes" in sys.argv: sheet_biomes(sys.argv[sys.argv.index("--biomes") + 1])
    if "--sheet8" in sys.argv: sheet8(sys.argv[sys.argv.index("--sheet8") + 1])
    if "--sheet7" in sys.argv: sheet7(sys.argv[sys.argv.index("--sheet7") + 1])
    if "--sheet6" in sys.argv: sheet6(sys.argv[sys.argv.index("--sheet6") + 1])
    if "--sheet5" in sys.argv: sheet5(sys.argv[sys.argv.index("--sheet5") + 1])
    if "--sheet4" in sys.argv: sheet4(sys.argv[sys.argv.index("--sheet4") + 1])
    if "--sheet3" in sys.argv: sheet3(sys.argv[sys.argv.index("--sheet3") + 1])
    if "--sheet2" in sys.argv: sheet2(sys.argv[sys.argv.index("--sheet2") + 1])
    if "--sheet" in sys.argv: sheet(sys.argv[sys.argv.index("--sheet") + 1])


if __name__ == "__main__": main()
