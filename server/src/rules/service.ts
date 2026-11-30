// Jobs that only work next to their NPC: the shop, the bank and the craftsman
// (docs/protokol/ekonomi.md, Mekan ve NPC mesafesi). Pure functions, no Nakama dependency.
import { areaAt, Interior } from './interiors';
import { MapPoint } from './mapFile';

/** The kind of map point a job is done at. */
export type Service = 'shop' | 'bank' | 'craftsman';

export type ServiceRefusal = 'NOT_AT_SHOP' | 'NOT_AT_BANK' | 'NOT_AT_CRAFTSMAN';

export interface ServiceConfig {
  /** How far (tiles) from the point the player may stand. */
  maxDistance: number;
}

const REFUSAL: { [s in Service]: ServiceRefusal } = {
  shop: 'NOT_AT_SHOP',
  bank: 'NOT_AT_BANK',
  craftsman: 'NOT_AT_CRAFTSMAN',
};

/**
 * Why the player may not use the service from `pos`, or null if they may: they
 * must be in the same area as one of its points (inside that venue, or outdoors
 * for an outdoor point) and close enough to it.
 */
export function serviceRefusal(
  service: Service,
  pos: { x: number; y: number },
  points: MapPoint[],
  interiors: Interior[],
  cfg: ServiceConfig,
): ServiceRefusal | null {
  const area = areaAt(interiors, pos.x, pos.y);
  for (const p of points) {
    if (p.kind !== service || areaAt(interiors, p.x, p.y) !== area) continue;
    const dx = pos.x - p.x;
    const dy = pos.y - p.y;
    if (dx * dx + dy * dy <= cfg.maxDistance * cfg.maxDistance) return null;
  }
  return REFUSAL[service];
}
