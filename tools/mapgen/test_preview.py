"""Tests for preview.py. Run: python3 tools/mapgen/test_preview.py"""
import contextlib
import io
import json
import tempfile
import unittest
from pathlib import Path

from PIL import Image

import preview

TINY = {
    "id": "tiny", "width": 4, "height": 3, "spawn": {"x": 0.5, "y": 0.5},
    "rows": ["....", ".#~.", "...."], "points": [],
}


class LoadTest(unittest.TestCase):
    def test_bad_rows(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "bad.json"
            for rows in (["....", "....", "..."], ["....", "..x.", "...."]):
                path.write_text(json.dumps({**TINY, "rows": rows}))
                with self.assertRaises(ValueError):
                    preview.load_map(path)

    def test_regions_for_another_size_are_skipped(self):
        with contextlib.redirect_stderr(io.StringIO()):
            self.assertEqual(preview.load_regions(preview.REGIONS_FILE, TINY), [])


class LayoutTest(unittest.TestCase):
    def test_layout_layers_only_for_the_map_they_were_made_for(self):
        self.assertIsNone(preview.load_layout_layers(preview.LAYOUT_FILE, TINY))
        layers = preview.load_layout_layers(preview.LAYOUT_FILE, preview.load_map(preview.MAP_FILE))
        self.assertEqual([p for p, _, _ in layers["pieces"] if not (preview.ART_DIR / (p + ".png")).exists()], [])

    def test_labels_do_not_overlap(self):
        taken = []
        boxes = [preview.place_label(50 + dx, 50, 40, 10, taken, (200, 200)) for dx in (0, 4, 8, 12, 16)]
        for i, a in enumerate(boxes):
            for b in boxes[i + 1:]:
                self.assertFalse(preview.overlaps(a, b), (a, b))
        self.assertEqual(boxes[0], (30, 52, 70, 62))  # a lone label sits just below its dot


class RenderTest(unittest.TestCase):
    def test_tile_colours(self):
        image = preview.render({**TINY, "spawn": {"x": 3.5, "y": 2.5}}, scale=40)
        self.assertEqual(image.width, 160)
        self.assertEqual(image.getpixel((60, 60)), preview.BLOCKED)
        self.assertEqual(image.getpixel((100, 60)), preview.WATER)
        self.assertEqual(image.getpixel((20, 100)), preview.GROUND)

    def test_command_writes_png(self):
        with tempfile.TemporaryDirectory() as tmp:
            out = Path(tmp) / "out.png"
            with contextlib.redirect_stdout(io.StringIO()):
                preview.main([str(out), "--scale", "4"])
            data = preview.load_map(preview.MAP_FILE)
            with Image.open(out) as image:
                self.assertEqual(image.width, data["width"] * 4)
                self.assertGreater(image.height, data["height"] * 4)


if __name__ == "__main__":
    unittest.main()
