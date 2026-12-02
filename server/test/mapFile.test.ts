import { describe, expect, it } from 'vitest';
import { BAG, DOORS, FISHING, INTERIORS, STASH, WATER } from '../src/config';
import { BANK_POINT, LAKE, LAKE_MAP } from '../src/data/lake-map';
import { checkCast } from '../src/rules/fishing';
import { areaAt, doorById, doorRefusal, OUTDOORS } from '../src/rules/interiors';
import { buildCollisionMap, isPathClear, isWalkable } from '../src/rules/map';
import { checkMapFile, loadMapFile, MapFile, pointById } from '../src/rules/mapFile';
import { BANDS, Band, bandAt, buildWaterMap, waterAt } from '../src/rules/water';

function file(over: Partial<MapFile> = {}): MapFile {
  return {
    format: 1,
    id: 'test',
    width: 6,
    height: 4,
    spawn: { x: 0.5, y: 0.5 },
    rows: ['......', '.##.~~', '....~~', '....~~'],
    points: [{ id: 'bank', kind: 'bank', x: 1.5, y: 3.5 }],
    ...over,
  };
}

describe('checkMapFile', () => {
  it('accepts a good file', () => {
    expect(checkMapFile(file(), ['bank'])).toEqual([]);
  });

  it('catches wrong sizes and unknown characters', () => {
    expect(checkMapFile(file({ rows: ['......', '......', '......'] }))[0]).toMatch(/rows: expected 4/);
    expect(checkMapFile(file({ rows: ['......', '.....', '......', '......'] }))[0]).toMatch(/row 1/);
    expect(checkMapFile(file({ rows: ['......', '..x...', '......', '......'] }))[0]).toMatch(/unknown character 'x'/);
    expect(checkMapFile(file({ format: 2 }))[0]).toMatch(/format/);
  });

  it('wants spawn and points on walkable tiles', () => {
    expect(checkMapFile(file({ spawn: { x: 1.5, y: 1.5 } }))).toContain('spawn is not on a walkable tile');
    expect(checkMapFile(file({ points: [{ id: 'bank', kind: 'bank', x: 4.5, y: 2.5 }] }))).toContain(
      'point bank: not on a walkable tile',
    );
    expect(checkMapFile(file({ points: [{ id: 'bank', kind: 'bank', x: 9, y: 1 }] }))).toContain(
      'point bank: not on a walkable tile',
    );
  });

  it('catches repeated ids, unknown kinds and missing required points', () => {
    const p = { id: 'a', kind: 'rest' as const, x: 0.5, y: 2.5 };
    expect(checkMapFile(file({ points: [p, p] }))).toContain('point a: id repeats');
    expect(checkMapFile(file({ points: [{ ...p, kind: 'disco' as never }] }))).toContain('point a: unknown kind');
    expect(checkMapFile(file({ points: [p] }), ['bank'])).toContain('point bank is required');
  });
});

