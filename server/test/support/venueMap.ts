// A fake map with venues for the door tests: the outdoor area and three rooms far from it.
import { loadMapFile, MapFile } from '../../src/rules/mapFile';

const AREAS = {
  outdoor: { x: 0, y: 0, w: 30, h: 30 },
  // Bigger than the outdoor view and chat radius, to show a venue sees and hears as a whole.
  cafe: { x: 60, y: 0, w: 30, h: 30 },
  bank: { x: 120, y: 0, w: 8, h: 8 },
};
const WIDTH = 130;
const HEIGHT = 30;

export function venueFile(over: Partial<MapFile> = {}): MapFile {
  const rows: string[] = [];
  for (let y = 0; y < HEIGHT; y++) {
    let row = '';
    for (let x = 0; x < WIDTH; x++) {
      const open = Object.values(AREAS).some((a) => x >= a.x && x < a.x + a.w && y >= a.y && y < a.y + a.h);
      row += open ? '.' : '#';
    }
    rows.push(row);
  }
  return {
    format: 1,
    id: 'venues',
    width: WIDTH,
    height: HEIGHT,
    spawn: { x: 10.5, y: 12.5 },
    rows,
    points: [{ id: 'market', kind: 'market', x: 15.5, y: 25.5 }],
    outdoor: { w: AREAS.outdoor.w, h: AREAS.outdoor.h },
    interiors: [
      { id: 'cafe', ...AREAS.cafe },
      { id: 'bank', ...AREAS.bank },
    ],
    doors: [
      { id: 'cafe_front', interiorId: 'cafe', outside: { x: 10.5, y: 10.5, dir: 'down' }, inside: { x: 75.5, y: 28.5, dir: 'up' } },
      { id: 'cafe_back', interiorId: 'cafe', outside: { x: 20.5, y: 10.5, dir: 'left' }, inside: { x: 62.5, y: 2.5, dir: 'right' } },
      { id: 'bank_front', interiorId: 'bank', outside: { x: 10.5, y: 20.5, dir: 'down' }, inside: { x: 123.5, y: 6.5, dir: 'up' } },
    ],
    ...over,
  };
}

export const venueMap = () => loadMapFile(venueFile());
