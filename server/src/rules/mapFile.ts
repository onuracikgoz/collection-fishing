// Reads a map file (content/maps/*.json, docs/protokol.md "Harita dosyası") into MapData.
// Pure functions, no Nakama dependency.
import { areaAt, Door, Interior, OUTDOORS } from './interiors';
import { MapData, Rect, WaterArea } from './map';

export const MAP_FORMAT = 1;

export const POINT_KINDS = ['bank', 'craftsman', 'shop', 'board', 'rest', 'market'] as const;
export type PointKind = (typeof POINT_KINDS)[number];

export interface MapPoint {
  id: string;
  kind: PointKind;
  x: number;
  y: number;
}

export const SEAT_DIRS = ['up', 'down', 'left', 'right'] as const;

/** A place to sit (a chair): x, y is the chair's foot point and where the sitter stands; dir is where they face. */
export interface MapSeat {
  id: string;
  x: number;
  y: number;
  dir: (typeof SEAT_DIRS)[number];
}

export interface MapFile {
  format: number;
  id: string;
  width: number;
  height: number;
  spawn: { x: number; y: number };
  /** One string per row, one character per tile: '.' walkable, '#' blocked, '~' water. */
  rows: string[];
  points: MapPoint[];
  /**
   * Named waters, optional. A water tile inside a rect belongs to that water
   * (items' `waters` field); where rects overlap, the first one listed wins.
   * When given, every water tile must be inside at least one.
   */
  waters?: WaterArea[];
  /** Chairs and benches, optional (docs/protokol.md "Oturma"). */
  seats?: MapSeat[];
  /**
   * Indoor venues, optional (docs/protokol.md "Kapılar ve iç mekanlar"): the three
   * come together or not at all. `outdoor` is the size of the outdoor area from (0, 0).
   */
  outdoor?: { w: number; h: number };
  interiors?: Interior[];
  doors?: Door[];
}

export interface LoadedMap {
  id: string;
  data: MapData;
  points: MapPoint[];
  seats: MapSeat[];
  /** Missing on a map without venues: then all of it is outdoors. */
  outdoor?: { w: number; h: number };
  interiors: Interior[];
  doors: Door[];
}

const WALK = '.';
const BLOCK = '#';
const WATER = '~';

function isPos(p: unknown): p is { x: number; y: number } {
  const o = p as { x?: unknown; y?: unknown } | null;
  return !!o && typeof o.x === 'number' && typeof o.y === 'number' && isFinite(o.x) && isFinite(o.y);
}

/** Every problem with the file, empty if it is usable. `required` lists point ids the server needs. */
export function checkMapFile(file: MapFile, required: string[] = []): string[] {
  const errors: string[] = [];
  if (!file || typeof file !== 'object') return ['not an object'];
  if (file.format !== MAP_FORMAT) errors.push(`format ${file.format} is not ${MAP_FORMAT}`);
  if (typeof file.id !== 'string' || !file.id) errors.push('id missing');
  const { width, height } = file;
  if (!Number.isInteger(width) || width <= 0 || !Number.isInteger(height) || height <= 0) {
    errors.push('width and height must be positive integers');
    return errors;
  }
  if (!Array.isArray(file.rows) || file.rows.length !== height) {
    errors.push(`rows: expected ${height}, got ${Array.isArray(file.rows) ? file.rows.length : 'none'}`);
    return errors;
  }
  file.rows.forEach((row, y) => {
    if (typeof row !== 'string' || row.length !== width) {
      errors.push(`row ${y}: expected ${width} characters`);
      return;
    }
    const bad = row.split('').findIndex((c) => c !== WALK && c !== BLOCK && c !== WATER);
    if (bad >= 0) errors.push(`row ${y}: unknown character '${row[bad]}' at x ${bad}`);
  });
  if (errors.length) return errors;

  const walkable = (p: { x: number; y: number }) =>
    p.x >= 0 && p.y >= 0 && p.x < width && p.y < height && file.rows[Math.floor(p.y)][Math.floor(p.x)] === WALK;

  if (!isPos(file.spawn)) errors.push('spawn missing');
  else if (!walkable(file.spawn)) errors.push('spawn is not on a walkable tile');

  const points = Array.isArray(file.points) ? file.points : [];
  if (!Array.isArray(file.points)) errors.push('points missing');
  const seen: Record<string, true> = {};
  for (const p of points) {
    const name = p && typeof p.id === 'string' ? p.id : '?';
    if (!p || typeof p.id !== 'string' || !p.id) errors.push('point without id');
    else if (seen[p.id]) errors.push(`point ${p.id}: id repeats`);
    else seen[p.id] = true;
    if (!p || (POINT_KINDS as readonly string[]).indexOf(p.kind) < 0) errors.push(`point ${name}: unknown kind`);
    if (!isPos(p)) errors.push(`point ${name}: x / y missing`);
    else if (!walkable(p)) errors.push(`point ${name}: not on a walkable tile`);
  }
  for (const id of required) if (!seen[id]) errors.push(`point ${id} is required`);
  errors.push(...checkWaters(file));
  errors.push(...checkSeats(file, walkable));
  errors.push(...checkVenues(file, walkable));
  return errors;
}

