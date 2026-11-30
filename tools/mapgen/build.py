#!/usr/bin/env python3
"""Builds content/maps/lake.json from the shapes in content/maps/layout-v1.json,
and the client's two copies of it (LakeMapData.cs, LakeMapDrawing.cs).

Usage: python3 tools/mapgen/build.py            write the three files
       python3 tools/mapgen/build.py --check    fail if one is not up to date

Edit the layout, never the generated files. See docs/araclar/harita-editoru.md. Named
waters, points and seats are copied as written; the server checks them again
when it loads the map (server/src/rules/mapFile.ts).
"""
import argparse
import json
import math
import sys
from collections import deque
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
LAYOUT = ROOT / "content/maps/layout-v1.json"
OUT = ROOT / "content/maps/lake.json"
CLIENT_DIR = ROOT / "client/Assets/Scripts/World"
CLIENT_COLLISION = CLIENT_DIR / "LakeMapData.cs"
CLIENT_DRAWING = CLIENT_DIR / "LakeMapDrawing.cs"

# What the client paints on a tile (LakeMap.Ground). Where kinds meet, the later one here wins.
GROUND_GRASS = "."
GROUND_KINDS = {"sand": "N", "path": "D", "dirt": "D", "stone": "S"}

WALK, BLOCK, WATER = ".", "#", "~"
CAST_STAND = 1.5  # a player fishes from at most this far from water (server FISHING config)


def segment_distance(px, py, ax, ay, bx, by):
    dx, dy = bx - ax, by - ay
    length = dx * dx + dy * dy
    t = 0.0 if length == 0 else max(0.0, min(1.0, ((px - ax) * dx + (py - ay) * dy) / length))
    return math.hypot(px - ax - t * dx, py - ay - t * dy)


def shape_tiles(shape, width, height):
    """The tiles whose centre is inside an ellipse, rect, polygon or thick line."""
    if "rect" in shape:
        x, y, w, h = shape["rect"]
        inside = lambda px, py: x <= px < x + w and y <= py < y + h
    elif "ellipse" in shape:
        cx, cy, rx, ry = shape["ellipse"]
        inside = lambda px, py: ((px - cx) / rx) ** 2 + ((py - cy) / ry) ** 2 <= 1
    elif "polygon" in shape:
        corners = shape["polygon"]

        def inside(px, py):
            hit = False
            for (ax, ay), (bx, by) in zip(corners, corners[1:] + corners[:1]):
                if (ay > py) != (by > py) and px < ax + (py - ay) * (bx - ax) / (by - ay):
                    hit = not hit
            return hit
    elif "line" in shape:
        pts, half = shape["line"], shape["width"] / 2

        def inside(px, py):
            return any(segment_distance(px, py, *a, *b) <= half for a, b in zip(pts, pts[1:]))
    else:
        raise ValueError(f"unknown shape {shape}")
    return {(x, y) for y in range(height) for x in range(width) if inside(x + 0.5, y + 0.5)}


def piece_blocks(piece):
    """A piece's blocked rects in map tiles. They are written relative to its feet, so they move with it."""
    out = []
    for dx, dy, w, h in piece.get("block", []):
        x, y = piece["x"] + dx, piece["y"] + dy
        if x != int(x) or y != int(y):
            raise ValueError(f"{piece['art']} at {piece['x']},{piece['y']}: block {[dx, dy, w, h]} is not on whole tiles")
        out.append((int(x), int(y), w, h))
    return out


def area_rects(layout):
    """The outdoor area and every venue as (x, y, w, h); None for a map without venues."""
    if not layout.get("interiors"):
        return None
    out = layout["outdoor"]
    return [(0, 0, out["w"], out["h"])] + [(r["x"], r["y"], r["w"], r["h"]) for r in layout["interiors"]]


def in_rects(rects, x, y):
    return any(rx <= x < rx + w and ry <= y < ry + h for rx, ry, w, h in rects)


