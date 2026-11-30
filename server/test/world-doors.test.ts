// Doors through the real match loop, on a fake map with venues: who is moved, who is told, who sees and hears whom.
import { afterAll, afterEach, beforeAll, describe, expect, it } from 'vitest';
import { DOORS, INTERIORS, WORLD } from '../src/config';
import { worldInit, worldJoin, worldJoinAttempt, worldLeave, worldLoop, WorldState } from '../src/match/world';
import { OpCode } from '../src/protocol';
import { buildCollisionMap } from '../src/rules/map';
import { venueMap } from './support/venueMap';

const FRONT_OUT = { x: 10.5, y: 10.5 };
const FRONT_IN = { x: 75.5, y: 28.5 };
const cooldownTicks = Math.ceil((DOORS.cooldownMs * WORLD.tickRate) / 1000);

function setup(friends: [string, string][] = []) {
  const store = new Map<string, any>();
  const key = (c: string, k: string, u: string) => `${c}/${k}/${u}`;
  const sent: { op: number; body: any; to: string[] }[] = [];
  const nk: any = {
    storageRead: (reqs: any[]) => reqs.filter((r) => store.has(key(r.collection, r.key, r.userId))).map((r) => ({ ...r, value: store.get(key(r.collection, r.key, r.userId)) })),
    storageWrite: (writes: any[]) => writes.forEach((w) => store.set(key(w.collection, w.key, w.userId), w.value)),
    storageList: () => ({ objects: [] }),
    accountGetId: () => ({ wallet: {} }),
    binaryToString: (d: string) => d,
    uuidv4: () => 'id',
    friendsList: (userId: string) => ({
      friends: friends
        .filter((f) => f.indexOf(userId) >= 0)
        .map((f) => f.filter((id) => id !== userId)[0])
        .map((id) => ({ state: 0, user: { userId: id, username: id } })),
    }),
  };
  const dispatcher: any = {
    broadcastMessage: (op: number, data: string, to: any[] | null) => sent.push({ op, body: JSON.parse(data), to: (to || []).map((p) => p.userId) }),
    matchKick: () => undefined,
  };
  const logger: any = { error: (...a: any[]) => console.log('ERR', ...a), warn: () => undefined, info: () => undefined };
  let state: WorldState = worldInit({} as any, logger, nk, { serverId: 'mercan' }).state;
  const fake = venueMap();
  state.map = buildCollisionMap(fake.data);
  state.interiors = fake.interiors;
  state.doors = fake.doors;
  let tick = 0;
  const presence = (id: string): any => ({ userId: id, sessionId: `s-${id}`, username: id, node: 'n' });
  /** Joins; `at` is the position saved from last time. */
  const join = (id: string, at?: { x: number; y: number }, near?: string) => {
    if (at) store.set(key('player', 'position', id), at);
    const pr = presence(id);
    const metadata = { protocolVersion: '1', characterId: 'default', ...(near ? { near } : {}) };
    state = worldJoinAttempt({} as any, logger, nk, dispatcher, tick, state, pr, metadata).state;
    state = worldJoin({} as any, logger, nk, dispatcher, tick, state, [pr])!.state;
  };
  const leave = (id: string) => {
    state = worldLeave({} as any, logger, nk, dispatcher, tick, state, [presence(id)])!.state;
  };
  const loop = (msgs: { id: string; op: number; body: unknown }[] = []) => {
    tick++;
    state = worldLoop({} as any, logger, nk, dispatcher, tick, state, msgs.map((m) => ({ sender: presence(m.id), opCode: m.op, data: JSON.stringify(m.body) })) as any)!.state;
  };
  const wait = (ticks: number) => {
    for (let i = 0; i < ticks; i++) loop();
  };
  /** Runs one message and returns only what it caused. */
  const act = (id: string, op: number, body: unknown) => {
    const from = sent.length;
    loop([{ id, op, body }]);
    return sent.slice(from);
  };
  const player = (id: string) => state.players[id];
  const sees = (id: string) => Object.keys(state.players[id].visible).sort();
  const welcome = (id: string) => sent.filter((m) => m.op === OpCode.WELCOME && m.to[0] === id).slice(-1)[0].body;
  return { sent, store, key, join, leave, loop, wait, act, player, sees, welcome };
}

