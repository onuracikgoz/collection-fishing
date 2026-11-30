"""Tests for build.py. Run: python3 tools/mapgen/test_build.py"""
import json
import unittest

import build

# 12 x 8: a pond on the right, a house block on the left.
LAYOUT = {
    "id": "tiny", "width": 12, "height": 8, "spawn": {"x": 0.5, "y": 0.5},
    "points": [{"id": "bank", "kind": "bank", "x": 3.5, "y": 6.5}],
    "seats": [],
    "water_shapes": [{"rect": [7, 1, 4, 6]}],
    "decks": [{"rect": [7, 3, 2, 1]}],
    "waters": [{"id": "pier", "x": 7, "y": 2, "w": 3, "h": 3}, {"id": "pond", "x": 7, "y": 1, "w": 4, "h": 6}],
    "roads": [{"kind": "dirt", "width": 1, "line": [[0.5, 3.5], [8.5, 3.5]]}],
    "blocked": [],
    "pieces": [{"art": "Buildings/hut", "x": 3.5, "y": 6, "block": [[-1.5, -1, 3, 1]]}],
}


def layout(**changes):
    return {**json.loads(json.dumps(LAYOUT)), **changes}


class ShapeTest(unittest.TestCase):
    def test_shapes_take_tiles_by_their_centre(self):
        self.assertEqual(build.shape_tiles({"rect": [1, 1, 2, 1]}, 5, 5), {(1, 1), (2, 1)})
        self.assertEqual(build.shape_tiles({"ellipse": [2.5, 2.5, 1, 1]}, 5, 5), {(2, 2), (1, 2), (3, 2), (2, 1), (2, 3)})
        self.assertEqual(build.shape_tiles({"line": [[0, 0.5], [3, 0.5]], "width": 1}, 5, 5), {(0, 0), (1, 0), (2, 0), (3, 0)})  # round ends
        self.assertEqual(build.shape_tiles({"polygon": [[0, 0], [3, 0], [0, 3]]}, 5, 5), {(0, 0), (1, 0), (0, 1)})


class BuildTest(unittest.TestCase):
    def test_water_decks_and_blocks(self):
        rows = build.build(layout())["rows"]
        self.assertEqual(rows[2], ".......~~~~.")
        self.assertEqual(rows[3], ".........~~.")  # the deck is walkable
        self.assertEqual(rows[5], "..###..~~~~.")

    def test_blocks_move_with_their_piece(self):
        moved = layout()
        moved["pieces"][0]["x"] += 1
        self.assertEqual(build.build(moved)["rows"][5], "...###.~~~~.")

    def assertBuildFails(self, message, **changes):
        with self.assertRaisesRegex(ValueError, message):
            build.build(layout(**changes))

    def test_layout_mistakes(self):
        hut = LAYOUT["pieces"][0]
        self.assertBuildFails("not on whole tiles", pieces=[{**hut, "x": 4}])
        self.assertBuildFails("on water or a deck", pieces=[{**hut, "x": 8.5}])
        self.assertBuildFails("overlaps Buildings/hut", pieces=[hut, hut])
        self.assertBuildFails("dirt road is cut at 4,3", blocked=[[4, 3, 1, 1]])
        self.assertBuildFails("point bank cannot be walked to", blocked=[[2, 6, 1, 2], [3, 7, 1, 1], [4, 6, 1, 2]],
                              pieces=[{**hut, "y": 7}])
        self.assertBuildFails("is in no named water", waters=[LAYOUT["waters"][0]])
        self.assertBuildFails("water far: no reachable spot",
                              waters=[{"id": "far", "x": 10, "y": 6, "w": 1, "h": 1}] + LAYOUT["waters"],
                              decks=[], roads=[], blocked=[[6, 0, 1, 8], [11, 0, 1, 8], [7, 0, 4, 1], [7, 7, 4, 1]])


class ClientTest(unittest.TestCase):
    def test_ground_paints_roads_sand_and_water(self):
        painted = layout(ground=[{"kind": "sand", "rect": [0, 2, 12, 2]}])
        rows = build.ground_rows(painted)
        self.assertEqual(rows[0], "............")
        self.assertEqual(rows[2], "NNNNNNN~~~~N")
        self.assertEqual(rows[3], "DDDDDDD~~~~N")  # the road lies over the sand, the water goes on under the deck
        with self.assertRaisesRegex(ValueError, "unknown ground kinds"):
            build.ground_rows(layout(ground=[{"kind": "lava", "rect": [0, 0, 1, 1]}]))

    def test_planks_are_whole_rects(self):
        self.assertEqual(build.plank_rects(layout()), [(7, 3, 2, 1)])
        with self.assertRaisesRegex(ValueError, "must be a rect"):
            build.plank_rects(layout(decks=[{"line": [[0, 0], [1, 1]], "width": 1}]))

    def test_merged_rects_cover_exactly_the_tiles(self):
        rows = ["##..~", "##..~", "#..~~", "....."]
        covered = [(x, y) for rx, ry, w, h in build.merge_rects(rows, "#~") for y in range(ry, ry + h) for x in range(rx, rx + w)]
        self.assertEqual(sorted(covered), sorted((x, y) for y, r in enumerate(rows) for x, c in enumerate(r) if c != "."))
        self.assertEqual(build.merge_rects(["##", "##"], "#"), [(0, 0, 2, 2)])


class GeneratedFilesTest(unittest.TestCase):
    def test_generated_files_are_what_the_layout_builds(self):
        """After editing layout-v1.json run build.py; never edit lake.json or the client's copies."""
        for path, text in build.outputs(json.loads(build.LAYOUT.read_text(encoding="utf-8"))).items():
            self.assertEqual(path.read_text(encoding="utf-8"), text, path.name)


if __name__ == "__main__":
    unittest.main()
