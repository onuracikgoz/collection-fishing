import { describe, expect, it } from 'vitest';
import { DOORS, INTERIORS, WORLD } from '../src/config';
import { LAKE } from '../src/data/lake-map';
import { areaAt, checkAreaRules, DoorCheck, doorRefusal, friendDoor, mainDoor, parseDoor, returnSpot } from '../src/rules/interiors';
import { checkMapFile, MapFile } from '../src/rules/mapFile';
import { updateRoomVisibility } from '../src/rules/proximity';
import { venueFile, venueMap } from './support/venueMap';

const map = venueMap();
const [front] = map.doors;

const enter = (over: Partial<DoorCheck> = {}): DoorCheck => ({
  door: front,
  entering: true,
  x: front.outside.x,
  y: front.outside.y + 1,
  area: '',
  busy: false,
  lastAt: undefined,
  now: 10_000,
  occupants: 0,
  capacity: 2,
  ...over,
});
const exit = (over: Partial<DoorCheck> = {}): DoorCheck =>
  enter({ entering: false, area: 'cafe', x: front.inside.x, y: front.inside.y, ...over });

describe('areaAt', () => {
  it('reads the venue from the position', () => {
    expect(areaAt(map.interiors, 10, 10)).toBe('');
    expect(areaAt(map.interiors, 60, 0)).toBe('cafe');
    expect(areaAt(map.interiors, 89.9, 29.9)).toBe('cafe');
    expect(areaAt(map.interiors, 90, 10)).toBe('');
    expect(areaAt(map.interiors, 121, 3)).toBe('bank');
  });
});

describe('parseDoor', () => {
  it('reads a door id and drops anything else', () => {
    expect(parseDoor({ doorId: 'cafe_front' })).toBe('cafe_front');
    for (const bad of [null, {}, { doorId: '' }, { doorId: 4 }, { doorId: 'x'.repeat(65) }]) expect(parseDoor(bad)).toBeUndefined();
  });
});

describe('doorRefusal', () => {
  it('lets a player next to the door in and out', () => {
    expect(doorRefusal(enter(), DOORS)).toBeNull();
    expect(doorRefusal(exit(), DOORS)).toBeNull();
  });
  it('measures from the point of the side the player leaves, up to maxDistance', () => {
    expect(doorRefusal(enter({ y: front.outside.y + DOORS.maxDistance }), DOORS)).toBeNull();
    expect(doorRefusal(enter({ y: front.outside.y + DOORS.maxDistance + 0.1 }), DOORS)).toBe('TOO_FAR');
    expect(doorRefusal(exit({ y: front.inside.y - DOORS.maxDistance - 0.1 }), DOORS)).toBe('TOO_FAR');
  });
  it('refuses the wrong op for the side: EXIT_DOOR outdoors, ENTER_DOOR inside', () => {
    expect(doorRefusal(exit({ area: '', x: front.outside.x, y: front.outside.y }), DOORS)).toBe('TOO_FAR');
    expect(doorRefusal(enter({ area: 'cafe', x: front.inside.x, y: front.inside.y }), DOORS)).toBe('TOO_FAR');
  });
  it('is full only for those coming in', () => {
    expect(doorRefusal(enter({ occupants: 1 }), DOORS)).toBeNull();
    expect(doorRefusal(enter({ occupants: 2 }), DOORS)).toBe('FULL');
    expect(doorRefusal(exit({ occupants: 9 }), DOORS)).toBeNull();
  });
  it('refuses a missing door, a trading player and spam', () => {
    expect(doorRefusal(enter({ door: undefined }), DOORS)).toBe('NOT_FOUND');
    expect(doorRefusal(enter({ busy: true }), DOORS)).toBe('BUSY');
    expect(doorRefusal(enter({ lastAt: 10_000 - DOORS.cooldownMs + 1 }), DOORS)).toBe('RATE_LIMITED');
    expect(doorRefusal(enter({ lastAt: 10_000 - DOORS.cooldownMs }), DOORS)).toBeNull();
  });
});

describe('friendDoor', () => {
  it('lands beside a friend outdoors or in the same venue', () => {
    expect(friendDoor(map.doors, '', '')).toBeNull();
    expect(friendDoor(map.doors, 'cafe', '')).toBeNull();
    expect(friendDoor(map.doors, 'cafe', 'cafe')).toBeNull();
  });
  it('lands at the main door when the friend is in another venue', () => {
    expect(friendDoor(map.doors, '', 'cafe')?.id).toBe('cafe_front');
    expect(friendDoor(map.doors, 'bank', 'cafe')?.id).toBe('cafe_front');
    expect(mainDoor(map.doors, 'bank')?.id).toBe('bank_front');
  });
});