def room_walls(room):
    """A venue's blocked tiles: the back wall, the two sides, the front wall with its entrance
    left open, and the furniture (`blocked`, relative to the room's north-west corner)."""
    x, y, w, h = room["x"], room["y"], room["w"], room["h"]
    gap_x, gap_w = room["entrance"]
    if not (0 < gap_x and gap_x + gap_w < w):
        raise ValueError(f"interior {room['id']}: the entrance must be inside the front wall")
    walls = {(x + dx, y + dy) for dx in range(w) for dy in range(room["back_wall"])}
    walls |= {(side, y + dy) for side in (x, x + w - 1) for dy in range(h)}
    walls |= {(x + dx, y + h - 1) for dx in range(w) if not gap_x <= dx < gap_x + gap_w}
    for bx, by, bw, bh in room.get("blocked", []):
        if not (0 <= bx and bx + bw <= w and 0 <= by and by + bh <= h):
            raise ValueError(f"interior {room['id']}: furniture {[bx, by, bw, bh]} leaves the room")
        walls |= {(x + bx + dx, y + by + dy) for dx in range(bw) for dy in range(bh)}
    return walls


def reachable_from(rows, start, links=()):
    """Tiles that can be reached on foot, stepping through any of `links` (pairs of tiles: doors)."""
    width, height = len(rows[0]), len(rows)
    jumps = {}
    for a, b in links:
        jumps.setdefault(a, []).append(b)
        jumps.setdefault(b, []).append(a)
    seen = {start}
    queue = deque([start])
    while queue:
        x, y = queue.popleft()
        for nx, ny in [(x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)] + jumps.get((x, y), []):
            if 0 <= nx < width and 0 <= ny < height and (nx, ny) not in seen and rows[ny][nx] == WALK:
                seen.add((nx, ny))
                queue.append((nx, ny))
    return seen


def water_owner(waters, x, y):
    for water in waters:
        if water["x"] <= x < water["x"] + water["w"] and water["y"] <= y < water["y"] + water["h"]:
            return water["id"]
    return None


def check_layout(layout, rows):
    """Mistakes in a layout that the server's file check does not look for."""
    errors = []
    width, height = layout["width"], layout["height"]
    tile = lambda p: (int(p["x"]), int(p["y"]))
    doors = layout.get("doors", [])
    walk = reachable_from(rows, tile(layout["spawn"]), [(tile(d["outside"]), tile(d["inside"])) for d in doors])

    for door in doors:
        for side in ("outside", "inside"):
            if tile(door[side]) not in walk or rows[int(door[side]["y"])][int(door[side]["x"])] != WALK:
                errors.append(f"door {door['id']}: the {side} point cannot be walked to")

    for kind, items in (("point", layout["points"]), ("seat", layout["seats"])):
        for item in items:
            if tile(item) not in walk:
                errors.append(f"{kind} {item['id']} cannot be walked to from the spawn")

    # Roads are only drawn, but nobody may find a hole in one: the middle of every road is walkable.
    for road in layout["roads"]:
        for (ax, ay), (bx, by) in zip(road.get("line", []), road.get("line", [])[1:]):
            steps = max(1, math.ceil(math.hypot(bx - ax, by - ay) * 4))
            for i in range(steps + 1):
                x, y = int(ax + (bx - ax) * i / steps), int(ay + (by - ay) * i / steps)
                if 0 <= x < width and 0 <= y < height and (x, y) not in walk:
                    errors.append(f"{road['kind']} road is cut at {x},{y}")
                    break

    owned = {w["id"]: [] for w in layout["waters"]}
    for y, row in enumerate(rows):
        for x, ch in enumerate(row):
            if ch != WATER:
                continue
            name = water_owner(layout["waters"], x, y)
            if name is None:
                errors.append(f"water tile {x},{y} is in no named water")
            else:
                owned[name].append((x, y))

    reach = math.ceil(CAST_STAND)
    for name, tiles in owned.items():
        ok = any(
            (x + dx, y + dy) in walk
            and math.hypot(max(abs(dx) - 0.5, 0), max(abs(dy) - 0.5, 0)) <= CAST_STAND
            for x, y in tiles for dx in range(-reach, reach + 1) for dy in range(-reach, reach + 1)
        )
        if not ok:
            errors.append(f"water {name}: no reachable spot to fish from")
    return errors


