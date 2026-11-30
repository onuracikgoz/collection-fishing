#!/usr/bin/env python3
"""Does a ground texture, a wall strip or a transition set tile without visible seams?

Usage (docs/araclar/harita-asset-promptu.md "Zemin ve duvar"):
  tile_check.py image.png                    every 32x32 square repeats with itself
  tile_check.py image.png --variants         ... and with the other squares of its row (ground variants)
  tile_check.py wall.png --tile 128x96 --axis x    a wall strip, repeated only left to right
  tile_check.py set.png --wang               a 16-piece corner set in ground.py's layout
  --shrink WxH     first reduce a large AI picture to this many art pixels (e.g. 32x32, 128x128)
  --own-colors     with --shrink: keep the picture's colours instead of the cozy palette
  --out file.png   where to write the repeated preview (default: <image>-preview.png)
Exit code 0 if it passes, 1 if not. A transition set may have a few harsh seams (WANG_ALLOWED); look at
its preview anyway. Textures and variant sheets must have none.

A seam is compared with the picture itself: it is the mean colour difference
between the two lines of pixels that meet (0-255), and it passes if it is not
clearly harsher than the harsher lines inside the squares.
"""
import argparse
import json
import os
import random
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

T = 32
# A seam passes up to this percentile of the differences between neighbouring lines inside, plus the margin.
INSIDE_PERCENTILE = 90
MARGIN = 6.0
CORNER = 5  # pixels of a corner patch in the transition-set layout check
# Share of a transition set's possible neighbours that may be too harsh. The code-drawn sets the map
# uses today have a few flat cuts too (up to 1.7 %); a single texture or a variant sheet gets no slack.
WANG_ALLOWED = 0.02
CORNERS = ("nw", "ne", "sw", "se")


def line_difference(a, b):
    """Mean absolute colour difference between two lines of pixels."""
    return float(np.abs(a.astype(float) - b.astype(float)).mean())


def inside_differences(tile, axis):
    """Differences between every two neighbouring lines inside a tile: columns for axis 'x', rows for 'y'."""
    lines = tile.swapaxes(0, 1) if axis == "x" else tile
    return [line_difference(lines[i], lines[i + 1]) for i in range(len(lines) - 1)]


def limit_for(tiles, axis):
    inside = [d for tile in tiles for d in inside_differences(tile, axis)]
    return float(np.percentile(inside, INSIDE_PERCENTILE)) + MARGIN


def seam(first, second, axis):
    """The seam where `second` follows `first`: to its right (axis 'x') or below it ('y')."""
    if axis == "x":
        return line_difference(first[:, -1], second[:, 0])
    return line_difference(first[-1], second[0])


def check_pair(name, first, second, axis):
    return {"name": name, "axis": axis, "seam": seam(first, second, axis), "limit": limit_for([first, second], axis)}


def split(image, width, height):
    """The image's tiles as rows of arrays. Raises if it is not a whole number of them."""
    h, w = image.shape[:2]
    if w % width or h % height:
        raise ValueError(f"image is {w}x{h}, not a whole number of {width}x{height} tiles")
    return [[image[y:y + height, x:x + width] for x in range(0, w, width)] for y in range(0, h, height)]


def check_tiles(rows, axes=("x", "y"), variants=False):
    """Seams of each tile with itself, or with variants=True of every ordered pair of its row."""
    results = []
    for r, row in enumerate(rows):
        for i, first in enumerate(row):
            others = enumerate(row) if variants else [(i, first)]
            for j, second in others:
                for axis in axes:
                    results.append(check_pair(f"row {r} tile {i} -> {j}", first, second, axis))
    return results


# ---------- 16-piece corner sets, laid out as tools/pixel-art/ground.py writes them ----------

