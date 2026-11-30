// The NPC distance rule on the live map, shared by the match handlers.
import { SERVICES } from '../config';
import { LAKE } from '../data/lake-map';
import { Service, ServiceRefusal, serviceRefusal } from '../rules/service';

/** A player in the match: where the server has them. */
export interface Placed {
  move: { x: number; y: number };
}

export function awayFrom(service: Service, pos: Placed['move']): ServiceRefusal | null {
  return serviceRefusal(service, pos, LAKE.points, LAKE.interiors, SERVICES);
}
