"""Tests for tile_check.py. Run: python3 tools/pixel-art/test_tile_check.py"""
import contextlib
import io
import json
import os
import tempfile
import unittest

import numpy as np
from PIL import Image

import tile_check as t

GROUND = os.path.join(t.HERE, "..", "..", "client", "Assets", "Art", "Custom", "Ground")


def load(name):
    return np.asarray(Image.open(os.path.join(GROUND, name)).convert("RGB"))


def run(*args):
    with contextlib.redirect_stdout(io.StringIO()) as out:
        code = t.main(list(args))
    return code, out.getvalue()


def waves():
    """A 32 px texture that repeats exactly."""
    y, x = np.mgrid[0:32, 0:32]
    v = 128 + 40 * np.sin(2 * np.pi * x / 32) + 30 * np.cos(2 * np.pi * y / 16)
    return np.dstack([v, v * 0.8, v * 0.6]).astype(np.uint8)


def failing(results):
    return [r for r in results if r["seam"] > r["limit"]]


class TileTest(unittest.TestCase):
    def test_a_repeating_texture_passes(self):
        self.assertEqual(failing(t.check_tiles([[waves()]])), [])

    def test_a_brightness_ramp_fails_only_across_the_ramp(self):
        ramp = np.repeat(np.linspace(40, 200, 32).astype(np.uint8)[None, :, None], 32, 0).repeat(3, 2)
        self.assertEqual({r["axis"] for r in failing(t.check_tiles([[ramp]]))}, {"x"})

    def test_a_strip_only_has_to_repeat_sideways(self):
        wall = np.repeat(np.linspace(40, 200, 96).astype(np.uint8)[:, None, None], 128, 1).repeat(3, 2)
        self.assertEqual(failing(t.check_tiles([[wall]], axes=("x",))), [])
        self.assertTrue(failing(t.check_tiles([[wall]], axes=("y",))))

    def test_variants_must_also_fit_each_other(self):
        row = [waves(), (waves().astype(int) + 60).clip(0, 255).astype(np.uint8)]
        self.assertEqual(failing(t.check_tiles([row])), [])
        self.assertTrue(failing(t.check_tiles([row], variants=True)))

    def test_a_picture_that_is_not_whole_tiles_is_refused(self):
        with self.assertRaisesRegex(ValueError, "not a whole number"):
            t.split(np.zeros((32, 40, 3), np.uint8), 32, 32)


class WangTest(unittest.TestCase):
    def test_every_ground_sheet_has_the_piece_order_it_claims(self):
        sheets = [f for f in os.listdir(GROUND) if f.endswith("-gecis-16.png")]
        self.assertGreaterEqual(len(sheets), 7)
        for name in sheets:
            self.assertEqual(t.check_wang_layout(t.wang_pieces(load(name))), [], name)

    def test_two_swapped_pieces_are_found(self):
        pieces = t.wang_pieces(load("kum-su-gecis-16.png"))
        pieces[(8, 0)], pieces[(1, 0)] = pieces[(1, 0)], pieces[(8, 0)]
        wrong = t.check_wang_layout(pieces)
        self.assertTrue(any(line.startswith("piece 8 ") for line in wrong))
        self.assertTrue(any(line.startswith("piece 1 ") for line in wrong))

    def test_only_agreeing_corners_are_neighbours(self):
        pieces = {(i, 0): np.zeros((32, 32, 3), np.uint8) for i in range(16)}
        # For every left piece two corners are fixed, so 4 pieces can follow it; the same downwards.
        self.assertEqual(len(t.check_wang_seams(pieces)), 16 * 4 * 2)

    def test_a_wrong_size_is_refused(self):
        with self.assertRaisesRegex(ValueError, "128 px high"):
            t.wang_pieces(np.zeros((128, 100, 3), np.uint8))


class CommandTest(unittest.TestCase):
    def test_todays_ground_variants_pass_with_small_seams(self):
        with tempfile.TemporaryDirectory() as tmp:
            out = os.path.join(tmp, "p.png")
            code, text = run(os.path.join(GROUND, "zemin-cesitler.png"), "--variants", "--out", out)
            self.assertEqual(code, 0, text)
            self.assertIn("PASS", text)
            self.assertTrue(os.path.exists(out))
        results = t.check_tiles(t.split(load("zemin-cesitler.png"), 32, 32), variants=True)
        self.assertLess(np.mean([r["seam"] for r in results]), 8)

    def test_the_sets_the_map_uses_pass(self):
        with tempfile.TemporaryDirectory() as tmp:
            for name in ("cimen-toprak", "kum-cimen", "kum-su", "tas-cimen", "tas-kum"):
                code, text = run(os.path.join(GROUND, name + "-gecis-16.png"), "--wang", "--out", os.path.join(tmp, "p.png"))
                self.assertEqual(code, 0, text)

    def test_a_big_picture_is_reduced_first(self):
        big = Image.fromarray(waves()).resize((256, 256), Image.NEAREST)
        self.assertTrue((np.asarray(t.shrink(big, 32, 32, palette=False)) == waves()).all())
        with open(os.path.join(t.HERE, "cozy_palette.json")) as f:
            palette = {tuple(int(c[i:i + 2], 16) for i in (1, 3, 5)) for c in json.load(f)["colors"]}
        used = {tuple(c) for c in np.asarray(t.shrink(big, 32, 32)).reshape(-1, 3).tolist()}
        self.assertLessEqual(used, palette)
        with tempfile.TemporaryDirectory() as tmp:
            path = os.path.join(tmp, "ai.png")
            big.save(path)
            code, text = run(path, "--shrink", "32x32", "--own-colors")
            self.assertEqual(code, 0, text)
            with Image.open(os.path.join(tmp, "ai-32x32.png")) as reduced:
                self.assertEqual(reduced.size, (32, 32))


if __name__ == "__main__":
    unittest.main()
