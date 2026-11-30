// Doors and indoor venues (docs/protokol.md "Kapılar ve iç mekanlar"). Pure functions.
//
// An indoor venue is a rectangle of the same map, far from the outdoor area. No
// player state says where someone is: the area is read from their position.
import { Rect } from './map';
import { Dir } from '../protocol';

/** The area id of everything that is not inside a venue. */
export const OUTDOORS = '';

export interface Interior extends Rect {
  id: string;
}

/** One side of a door: where a player stands to use it, and where they land coming from the other side. */
export interface DoorSide {
  x: number;
  y: number;
  /** Where the arriving player faces. */
  dir: Dir;
}

export interface Door {
  id: string;
  interiorId: string;
  outside: DoorSide;
  inside: DoorSide;
}

export interface DoorConfig {
  /** How far (tiles) from a door's point the player may stand to use it. */
  maxDistance: number;
  /** Shared by ENTER_DOOR and EXIT_DOOR. */
  cooldownMs: number;
}

/** Numbers per venue id; a venue of the map must be listed. */
export interface InteriorLimits {
  [interiorId: string]: { capacity: number };
}

function inRect(r: Rect, x: number, y: number): boolean {
  return x >= r.x && x < r.x + r.w && y >= r.y && y < r.y + r.h;
}

/** The venue a position is in, or OUTDOORS. */
export function areaAt(interiors: Interior[], x: number, y: number): string {
  for (const i of interiors) if (inRect(i, x, y)) return i.id;
  return OUTDOORS;
}

export function doorById(doors: Door[], id: string): Door | undefined {
  for (const d of doors) if (d.id === id) return d;
  return undefined;
}

/** A venue's main door: its first one in the map file. */
export function mainDoor(doors: Door[], interiorId: string): Door | undefined {
  for (const d of doors) if (d.interiorId === interiorId) return d;
  return undefined;
}

/** ENTER_DOOR / EXIT_DOOR body: the door id; undefined if the body is bad. */
export function parseDoor(body: unknown): string | undefined {
  if (typeof body !== 'object' || body === null) return undefined;
  const id = (body as { doorId?: unknown }).doorId;
  return typeof id === 'string' && id.length > 0 && id.length <= 64 ? id : undefined;
}

export type DoorRefusal = 'NOT_FOUND' | 'TOO_FAR' | 'FULL' | 'BUSY' | 'RATE_LIMITED';

export interface DoorCheck {
  door: Door | undefined;
  /** true for ENTER_DOOR, false for EXIT_DOOR. */
  entering: boolean;
  /** Where the player stands now, and which area that is. */
  x: number;
  y: number;
  area: string;
  busy: boolean;
  lastAt: number | undefined;
  now: number;
  /** Players already inside the door's venue, and how many fit. Only used when entering. */
  occupants: number;
  capacity: number;
}

/** Why the player may not go through the door, or null if they may. */
export function doorRefusal(c: DoorCheck, cfg: DoorConfig): DoorRefusal | null {
  if (c.lastAt !== undefined && c.now - c.lastAt < cfg.cooldownMs) return 'RATE_LIMITED';
  if (!c.door) return 'NOT_FOUND';
  if (c.busy) return 'BUSY';
  // The player must be on the side the request leaves from, next to that side's point.
  const from = c.entering ? c.door.outside : c.door.inside;
  const fromArea = c.entering ? OUTDOORS : c.door.interiorId;
  const dx = c.x - from.x;
  const dy = c.y - from.y;
  if (c.area !== fromArea || dx * dx + dy * dy > cfg.maxDistance * cfg.maxDistance) return 'TOO_FAR';
  if (c.entering && c.occupants >= c.capacity) return 'FULL';
  return null;
}

/** Where a player lands after going through the door. */
export function doorArrival(door: Door, entering: boolean): DoorSide {
  return entering ? door.inside : door.outside;
}

/**
 * "Yanına git": null means land beside the friend as usual. A door means the friend
 * is inside a venue the player is not in, so the player lands in front of its main
 * door (docs/protokol/sosyal.md).
 */
export function friendDoor(doors: Door[], playerArea: string, friendArea: string): Door | null {
  if (friendArea === OUTDOORS || friendArea === playerArea) return null;
  return mainDoor(doors, friendArea) || null;
}

/**
 * Where a player who comes back starts: their saved spot, unless it is in a venue
 * that has no room now; then in front of that venue's main door. `door` is set in that case.
 */
export function returnSpot(
  doors: Door[],
  saved: { x: number; y: number },
  area: string,
  occupants: number,
  capacity: number,
): { x: number; y: number; door?: Door } {
  const door = area !== OUTDOORS && occupants >= capacity ? mainDoor(doors, area) : undefined;
  return door ? { x: door.outside.x, y: door.outside.y, door } : { x: saved.x, y: saved.y };
}

/** Empty tiles between two rectangles, along the axis that separates them most; negative if they overlap. */
function gapBetween(a: Rect, b: Rect): number {
  return Math.max(a.x - (b.x + b.w), b.x - (a.x + a.w), a.y - (b.y + b.h), b.y - (a.y + a.h));
}

/**
 * The map checks that need server config, run when the module loads: areas are far
 * enough apart that nothing distance-based (view, trade, stalls) reaches across,
 * and every venue has a capacity.
 */
export function checkAreaRules(
  outdoor: { w: number; h: number } | undefined,
  interiors: Interior[],
  minGap: number,
  limits: InteriorLimits,
): string[] {
  const errors: string[] = [];
  const areas: Interior[] = outdoor ? [{ id: 'outdoor', x: 0, y: 0, w: outdoor.w, h: outdoor.h }] : [];
  for (const i of interiors) {
    for (const other of areas) {
      if (gapBetween(i, other) < minGap) errors.push(`interior ${i.id}: needs ${minGap} empty tiles to ${other.id}`);
    }
    areas.push(i);
    const limit = Object.prototype.hasOwnProperty.call(limits, i.id) ? limits[i.id] : undefined;
    if (!limit || !(limit.capacity > 0)) errors.push(`interior ${i.id}: no capacity in config`);
  }
  return errors;
}