type World = ReturnType<typeof setup>;
const only = (messages: World['sent'], op: number) => messages.filter((m) => m.op === op);
/** The ids `to` was told about with this op, sorted. */
const toldAbout = (messages: World['sent'], op: number, to: string) =>
  only(messages, op).filter((m) => m.to.indexOf(to) >= 0).map((m) => m.body.id).sort();

// The fake map is small, so these tests use their own view radius, not the game's.
const { viewRadius, viewLeaveRadius } = WORLD;
beforeAll(() => {
  Object.assign(WORLD, { viewRadius: 20, viewLeaveRadius: 22 });
});
afterAll(() => {
  Object.assign(WORLD, { viewRadius, viewLeaveRadius });
});

const cafeCapacity = INTERIORS.cafe.capacity;
afterEach(() => {
  INTERIORS.cafe.capacity = cafeCapacity;
});

describe('world match: doors', () => {
  it('moves the player through, answers only them, then tells both sides with LEAVE and ENTER', () => {
    const w = setup();
    w.join('A', FRONT_OUT);
    w.join('Street', { x: 12.5, y: 12.5 });
    w.join('Guest', { x: 61.5, y: 1.5 }); // far corner of the café, over 30 tiles from the door
    w.wait(2);
    expect(w.sees('A')).toEqual(['Street']);

    const got = w.act('A', OpCode.ENTER_DOOR, { doorId: 'cafe_front' });
    const result = only(got, OpCode.DOOR_RESULT);
    expect(result).toHaveLength(1);
    expect(result[0].to).toEqual(['A']);
    expect(result[0].body).toEqual({ doorId: 'cafe_front', ok: true, interiorId: 'cafe', ...FRONT_IN, dir: 'up' });
    expect(w.player('A')).toMatchObject({ dir: 'up', moving: false, move: FRONT_IN });
    expect(got[0].op).toBe(OpCode.DOOR_RESULT);
    expect(toldAbout(got, OpCode.PLAYER_LEAVE, 'Street')).toEqual(['A']);
    expect(toldAbout(got, OpCode.PLAYER_LEAVE, 'A')).toEqual(['Street']);
    expect(toldAbout(got, OpCode.PLAYER_ENTER, 'Guest')).toEqual(['A']);
    expect(toldAbout(got, OpCode.PLAYER_ENTER, 'A')).toEqual(['Guest']);
    expect(only(got, OpCode.SNAPSHOT)).toEqual([]);

    w.wait(cooldownTicks);
    const back = w.act('A', OpCode.EXIT_DOOR, { doorId: 'cafe_front' });
    expect(only(back, OpCode.DOOR_RESULT)[0].body).toEqual({ doorId: 'cafe_front', ok: true, interiorId: '', ...FRONT_OUT, dir: 'down' });
    expect(toldAbout(back, OpCode.PLAYER_LEAVE, 'Guest')).toEqual(['A']);
    expect(toldAbout(back, OpCode.PLAYER_ENTER, 'Street')).toEqual(['A']);
  });

  it('packs the player up first: line in, off the seat, told to those who saw them', () => {
    const w = setup();
    w.join('A', FRONT_OUT);
    w.join('Street', { x: 12.5, y: 12.5 });
    w.wait(2);
    w.player('A').seat = 'chair';
    w.player('A').fish = { phase: 'waiting', x: 1, y: 1, band: 'shore', hasEnergy: true, biteAt: 1e9, twitches: [], hookDeadline: 0 };
    const got = w.act('A', OpCode.ENTER_DOOR, { doorId: 'cafe_front' });
    const stood = only(got, OpCode.SEAT_SHOW)[0];
    expect(stood.body).toEqual({ id: 'A', seatId: '' });
    expect(stood.to.sort()).toEqual(['A', 'Street']);
    const end = only(got, OpCode.FISH_END)[0];
    expect(end.body).toMatchObject({ id: 'A', outcome: 'cancelled' });
    expect(end.to).toContain('Street');
    expect(w.player('A').fish).toBeUndefined();
    expect(w.player('A').seat).toBeUndefined();
  });

  it('refuses with the reason and the unchanged place, and ignores a bad body', () => {
    const w = setup();
    w.join('A', { x: 10.5, y: 14.5 });
    w.wait(1);
    const here = { interiorId: '', x: 10.5, y: 14.5, dir: 'down' };
    const ask = (op: number, doorId: string) => {
      const got = only(w.act('A', op, { doorId }), OpCode.DOOR_RESULT).map((m) => m.body);
      w.wait(cooldownTicks);
      return got[0];
    };
    expect(ask(OpCode.ENTER_DOOR, 'cafe_front')).toEqual({ doorId: 'cafe_front', ok: false, reason: 'TOO_FAR', ...here });
    expect(ask(OpCode.ENTER_DOOR, 'nope')).toMatchObject({ reason: 'NOT_FOUND', ...here });
    w.player('A').tradeId = 't';
    expect(ask(OpCode.ENTER_DOOR, 'cafe_front')).toMatchObject({ reason: 'BUSY' });
    expect(only(w.act('A', OpCode.ENTER_DOOR, {}), OpCode.DOOR_RESULT)).toEqual([]);
  });

  it('shares one cooldown between entering and leaving', () => {
    const w = setup();
    w.join('A', FRONT_OUT);
    w.wait(1);
    w.act('A', OpCode.ENTER_DOOR, { doorId: 'cafe_front' });
    const soon = only(w.act('A', OpCode.EXIT_DOOR, { doorId: 'cafe_front' }), OpCode.DOOR_RESULT)[0].body;
    expect(soon).toMatchObject({ ok: false, reason: 'RATE_LIMITED', interiorId: 'cafe', ...FRONT_IN });
    w.wait(cooldownTicks);
    expect(only(w.act('A', OpCode.EXIT_DOOR, { doorId: 'cafe_front' }), OpCode.DOOR_RESULT)[0].body.ok).toBe(true);
  });

  it('keeps people out of a full venue, even two asking in the same tick', () => {
    INTERIORS.cafe.capacity = 2;
    const w = setup();
    w.join('Guest', { x: 70.5, y: 5.5 });
    w.join('A', FRONT_OUT);
    w.join('B', FRONT_OUT);
    w.wait(1);
    const from = w.sent.length;
    w.loop([
      { id: 'A', op: OpCode.ENTER_DOOR, body: { doorId: 'cafe_front' } },
      { id: 'B', op: OpCode.ENTER_DOOR, body: { doorId: 'cafe_front' } },
    ]);
    const results = only(w.sent.slice(from), OpCode.DOOR_RESULT).map((m) => [m.to[0], m.body.ok, m.body.reason]);
    expect(results).toEqual([['A', true, undefined], ['B', false, 'FULL']]);
    expect(w.player('B').move).toMatchObject(FRONT_OUT);
  });

  it('corrects a MOVE still on its way from before the door', () => {
    const w = setup();
    w.join('A', FRONT_OUT);
    w.wait(1);
    w.act('A', OpCode.ENTER_DOOR, { doorId: 'cafe_front' });
    const got = w.act('A', OpCode.MOVE, { seq: 5, x: FRONT_OUT.x, y: FRONT_OUT.y + 0.2, dir: 'down', moving: true });
    expect(only(got, OpCode.CORRECTION)[0].body).toEqual({ seq: 5, ...FRONT_IN });
  });
});

