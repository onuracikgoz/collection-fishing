#!/usr/bin/env python3
"""Builds content/maps/lake.json from the shapes in content/maps/layout-v1.json.

Usage: python3 tools/mapgen/build.py            write lake.json
       python3 tools/mapgen/build.py --check    fail if lake.json is not up to date

Edit the layout, never lake.json. See docs/araclar/harita-editoru.md. Named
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


def reachable_from(rows, start):
    width, height = len(rows[0]), len(rows)
    seen = {start}
    queue = deque([start])
    while queue:
        x, y = queue.popleft()
        for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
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
    walk = reachable_from(rows, tile(layout["spawn"]))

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

    rows = ["".join(r) for r in grid]
    errors += check_layout(layout, rows)
    if errors:
        raise ValueError("\n".join(errors[:30]))
    return {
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
    parser = argparse.ArgumentParser(description="Build a map file from a layout.")
    parser.add_argument("--layout", default=LAYOUT)
    parser.add_argument("--out", default=OUT)
    parser.add_argument("--check", action="store_true", help="do not write; fail if the map file is out of date")
    args = parser.parse_args(argv)
    try:
        text = dump(build(json.loads(Path(args.layout).read_text(encoding="utf-8"))))
    except (OSError, ValueError, KeyError) as error:
        sys.exit(f"error:\n{error}")
    out = Path(args.out)
    if args.check:
        if not out.exists() or out.read_text(encoding="utf-8") != text:
            sys.exit(f"{out} is out of date: run python3 tools/mapgen/build.py")
        print(f"{out} is up to date")
        return
    out.write_text(text, encoding="utf-8")
    print(f"wrote {out}")


if __name__ == "__main__":
    main()