const AREA_ID = /^[a-z0-9_]{1,32}$/;

/** Indoor venues and their doors. The checks that need config are checkAreaRules (rules/interiors.ts). */
function checkVenues(file: MapFile, walkable: (p: { x: number; y: number }) => boolean): string[] {
  const given = [file.outdoor, file.interiors, file.doors].filter((v) => v !== undefined).length;
  if (given === 0) return [];
  if (given !== 3) return ['outdoor, interiors and doors come together'];
  const { outdoor, interiors, doors, width, height, rows } = file;
  if (!Array.isArray(interiors) || !Array.isArray(doors)) return ['interiors and doors must be lists'];
  const inside = (r: Rect) =>
    [r.x, r.y, r.w, r.h].every((v) => Number.isInteger(v)) && r.w > 0 && r.h > 0 && r.x >= 0 && r.y >= 0 && r.x + r.w <= width && r.y + r.h <= height;
  if (!outdoor || !inside({ x: 0, y: 0, w: outdoor.w, h: outdoor.h })) return ['outdoor must be a size inside the map'];

  const errors: string[] = [];
  const venues: Record<string, true> = {};
  for (const i of interiors) {
    const name = i && typeof i.id === 'string' ? i.id : '?';
    if (!i || typeof i.id !== 'string' || !AREA_ID.test(i.id)) errors.push(`interior ${name}: id must be lowercase letters, digits or _`);
    else if (venues[i.id]) errors.push(`interior ${i.id}: id repeats`);
    else venues[i.id] = true;
    if (!i || !inside(i)) errors.push(`interior ${name}: rect must be whole tiles inside the map`);
  }
  if (errors.length) return errors;

  // Everything between the areas is wall, so nobody can walk from one to another.
  const areas: Rect[] = [{ x: 0, y: 0, w: outdoor.w, h: outdoor.h }, ...interiors];
  for (let y = 0; y < height; y++) {
    for (let x = 0; x < width; x++) {
      if (rows[y][x] !== BLOCK && !areas.some((a) => x >= a.x && x < a.x + a.w && y >= a.y && y < a.y + a.h)) {
        return [`tile ${x},${y} is outside every area and must be '#'`];
      }
    }
  }

  const inOutdoor = (p: { x: number; y: number }) => p.x >= 0 && p.y >= 0 && p.x < outdoor.w && p.y < outdoor.h;
  if (isPos(file.spawn) && !inOutdoor(file.spawn)) errors.push('spawn must be outdoors');
  for (const p of file.points || []) {
    if (p && p.kind === 'market' && isPos(p) && !inOutdoor(p)) errors.push(`point ${p.id}: the market must be outdoors`);
  }

  const seen: Record<string, true> = {};
  const used: Record<string, true> = {};
  for (const d of doors) {
    const name = d && typeof d.id === 'string' ? d.id : '?';
    if (!d || typeof d.id !== 'string' || !AREA_ID.test(d.id)) errors.push(`door ${name}: id must be lowercase letters, digits or _`);
    else if (seen[d.id]) errors.push(`door ${d.id}: id repeats`);
    else seen[d.id] = true;
    const known = !!d && typeof d.interiorId === 'string' && venues[d.interiorId] === true;
    if (!known) errors.push(`door ${name}: unknown interiorId`);
    else used[d.interiorId] = true;
    for (const side of ['outside', 'inside'] as const) {
      const s = d ? d[side] : undefined;
      if (!s || !isPos(s)) {
        errors.push(`door ${name}: ${side} x / y missing`);
        continue;
      }
      if ((SEAT_DIRS as readonly string[]).indexOf(s.dir) < 0) errors.push(`door ${name}: ${side} dir must be up, down, left or right`);
      if (!walkable(s)) errors.push(`door ${name}: ${side} is not on a walkable tile`);
      if (side === 'outside' && !(inOutdoor(s) && areaAt(interiors, s.x, s.y) === OUTDOORS)) errors.push(`door ${name}: outside must be outdoors`);
      if (side === 'inside' && known && areaAt(interiors, s.x, s.y) !== d.interiorId) errors.push(`door ${name}: inside must be in ${d.interiorId}`);
    }
  }
  for (const id in venues) if (!used[id]) errors.push(`interior ${id}: has no door`);
  return errors;
}