describe('world match: seeing and hearing across areas', () => {
  it('a venue sees and hears all of itself and nothing outside', () => {
    const w = setup();
    w.join('Near', { x: 75.5, y: 28.5 });
    w.join('Corner', { x: 61.5, y: 1.5 });
    w.join('Banker', { x: 121.5, y: 1.5 });
    w.join('Street', { x: 12.5, y: 12.5 });
    w.join('Away', { x: 29.5, y: 29.5 });
    w.wait(2);
    expect(w.sees('Near')).toEqual(['Corner']);
    expect(w.sees('Corner')).toEqual(['Near']);
    expect(w.sees('Banker')).toEqual([]);
    // Outdoors the radius still counts (Away is 24 tiles from Street).
    expect(w.sees('Street')).toEqual([]);

    const inside = only(w.act('Near', OpCode.SAY, { text: 'selam' }), OpCode.BUBBLE)[0];
    expect(inside.to.sort()).toEqual(['Corner', 'Near']);
    const outside = only(w.act('Street', OpCode.SAY, { text: 'merhaba' }), OpCode.BUBBLE)[0];
    expect(outside.to).toEqual(['Street']);

    // Walking on inside reaches the whole room.
    const moved = w.act('Near', OpCode.MOVE, { seq: 1, x: 75.5, y: 28.2, dir: 'up', moving: true });
    expect(only(moved, OpCode.SNAPSHOT).map((m) => m.to)).toEqual([['Corner']]);
  });
});

