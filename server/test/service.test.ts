import { describe, expect, it } from 'vitest';
import { SERVICES, STASH } from '../src/config';
import { LAKE, LAKE_MAP } from '../src/data/lake-map';
import { areaAt, OUTDOORS } from '../src/rules/interiors';
import { buildCollisionMap, isWalkable } from '../src/rules/map';
import { MapPoint, pointById } from '../src/rules/mapFile';
import { Service, serviceRefusal } from '../src/rules/service';

const CFG = { maxDistance: 2.5 };
const ROOM = [{ id: 'tackle_shop', x: 100, y: 0, w: 10, h: 10 }];
const POINTS: MapPoint[] = [
  { id: 'counter', kind: 'shop', x: 101, y: 5 },
  { id: 'stall', kind: 'shop', x: 20, y: 20 },
  { id: 'anvil', kind: 'craftsman', x: 50, y: 50 },
];
const at = (service: Service, x: number, y: number) => serviceRefusal(service, { x, y }, POINTS, ROOM, CFG);

describe('NPC distance', () => {
  it('lets a player in the venue use the point up to the limit', () => {
    expect(at('shop', 101, 5)).toBeNull();
    expect(at('shop', 103.5, 5)).toBeNull();
    expect(at('shop', 103.51, 5)).toBe('NOT_AT_SHOP');
  });

  it('measures the distance in a straight line', () => {
    expect(at('shop', 102.5, 7)).toBeNull(); // 1.5, 2 -> 2.5
    expect(at('shop', 103, 7)).toBe('NOT_AT_SHOP');
  });

  it('refuses from another area even when close enough', () => {
    expect(at('shop', 99.5, 5)).toBe('NOT_AT_SHOP'); // 1.5 tiles, but outside the room
  });

  it('works outdoors for an outdoor point, and with any point of the kind', () => {
    expect(at('craftsman', 52, 50)).toBeNull();
    expect(at('shop', 21, 21)).toBeNull();
  });

  it('only counts points of the asked kind, each with its own reason', () => {
    expect(at('craftsman', 101, 5)).toBe('NOT_AT_CRAFTSMAN');
    expect(at('shop', 50, 50)).toBe('NOT_AT_SHOP');
    expect(at('bank', 101, 5)).toBe('NOT_AT_BANK');
  });
});

describe('NPC distance on the lake map', () => {
  const places: { service: Service; point: string; area: string }[] = [
    { service: 'shop', point: 'tackle_shop', area: 'tackle_shop' },
    { service: 'bank', point: 'bank', area: 'bank' },
    { service: 'craftsman', point: 'craftsman', area: OUTDOORS }, // no workshop venue yet
  ];

  it.each(places)('$service works at its walkable point and not at the spawn', ({ service, point, area }) => {
    const p = pointById(LAKE, point);
    expect(p.kind).toBe(service);
    expect(areaAt(LAKE.interiors, p.x, p.y)).toBe(area);
    expect(isWalkable(buildCollisionMap(LAKE_MAP), p.x, p.y)).toBe(true);
    expect(serviceRefusal(service, p, LAKE.points, LAKE.interiors, SERVICES)).toBeNull();
    expect(serviceRefusal(service, LAKE_MAP.spawn, LAKE.points, LAKE.interiors, SERVICES)).not.toBeNull();
  });

  it('shows the client the same bank range the rule uses', () => {
    expect(STASH.range).toBe(SERVICES.maxDistance);
  });
});