def build(layout):
    """The map file as a dict. Raises ValueError listing what is wrong with the layout."""
    width, height = layout["width"], layout["height"]
    grid = [[WALK] * width for _ in range(height)]
    water = set()
    for shape in layout["water_shapes"]:
        water |= shape_tiles(shape, width, height)
    # Piers, platforms and bridges are walkable ground over the water.
    decks = set()
    for shape in layout["decks"]:
        decks |= shape_tiles(shape, width, height)
    water -= decks
    for x, y in water:
        grid[y][x] = WATER

    errors = []
    taken = {}
    solids = [(p["art"], rect) for p in layout["pieces"] for rect in piece_blocks(p)]
    solids += [("blocked", tuple(r)) for r in layout.get("blocked", [])]
    for name, (bx, by, bw, bh) in solids:
        for y in range(by, by + bh):
            for x in range(bx, bx + bw):
                if not (0 <= x < width and 0 <= y < height):
                    errors.append(f"{name}: block leaves the map at {x},{y}")
                elif (x, y) in water or (x, y) in decks:
                    errors.append(f"{name}: block is on water or a deck at {x},{y}")
                elif (x, y) in taken:
                    errors.append(f"{name}: block overlaps {taken[(x, y)]} at {x},{y}")
                else:
                    taken[(x, y)] = name
                    grid[y][x] = BLOCK

    areas = area_rects(layout)
    if areas:
        outdoor = areas[:1]
        errors += [f"water at {x},{y} is outside the outdoor area and every venue" for x, y in sorted(water)
                   if not in_rects(areas, x, y)][:5]
        # Everything between the areas is solid; inside a venue its walls and furniture are.
        for y in range(height):
            for x in range(width):
                if not in_rects(areas, x, y):
                    grid[y][x] = BLOCK
        for room in layout["interiors"]:
            if in_rects(outdoor, room["x"], room["y"]):
                errors.append(f"interior {room['id']}: overlaps the outdoor area")
            for x, y in room_walls(room):
                grid[y][x] = BLOCK

    rows = ["".join(r) for r in grid]
    errors += check_layout(layout, rows)
    if errors:
        raise ValueError("\n".join(errors[:30]))
    data = {
        "format": 1,
        "id": layout["id"],
        "width": width,
        "height": height,
        "spawn": layout["spawn"],
        "rows": rows,
        "points": layout["points"],
        "waters": layout["waters"],
        "seats": layout["seats"],
    }
    if areas:
        data["outdoor"] = layout["outdoor"]
        data["interiors"] = [{k: r[k] for k in ("id", "x", "y", "w", "h")} for r in layout["interiors"]]
        data["doors"] = layout["doors"]
    return data


def ground_rows(layout, rows):
    """One character per tile: what the client paints there. Collision is not read from this:
    grass '.', sand 'N', dirt 'D', stone 'S', water '~' (also under piers and bridges)."""
    width, height = layout["width"], layout["height"]
    grid = [[GROUND_GRASS] * width for _ in range(height)]
    painted = layout.get("ground", []) + layout["roads"]
    for kind, char in GROUND_KINDS.items():
        for shape in painted:
            if shape["kind"] == kind:
                for x, y in shape_tiles(shape, width, height):
                    grid[y][x] = char
    unknown = {s["kind"] for s in painted} - set(GROUND_KINDS)
    if unknown:
        raise ValueError(f"unknown ground kinds {sorted(unknown)}")
    water = set().union(*(shape_tiles(s, width, height) for s in layout["water_shapes"]))
    for x, y in water:
        grid[y][x] = WATER
    # A venue's floor shows where one can walk; its walls have no art yet.
    for room in layout.get("interiors", []):
        for y in range(room["y"], room["y"] + room["h"]):
            for x in range(room["x"], room["x"] + room["w"]):
                if rows[y][x] == WALK:
                    grid[y][x] = GROUND_KINDS[room["floor"]]
    return ["".join(r) for r in grid]