describe('world match: friends and venues', () => {
  const goto = (w: World, from: string, userId: string) => only(w.act(from, OpCode.GOTO_FRIEND, { userId }), OpCode.TELEPORT)[0].body;

  it('GOTO_FRIEND stops at the main door of the friend’s venue', () => {
    const w = setup([['A', 'F']]);
    w.join('F', { x: 62.5, y: 2.5 });
    w.join('A', { x: 25.5, y: 25.5 });
    w.wait(1);
    expect(goto(w, 'A', 'F')).toEqual({ ...FRONT_OUT, doorId: 'cafe_front' });
    expect(w.player('A').dir).toBe('down');
  });

  it('GOTO_FRIEND in the same venue lands beside the friend, with no door', () => {
    const w = setup([['A', 'F']]);
    w.join('F', { x: 62.5, y: 2.5 });
    w.join('A', { x: 85.5, y: 25.5 });
    w.wait(1);
    const tp = goto(w, 'A', 'F');
    expect(tp.doorId).toBeUndefined();
    expect(tp.x).toBeGreaterThanOrEqual(60);
    expect(Math.hypot(tp.x - 62.5, tp.y - 2.5)).toBeLessThan(6);
  });

  it('GOTO_FRIEND from a venue to a friend on the street goes outside', () => {
    const w = setup([['A', 'F']]);
    w.join('F', { x: 15.5, y: 15.5 });
    w.join('A', { x: 70.5, y: 5.5 });
    w.wait(1);
    const tp = goto(w, 'A', 'F');
    expect(tp.doorId).toBeUndefined();
    expect(Math.hypot(tp.x - 15.5, tp.y - 15.5)).toBeLessThan(6);
  });

  it('joining near a friend who is indoors starts at the door, whatever was saved', () => {
    const w = setup([['A', 'F']]);
    w.join('F', { x: 62.5, y: 2.5 });
    w.join('A', { x: 70.5, y: 5.5 }, 'F');
    expect(w.welcome('A').you).toEqual({ id: 'A', ...FRONT_OUT });
  });
});

describe('world match: coming back', () => {
  const inside = { x: 70.5, y: 5.5 };

  it('starts inside when the venue has room, at its main door when it is full', () => {
    INTERIORS.cafe.capacity = 1;
    const w = setup();
    w.join('A', inside);
    expect(w.welcome('A').you).toEqual({ id: 'A', ...inside });
    w.leave('A');
    expect(w.store.get(w.key('player', 'position', 'A'))).toEqual(inside);
    w.join('Other', { x: 80.5, y: 5.5 });
    w.join('A');
    expect(w.welcome('A').you).toEqual({ id: 'A', ...FRONT_OUT });
    expect(w.player('A').dir).toBe('down');
  });

  it('a reconnect keeps its place even in a full venue', () => {
    INTERIORS.cafe.capacity = 1;
    const w = setup();
    w.join('A', inside);
    w.join('A');
    expect(w.welcome('A').you).toEqual({ id: 'A', ...inside });
  });
});