def wang_pieces(image):
    """{(index, variant): tile}. index = nw*8 + ne*4 + sw*2 + se; a set is 4x4 tiles per variant,
    variants side by side; piece `index` sits at column variant*4 + index%4, row index//4."""
    h, w = image.shape[:2]
    if h != 4 * T or w == 0 or w % (4 * T):
        raise ValueError(f"a transition set is {4 * T} px high and a multiple of {4 * T} px wide, not {w}x{h}")
    pieces = {}
    for variant in range(w // (4 * T)):
        for index in range(16):
            x, y = (variant * 4 + index % 4) * T, (index // 4) * T
            pieces[(index, variant)] = image[y:y + T, x:x + T]
    return pieces


def bits(index):
    return dict(zip(CORNERS, ((index >> 3) & 1, (index >> 2) & 1, (index >> 1) & 1, index & 1)))


def corner_patch(tile, corner):
    y = slice(0, CORNER) if corner[0] == "n" else slice(-CORNER, None)
    x = slice(0, CORNER) if corner[1] == "w" else slice(-CORNER, None)
    return tile[y, x]


def colour_shares(tiles):
    """How often each exact colour appears in these tiles, as a share of their pixels."""
    pixels = np.concatenate([t.reshape(-1, 3) for t in tiles])
    colours, counts = np.unique(pixels, axis=0, return_counts=True)
    return {tuple(c): n / len(pixels) for c, n in zip(colours.tolist(), counts)}


def check_wang_layout(pieces):
    """Corners that do not look like the material their bit says. Piece 0 shows material 0 alone,
    piece 15 material 1 alone. Each pixel of a corner votes for the material that uses its colour
    more (pixel art repeats exact colours, so even two beige materials tell apart); a corner with
    no known colour is judged by its mean colour instead."""
    variants = sorted({v for _, v in pieces})
    pure = {bit: [pieces[(index, v)] for v in variants] for bit, index in ((0, 0), (1, 15))}
    shares = {bit: colour_shares(tiles) for bit, tiles in pure.items()}
    mean = {bit: np.mean([t.reshape(-1, 3).mean(0) for t in tiles], axis=0) for bit, tiles in pure.items()}
    if sum(min(share, shares[1].get(c, 0)) for c, share in shares[0].items()) > 0.8:
        return ["pieces 0 and 15 look alike: they must show the two materials on their own"]
    wrong = []
    for (index, variant), tile in sorted(pieces.items()):
        for corner, bit in bits(index).items():
            patch = corner_patch(tile, corner).reshape(-1, 3)
            votes = [0, 0]
            for c in map(tuple, patch.tolist()):
                a, b = shares[0].get(c, 0), shares[1].get(c, 0)
                if a != b:
                    votes[int(b > a)] += 1
            if votes[0] == votes[1]:
                average = patch.mean(0)
                votes[int(np.abs(average - mean[1]).sum() < np.abs(average - mean[0]).sum())] += 1
            if votes[1 - bit] > votes[bit]:
                wrong.append(f"piece {index} (variant {variant}): corner {corner} looks like material {1 - bit}, expected {bit}")
    return wrong


def check_wang_seams(pieces):
    """Every two pieces a map can put side by side: those whose shared corners agree."""
    results = []
    for (a, va), first in pieces.items():
        for (b, vb), second in pieces.items():
            ca, cb = bits(a), bits(b)
            for axis, matches in (("x", ca["ne"] == cb["nw"] and ca["se"] == cb["sw"]),
                                  ("y", ca["sw"] == cb["nw"] and ca["se"] == cb["ne"])):
                if matches:
                    results.append(check_pair(f"piece {a}.{va} -> {b}.{vb}", first, second, axis))
    return results


# ---------- previews ----------

def repeated_preview(rows, axes, gap=8):
    """Each tile repeated 3 x 3 (3 x 1 for a strip), laid out as in the sheet."""
    height, width = rows[0][0].shape[:2]
    reps_y = 3 if "y" in axes else 1
    out = np.full((len(rows) * (reps_y * height + gap) - gap, len(rows[0]) * (3 * width + gap) - gap, 3), (255, 0, 255), np.uint8)
    for r, row in enumerate(rows):
        for i, tile in enumerate(row):
            y, x = r * (reps_y * height + gap), i * (3 * width + gap)
            out[y:y + reps_y * height, x:x + 3 * width] = np.tile(tile, (reps_y, 3, 1))
    return out


def wang_preview(pieces, width=14, height=10, seed=5):
    """A random patchy map drawn with the set, the way it would look in the game."""
    r = random.Random(seed)
    variants = sorted({v for _, v in pieces})
    blobs = [(r.uniform(0, width), r.uniform(0, height), r.uniform(1.5, 3.5)) for _ in range(6)]

    def vertex(x, y):
        return int(any((x - bx) ** 2 + (y - by) ** 2 < radius ** 2 for bx, by, radius in blobs))

    out = np.zeros((height * T, width * T, 3), np.uint8)
    for ty in range(height):
        for tx in range(width):
            index = vertex(tx, ty) * 8 + vertex(tx + 1, ty) * 4 + vertex(tx, ty + 1) * 2 + vertex(tx + 1, ty + 1)
            out[ty * T:(ty + 1) * T, tx * T:(tx + 1) * T] = pieces[(index, r.choice(variants))]
    return out


# ---------- reducing an AI picture to art pixels ----------

def shrink(picture, width, height, palette=True):
    """One art pixel per block: the block's commonest cozy colour, or with palette=False its median colour."""
    a = np.asarray(picture.convert("RGB"))
    ys = np.linspace(0, a.shape[0], height + 1).round().astype(int)
    xs = np.linspace(0, a.shape[1], width + 1).round().astype(int)
    if a.shape[0] < height or a.shape[1] < width:
        raise ValueError(f"picture {a.shape[1]}x{a.shape[0]} is smaller than {width}x{height}")
    if palette:
        from cozy_palette import srgb_to_lab
        with open(os.path.join(HERE, "cozy_palette.json")) as f:
            colours = np.array([[int(c[i:i + 2], 16) for i in (1, 3, 5)] for c in json.load(f)["colors"]], float)
        lab = srgb_to_lab(colours)
        flat = a.reshape(-1, 3).astype(float)
        index = np.concatenate([((srgb_to_lab(flat[s:s + 65536])[:, None] - lab[None]) ** 2).sum(-1).argmin(1)
                                for s in range(0, len(flat), 65536)]).reshape(a.shape[:2])
    out = np.zeros((height, width, 3), np.uint8)
    for j in range(height):
        for i in range(width):
            block = (slice(ys[j], ys[j + 1]), slice(xs[i], xs[i + 1]))
            if palette:
                out[j, i] = colours[np.bincount(index[block].ravel()).argmax()]
            else:
                out[j, i] = np.median(a[block].reshape(-1, 3), axis=0)
    return Image.fromarray(out)


def size(text):
    try:
        width, height = (int(v) for v in text.lower().split("x"))
    except ValueError:
        raise argparse.ArgumentTypeError(f"expected WIDTHxHEIGHT, not {text!r}")
    return width, height


def report(results):
    """Prints a summary; returns the failing seams, worst first."""
    failed = sorted((r for r in results if r["seam"] > r["limit"]), key=lambda r: r["limit"] - r["seam"])
    for axis, label in (("x", "left-right"), ("y", "top-bottom")):
        seams = [r["seam"] for r in results if r["axis"] == axis]
        if seams:
            bad = sum(1 for r in failed if r["axis"] == axis)
            print(f"{label}: {len(seams)} seams, mean {np.mean(seams):.1f}, worst {max(seams):.1f}, {bad} too harsh")
    for r in failed[:10]:
        print(f"  {r['name']} ({r['axis']}): seam {r['seam']:.1f} > limit {r['limit']:.1f}")
    return failed


def main(argv=None):
    parser = argparse.ArgumentParser(description="Check that ground art tiles without seams.")
    parser.add_argument("image")
    parser.add_argument("--tile", type=size, default=(T, T), help="tile size, default 32x32")
    parser.add_argument("--axis", choices=("both", "x", "y"), default="both", help="which way the tile repeats")
    parser.add_argument("--variants", action="store_true", help="tiles of one row are mixed at random: check every pair")
    parser.add_argument("--wang", action="store_true", help="a 16-piece corner set in ground.py's layout")
    parser.add_argument("--shrink", type=size, help="reduce the picture to this many art pixels first")
    parser.add_argument("--own-colors", action="store_true", help="with --shrink: do not map to the cozy palette")
    parser.add_argument("--out", help="preview PNG to write")
    args = parser.parse_args(argv)
    stem = os.path.splitext(args.image)[0]
    try:
        picture = Image.open(args.image)
        if args.shrink:
            picture = shrink(picture, *args.shrink, palette=not args.own_colors)
            small = f"{stem}-{args.shrink[0]}x{args.shrink[1]}.png"
            picture.save(small)
            print(f"reduced picture: {small}")
        image = np.asarray(picture.convert("RGB"))
        axes = ("x", "y") if args.axis == "both" else (args.axis,)
        wrong = []
        if args.wang:
            pieces = wang_pieces(image)
            wrong = check_wang_layout(pieces)
            results = check_wang_seams(pieces)
            preview = wang_preview(pieces)
        else:
            rows = split(image, *args.tile)
            results = check_tiles(rows, axes, args.variants)
            preview = repeated_preview(rows, axes)
    except (OSError, ValueError) as error:
        sys.exit(f"error: {error}")
    out = args.out or stem + "-preview.png"
    Image.fromarray(preview).resize((preview.shape[1] * 2, preview.shape[0] * 2), Image.NEAREST).save(out)
    failed = report(results)
    if args.wang:
        print(f"layout: {len(wrong)} corners do not match ground.py's piece order")
        for line in wrong[:10]:
            print("  " + line)
    print(f"preview: {out}")
    allowed = int(len(results) * WANG_ALLOWED) if args.wang else 0
    if failed and args.wang:
        print(f"{len(failed)} harsh seams, up to {allowed} are tolerated in a transition set; look at the preview")
    ok = len(failed) <= allowed and not wrong
    print("PASS" if ok else "FAIL")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