def plank_rects(layout):
    """The piers, platform and bridges the client lays planks on, whole rectangles so their edges are straight."""
    for deck in layout["decks"]:
        if "rect" not in deck:
            raise ValueError(f"deck {deck.get('name', deck)}: must be a rect")
    return [tuple(deck["rect"]) for deck in layout["decks"]]


def merge_rects(rows, chars):
    """The tiles holding one of `chars` as rectangles: runs in a row, stacked while they match."""
    done, open_runs = [], {}
    for y, row in enumerate(rows + [""]):
        runs, x = [], 0
        while x < len(row):
            if row[x] in chars:
                start = x
                while x < len(row) and row[x] in chars:
                    x += 1
                runs.append((start, x - start))
            else:
                x += 1
        for run in list(open_runs):
            if run not in runs:
                top = open_runs.pop(run)
                done.append((run[0], top, run[1], y - top))
        for run in runs:
            open_runs.setdefault(run, y)
    return sorted(done, key=lambda r: (r[1], r[0]))


def cs_number(value):
    return f"{value:g}f"


def cs_class(header, body):
    lines = header + ["using UnityEngine;", "", "namespace CollectionGame.World", "{",
                      "    public static partial class LakeMap", "    {"] + body + ["    }", "}"]
    return "\n".join(lines) + "\n"


def client_collision(data):
    """LakeMapData.cs, in the shape the Unity map editor's Export also writes."""
    def rects(chars):
        return [f"            new RectInt({x}, {y}, {w}, {h})," for x, y, w, h in merge_rects(data["rows"], chars)]

    return cs_class(
        ["// Collision of content/maps/lake.json. Written by tools/mapgen/build.py; do not edit by hand."],
        [f"        public const int Width = {data['width']};",
         f"        public const int Height = {data['height']};",
         f"        public static readonly Vector2 Spawn = new Vector2({cs_number(data['spawn']['x'])}, {cs_number(data['spawn']['y'])});",
         "",
         "        /// <summary>Fishable water; also blocked.</summary>",
         "        public static readonly RectInt[] Water =",
         "        {"] + rects(WATER) + [
         "        };",
         "",
         "        /// <summary>Everything nobody can stand on: the water above and the other blocked tiles.</summary>",
         "        public static readonly RectInt[] Blocked =",
         "        {"] + rects(BLOCK + WATER) + [
         "        };",
         "",
         "        /// <summary>Fingerprint of the map prefab's markers at export time; 0 = not from a prefab.</summary>",
         "        public const int MarkerHash = 0;"])