describe('named waters', () => {
  const area = (id: string, x: number, y: number, w: number, h: number) => ({ id, x, y, w, h });

  it('are optional, but when given name every water tile once', () => {
    expect(checkMapFile(file({ waters: [] }))).toEqual([]);
    expect(checkMapFile(file({ waters: [area('gol', 4, 1, 2, 3)] }))).toEqual([]);
    expect(checkMapFile(file({ waters: [area('gol', 4, 1, 2, 2)] }))).toContain('water tile 4,3 has no name');
  });

  it('may overlap: the first one listed wins, and each needs a tile of its own', () => {
    const nested = file({ waters: [area('pier', 4, 1, 1, 1), area('gol', 4, 1, 2, 3)] });
    expect(checkMapFile(nested)).toEqual([]);
    const w = buildWaterMap(loadMapFile(nested).data, WATER);
    expect(waterAt(w, 4.5, 1.5)).toBe('pier');
    expect(waterAt(w, 5.5, 1.5)).toBe('gol');
    // Listed the other way round, the pier is swallowed whole.
    expect(checkMapFile(file({ waters: [area('gol', 4, 1, 2, 3), area('pier', 4, 1, 1, 1)] }))).toContain('water pier: no water tile of its own');
  });

  it('checks ids and rects', () => {
    expect(checkMapFile(file({ waters: [area('Göl', 4, 1, 2, 3)] }))[0]).toMatch(/water Göl: id/);
    expect(checkMapFile(file({ waters: [area('a', 4, 1, 2, 3), area('a', 4, 1, 1, 1)] }))).toContain('water a: id repeats');
    expect(checkMapFile(file({ waters: [area('a', 4, 1, 3, 3)] }))).toContain('water a: rect must be whole tiles inside the map');
    expect(checkMapFile(file({ waters: [area('a', 4, 1, 2, 3), area('dry', 0, 0, 2, 2)] }))).toContain('water dry: no water tile of its own');
  });

  it('tell which water the bobber is in', () => {
    const m = loadMapFile(file({ spawn: { x: 2.5, y: 0.5 }, rows: ['~~....', '~~....', '....~~', '....~~'], waters: [area('west', 0, 0, 2, 2), area('east', 4, 2, 2, 2)] }));
    const w = buildWaterMap(m.data, WATER);
    expect(waterAt(w, 0.5, 0.5)).toBe('west');
    expect(waterAt(w, 5.5, 3.5)).toBe('east');
    expect(waterAt(w, 2.5, 2.5)).toBeNull();
  });
});

describe('loadMapFile', () => {
  it('turns rows into blocked and water rectangles', () => {
    const m = loadMapFile(file());
    expect(m.data.water).toEqual([
      { x: 4, y: 1, w: 2, h: 1 },
      { x: 4, y: 2, w: 2, h: 1 },
      { x: 4, y: 3, w: 2, h: 1 },
    ]);
    const c = buildCollisionMap(m.data);
    expect(isWalkable(c, 0.5, 1.5)).toBe(true);
    expect(isWalkable(c, 1.5, 1.5)).toBe(false); // '#'
    expect(isWalkable(c, 2.9, 1.5)).toBe(false); // '#'
    expect(isWalkable(c, 4.5, 2.5)).toBe(false); // water
    expect(pointById(m, 'bank')).toEqual({ id: 'bank', kind: 'bank', x: 1.5, y: 3.5 });
  });

  it('throws with every problem listed', () => {
    expect(() => loadMapFile(file({ spawn: { x: 1.5, y: 1.5 } }), ['shop'])).toThrow(
      /spawn is not on a walkable tile; point shop is required/,
    );
  });
});