function checkSeats(file: MapFile, walkable: (p: { x: number; y: number }) => boolean): string[] {
  if (file.seats === undefined) return [];
  if (!Array.isArray(file.seats)) return ['seats must be a list'];
  const errors: string[] = [];
  const seen: Record<string, true> = {};
  for (const s of file.seats) {
    const name = s && typeof s.id === 'string' ? s.id : '?';
    if (!s || typeof s.id !== 'string' || !s.id) errors.push('seat without id');
    else if (seen[s.id]) errors.push(`seat ${s.id}: id repeats`);
    else seen[s.id] = true;
    if (!s || (SEAT_DIRS as readonly string[]).indexOf(s.dir) < 0) errors.push(`seat ${name}: dir must be up, down, left or right`);
    if (!isPos(s)) errors.push(`seat ${name}: x / y missing`);
    else if (!walkable(s)) errors.push(`seat ${name}: not on a walkable tile`);
  }
  return errors;
}

const WATER_ID = /^[a-z0-9_]{1,32}$/;

/** Named waters: valid ids and rects, each owns a water tile, and no water tile is left unnamed. */
function checkWaters(file: MapFile): string[] {
  if (file.waters === undefined) return [];
  if (!Array.isArray(file.waters)) return ['waters must be a list'];
  if (file.waters.length === 0) return [];
  if (file.waters.length > 255) return ['waters: at most 255'];
  const errors: string[] = [];
  const { width, height, rows } = file;
  const named: boolean[] = new Array(width * height).fill(false);
  const seen: Record<string, true> = {};
  for (const a of file.waters) {
    const name = a && typeof a.id === 'string' ? a.id : '?';
    if (!a || typeof a.id !== 'string' || !WATER_ID.test(a.id)) {
      errors.push(`water ${name}: id must be lowercase letters, digits or _`);
      continue;
    }
    if (seen[a.id]) {
      errors.push(`water ${a.id}: id repeats`);
      continue;
    }
    seen[a.id] = true;
    const ints = [a.x, a.y, a.w, a.h].every((v) => Number.isInteger(v));
    if (!ints || a.w <= 0 || a.h <= 0 || a.x < 0 || a.y < 0 || a.x + a.w > width || a.y + a.h > height) {
      errors.push(`water ${a.id}: rect must be whole tiles inside the map`);
      continue;
    }
    let tiles = 0;
    for (let y = a.y; y < a.y + a.h; y++) {
      for (let x = a.x; x < a.x + a.w; x++) {
        if (rows[y][x] !== WATER) continue;
        const i = y * width + x;
        if (named[i]) continue; // an earlier water has it
        named[i] = true;
        tiles++;
      }
    }
    if (tiles === 0) errors.push(`water ${a.id}: no water tile of its own`);
  }
  if (errors.length) return errors.slice(0, 10);
  for (let y = 0; y < height; y++) {
    for (let x = 0; x < width; x++) {
      if (rows[y][x] === WATER && !named[y * width + x]) return [`water tile ${x},${y} has no name`];
    }
  }
  return [];
}

/** Joins runs of the same character in a row into 1-tile-high rectangles. */
function runs(rows: string[], ch: string): Rect[] {
  const out: Rect[] = [];
  rows.forEach((row, y) => {
    let x = 0;
    while (x < row.length) {
      if (row[x] !== ch) {
        x++;
        continue;
      }
      const start = x;
      while (x < row.length && row[x] === ch) x++;
      out.push({ x: start, y, w: x - start, h: 1 });
    }
  });
  return out;
}

/** Checks the file and turns it into the collision data the rules use. Throws if the file is broken. */
export function loadMapFile(file: MapFile, required: string[] = []): LoadedMap {
  const errors = checkMapFile(file, required);
  if (errors.length) throw new Error(`map ${file && file.id}: ${errors.join('; ')}`);
  const water = runs(file.rows, WATER);
  return {
    id: file.id,
    data: {
      width: file.width,
      height: file.height,
      spawn: { x: file.spawn.x, y: file.spawn.y },
      blocked: runs(file.rows, BLOCK).concat(water),
      water,
      waterAreas: (file.waters || []).map((a) => ({ id: a.id, x: a.x, y: a.y, w: a.w, h: a.h })),
    },
    points: file.points.map((p) => ({ id: p.id, kind: p.kind, x: p.x, y: p.y })),
    seats: (file.seats || []).map((s) => ({ id: s.id, x: s.x, y: s.y, dir: s.dir })),
    outdoor: file.outdoor ? { w: file.outdoor.w, h: file.outdoor.h } : undefined,
    interiors: (file.interiors || []).map((i) => ({ id: i.id, x: i.x, y: i.y, w: i.w, h: i.h })),
    doors: (file.doors || []).map((d) => ({
      id: d.id,
      interiorId: d.interiorId,
      outside: { x: d.outside.x, y: d.outside.y, dir: d.outside.dir },
      inside: { x: d.inside.x, y: d.inside.y, dir: d.inside.dir },
    })),
  };
}

export function pointById(map: LoadedMap, id: string): MapPoint {
  for (const p of map.points) if (p.id === id) return p;
  throw new Error(`map ${map.id}: no point ${id}`);
}