describe('returnSpot', () => {
  const saved = { x: 70.5, y: 5.5 };
  it('keeps the saved spot outdoors, or in a venue with room', () => {
    expect(returnSpot(map.doors, { x: 3, y: 4 }, '', 99, 0)).toEqual({ x: 3, y: 4 });
    expect(returnSpot(map.doors, saved, 'cafe', 1, 2)).toEqual(saved);
  });
  it('starts in front of the main door when the venue is full', () => {
    const back = returnSpot(map.doors, saved, 'cafe', 2, 2);
    expect(back).toMatchObject({ x: 10.5, y: 10.5 });
    expect(back.door?.id).toBe('cafe_front');
  });
});

describe('updateRoomVisibility', () => {
  it('sees everyone in the room and lets go of everyone else', () => {
    const change = updateRoomVisibility('a', { b: true, street: true }, ['a', 'b', 'c']);
    expect(Object.keys(change.visible).sort()).toEqual(['b', 'c']);
    expect(change.entered).toEqual(['c']);
    expect(change.left).toEqual(['street']);
  });
});

describe('map file venues', () => {
  const errors = (over: Partial<MapFile>) => checkMapFile(venueFile(over)).join('; ');

  it('loads a good file', () => {
    expect(checkMapFile(venueFile())).toEqual([]);
    expect(map.doors).toHaveLength(3);
    expect(map.outdoor).toEqual({ w: 30, h: 30 });
  });
  it('wants outdoor, interiors and doors together', () => {
    expect(errors({ doors: undefined })).toBe('outdoor, interiors and doors come together');
  });
  it('checks venue ids and rects, and walls between the areas', () => {
    const [cafe, bank] = venueFile().interiors!;
    expect(errors({ interiors: [{ ...cafe, id: 'Cafe' }, bank] })).toMatch(/interior Cafe: id/);
    expect(errors({ interiors: [cafe, { ...bank, id: 'cafe' }] })).toMatch(/interior cafe: id repeats/);
    expect(errors({ interiors: [cafe, { ...bank, w: 99 }] })).toMatch(/interior bank: rect/);
    expect(errors({ interiors: [cafe, { ...bank, w: 7 }] })).toMatch(/tile 127,0 is outside every area/);
    expect(errors({ outdoor: { w: 500, h: 30 } })).toMatch(/outdoor must be a size inside the map/);
  });
  it('checks doors', () => {
    const doors = venueFile().doors!;
    const [first, , third] = doors;
    const withDoor = (d: unknown) => errors({ doors: [d as (typeof doors)[0], doors[1], third] });
    expect(withDoor({ ...first, id: 'cafe_back' })).toMatch(/door cafe_back: id repeats/);
    expect(withDoor({ ...first, interiorId: 'disco' })).toMatch(/unknown interiorId/);
    expect(withDoor({ ...first, outside: { ...first.inside } })).toMatch(/outside must be outdoors/);
    expect(withDoor({ ...first, inside: { ...third.inside } })).toMatch(/inside must be in cafe/);
    expect(withDoor({ ...first, inside: { x: 100.5, y: 2.5, dir: 'up' } })).toMatch(/inside is not on a walkable tile/);
    expect(withDoor({ ...first, outside: { ...first.outside, dir: 'north' } })).toMatch(/outside dir/);
    expect(errors({ doors: doors.slice(0, 2) })).toMatch(/interior bank: has no door/);
  });
  it('keeps the spawn and the market outdoors', () => {
    expect(errors({ spawn: { x: 70.5, y: 5.5 } })).toMatch(/spawn must be outdoors/);
    expect(errors({ points: [{ id: 'market', kind: 'market', x: 70.5, y: 5.5 }] })).toMatch(/market must be outdoors/);
  });
});

describe('checkAreaRules', () => {
  const gap = 23; // what the fake map's rooms are laid out for
  const rules = (interiors = map.interiors) => checkAreaRules(map.outdoor, interiors, gap, INTERIORS);

  it('passes the test map and the real map', () => {
    expect(rules()).toEqual([]);
    expect(checkAreaRules(LAKE.outdoor, LAKE.interiors, WORLD.viewLeaveRadius + 1, INTERIORS)).toEqual([]);
  });
  it('wants the gap on at least one axis', () => {
    const [cafe, bank] = map.interiors;
    expect(rules([{ ...cafe, x: 30 + gap }, bank])).toEqual([]);
    expect(rules([{ ...cafe, x: 30 + gap - 1 }, bank])).toEqual([`interior cafe: needs ${gap} empty tiles to outdoor`]);
    // Close in x, far enough below.
    expect(rules([cafe, { ...bank, x: 60, y: 30 + gap }])).toEqual([]);
    expect(rules([cafe, { ...bank, x: 91 }])).toEqual([`interior bank: needs ${gap} empty tiles to cafe`]);
  });
  it('wants a capacity for every venue', () => {
    const [cafe, bank] = map.interiors;
    expect(rules([cafe, { ...bank, id: 'shed' }])).toEqual(['interior shed: no capacity in config']);
  });
});