describe('content/maps/lake.json', () => {
  const c = buildCollisionMap(LAKE_MAP);
  const w = buildWaterMap(LAKE_MAP, WATER);

  it('is the v1 map built from layout-v1.json', () => {
    expect(LAKE.id).toBe('lake');
    expect(LAKE_MAP.width).toBe(224);
    expect(LAKE.outdoor).toEqual({ w: 160, h: 120 });
    expect(LAKE_MAP.height).toBe(122); // the venue strip goes 2 rows past the outdoor area
    expect(isWalkable(c, 80.5, 58)).toBe(false); // fountain
    expect(isWalkable(c, 66.5, 45)).toBe(false); // windmill
    expect(isWalkable(c, 66.5, 46.5)).toBe(true); // in front of the windmill
    expect(isWalkable(c, 107.5, 56.5)).toBe(true); // busy pier
    expect(isWalkable(c, 110.5, 56.5)).toBe(false); // water past its end
    expect(isPathClear(c, 121, 22.5, 121, 49)).toBe(true); // long pier onto the deep water platform
    expect(waterAt(w, 80.5, 58)).toBeNull();
  });

  it('has the first three venues, with the bank point inside the bank', () => {
    expect(LAKE.interiors.map((i) => i.id)).toEqual(['cafe', 'bank', 'tackle_shop']);
    expect(areaAt(LAKE.interiors, BANK_POINT.x, BANK_POINT.y)).toBe('bank');
    const shop = pointById(LAKE, 'tackle_shop');
    expect(areaAt(LAKE.interiors, shop.x, shop.y)).toBe('tackle_shop');
    expect(areaAt(LAKE.interiors, LAKE_MAP.spawn.x, LAKE_MAP.spawn.y)).toBe(OUTDOORS);
  });

  it('lets a player in and out of every venue through its door', () => {
    for (const door of LAKE.doors) {
      const base = { door, busy: false, lastAt: undefined, now: 0, occupants: 0, capacity: INTERIORS[door.interiorId].capacity };
      for (const entering of [true, false]) {
        const from = entering ? door.outside : door.inside;
        expect(isWalkable(c, from.x, from.y), door.id).toBe(true);
        expect(doorRefusal({ ...base, entering, x: from.x, y: from.y, area: areaAt(LAKE.interiors, from.x, from.y) }, DOORS), door.id).toBeNull();
      }
    }
  });

  it('is a straight walk from the door to the bank and shop points', () => {
    const inside = (id: string) => doorById(LAKE.doors, id)!.inside;
    expect(isPathClear(c, inside('bank_front').x, inside('bank_front').y, BANK_POINT.x, BANK_POINT.y)).toBe(true);
    const shop = pointById(LAKE, 'tackle_shop');
    expect(isPathClear(c, inside('tackle_shop_front').x, inside('tackle_shop_front').y, shop.x, shop.y)).toBe(true);
  });

  it('keeps each venue closed except through its door', () => {
    // Nothing walkable between the areas, so no walk leaves a venue.
    for (let y = 0; y < LAKE_MAP.height; y++) {
      for (let x = 160; x < LAKE_MAP.width; x++) {
        if (areaAt(LAKE.interiors, x + 0.5, y + 0.5) === OUTDOORS) expect(isWalkable(c, x + 0.5, y + 0.5), `${x},${y}`).toBe(false);
      }
    }
  });

  // docs/tasarim/21-harita-v1.md "Balık noktaları": which depths each water has.
  it('gives every water the depth bands of the design', () => {
    const expected: Record<string, Band[]> = {
      buyuk_gol: ['shore', 'mid', 'deep'],
      iskele: ['shore', 'mid'],
      derin_platform: ['shore', 'mid', 'deep'],
      orman_goleti: ['shore', 'mid'],
      dere: ['shore'],
      sazlik: ['shore'],
      kayalik_koy: ['shore', 'mid', 'deep'],
    };
    const found: Record<string, Set<Band>> = {};
    for (let y = 0; y < LAKE_MAP.height; y++) {
      for (let x = 0; x < LAKE_MAP.width; x++) {
        const band = bandAt(w, x + 0.5, y + 0.5);
        if (!band) continue;
        const id = waterAt(w, x + 0.5, y + 0.5)!;
        (found[id] = found[id] || new Set()).add(band);
      }
    }
    expect(Object.keys(found).sort()).toEqual(Object.keys(expected).sort());
    for (const id in expected) expect(BANDS.filter((b) => found[id].has(b)), id).toEqual(expected[id]);
  });

  it('lets a player cast into deep water from the platform', () => {
    const stand = { x: 123.5, y: 50.5 }; // east edge of the platform
    expect(isWalkable(c, stand.x, stand.y)).toBe(true);
    expect(checkCast(w, stand, { x: 130.5, y: 50.5 }, false, { items: 0, stacks: {} }, BAG, FISHING)).toEqual({
      ok: true,
      band: 'deep',
      water: 'derin_platform',
    });
  });

  it('puts the bank where the stash checks for it', () => {
    expect(STASH.bank).toEqual({ x: BANK_POINT.x, y: BANK_POINT.y });
    expect(isWalkable(buildCollisionMap(LAKE_MAP), BANK_POINT.x, BANK_POINT.y)).toBe(true);
  });
});