def client_drawing(layout, data):
    """LakeMapDrawing.cs: what the client paints and where it puts the art and the chairs."""
    ground = [f'            "{row}",' for row in ground_rows(layout, data["rows"])]
    outdoor = data.get("outdoor", {"w": data["width"], "h": data["height"]})
    interiors = [f'            ("{r["id"]}", new RectInt({r["x"]}, {r["y"]}, {r["w"]}, {r["h"]})),' for r in data.get("interiors", [])]

    def side(s):
        return f'new Vector2({cs_number(s["x"])}, {cs_number(s["y"])}), "{s["dir"]}"'

    doors = [f'            ("{d["id"]}", "{d["interiorId"]}", {side(d["outside"])}, {side(d["inside"])}),' for d in data.get("doors", [])]
    planks = [f"            new RectInt({x}, {y}, {w}, {h})," for x, y, w, h in plank_rects(layout)]
    pieces = [f'            ("{p["art"]}", {cs_number(p["x"])}, {cs_number(p["y"])}),' for p in layout["pieces"]]
    seats = [f'            ("{s["id"]}", {cs_number(s["x"])}, {cs_number(s["y"])}, "{s["dir"]}"),' for s in data["seats"]]
    return cs_class(
        ["// How content/maps/lake.json looks, from content/maps/layout-v1.json.",
         "// Written by tools/mapgen/build.py; do not edit by hand."],
        ["        /// <summary>Size of the outdoor area, from (0, 0). The rest of the map holds the venues.</summary>",
         f"        public static readonly Vector2Int OutdoorSize = new Vector2Int({outdoor['w']}, {outdoor['h']});",
         "",
         "        /// <summary>Indoor venues (docs/protokol.md \"Kapılar ve iç mekanlar\").</summary>",
         "        public static readonly (string id, RectInt area)[] Interiors =",
         "        {"] + interiors + [
         "        };",
         "",
         "        public static readonly (string id, string interiorId, Vector2 outside, string outsideDir, Vector2 inside, string insideDir)[] Doors =",
         "        {"] + doors + [
         "        };",
         "",
         "        /// <summary>One row per tile row, one character per tile: grass '.', sand 'N', dirt 'D',",
         "        /// stone 'S', water '~' (also under piers and bridges). Drawing only.</summary>",
         "        public static readonly string[] Ground =",
         "        {"] + ground + [
         "        };",
         "",
         "        /// <summary>Piers, the platform and bridges: planks are drawn over these. Their tiles are walkable.</summary>",
         "        public static readonly RectInt[] Planks =",
         "        {"] + planks + [
         "        };",
         "",
         "        /// <summary>Art under Assets/Art/Custom/ without \".png\"; x, y is its bottom-centre in server tiles.</summary>",
         "        public static readonly (string art, float x, float y)[] Pieces =",
         "        {"] + pieces + [
         "        };",
         "",
         "        /// <summary>The map file's chairs (docs/protokol.md \"Oturma\").</summary>",
         "        public static readonly (string id, float x, float y, string dir)[] SeatSpots =",
         "        {"] + seats + [
         "        };"])


def outputs(layout):
    """Every generated file's text, by path."""
    data = build(layout)
    return {OUT: dump(data), CLIENT_COLLISION: client_collision(data), CLIENT_DRAWING: client_drawing(layout, data)}


def dump(data):
    """JSON with one map row, point, water or seat per line, so diffs stay readable."""
    parts = []
    for key, value in data.items():
        if isinstance(value, list):
            body = "[\n" + ",\n".join("    " + json.dumps(v, ensure_ascii=False) for v in value) + "\n  ]"
        else:
            body = json.dumps(value, ensure_ascii=False)
        parts.append(f'  "{key}": {body}')
    return "{\n" + ",\n".join(parts) + "\n}\n"


def main(argv=None):
    parser = argparse.ArgumentParser(description="Build the map file and the client's copies from a layout.")
    parser.add_argument("--check", action="store_true", help="do not write; fail if a generated file is out of date")
    args = parser.parse_args(argv)
    try:
        files = outputs(json.loads(LAYOUT.read_text(encoding="utf-8")))
    except (OSError, ValueError, KeyError) as error:
        sys.exit(f"error:\n{error}")
    if args.check:
        stale = [str(p) for p, text in files.items() if not p.exists() or p.read_text(encoding="utf-8") != text]
        if stale:
            sys.exit("out of date, run python3 tools/mapgen/build.py:\n" + "\n".join(stale))
        print("map files are up to date")
        return
    for path, text in files.items():
        path.write_text(text, encoding="utf-8")
        print(f"wrote {path.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
