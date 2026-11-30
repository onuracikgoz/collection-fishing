// Item lock against a fake Nakama: locking, and the actions that must refuse a locked item.
import { describe, expect, it } from 'vitest';
import { OpCode } from '../src/protocol';
import { handleCraft } from '../src/match/craft';
import { handleEconomy } from '../src/match/economy';
import { handleItemLock } from '../src/match/lock';
import { handleShop } from '../src/match/shop';
import { handleStash } from '../src/match/stash';
import { LAKE, LAKE_MAP } from '../src/data/lake-map';
import { pointById } from '../src/rules/mapFile';
import { handleTradeOp, TradeEnv, TradePlayer, TradeRec } from '../src/match/trade';

function fake() {
  const store = new Map<string, any>();
  const key = (c: string, k: string, u: string) => `${c}/${k}/${u}`;
  const sent: { op: number; body: any }[] = [];
  const nk: any = {
    storageRead: (reqs: { collection: string; key: string; userId: string }[]) =>
      reqs.filter((r) => store.has(key(r.collection, r.key, r.userId))).map((r) => ({ ...r, value: store.get(key(r.collection, r.key, r.userId)) })),
    storageWrite: (writes: any[]) => writes.forEach((w) => store.set(key(w.collection, w.key, w.userId), w.value)),
    accountGetId: () => ({ wallet: { coin: 0, dust: 100 } }),
    multiUpdate: () => {
      throw new Error('a locked item must never reach the transaction');
    },
    uuidv4: () => 'id',
  };
  const dispatcher: any = { broadcastMessage: (op: number, data: string) => sent.push({ op, body: JSON.parse(data) }) };
  const logger: any = { error: () => undefined };
  const f: TradePlayer = { presence: { userId: 'A', sessionId: 's', username: 'A', node: 'n' } as any, name: 'A', move: { x: 1, y: 1 }, energy: 1, xp: 1_000_000, bag: { items: 3, stacks: {} }, book: {}, rod: {} as any };
  const put = (id: string, extra: object = {}) => store.set(key('items', id, 'A'), { instanceId: id, defId: 'lake.fish.carp', tier: 'common', float: 0.5, source: 'fishing', obtainedAt: 1, ...extra });
  return { store, key, sent, nk, dispatcher, logger, f, put };
}

const standAt = (f: TradePlayer, pointId: string) => {
  const p = pointById(LAKE, pointId);
  f.move = { x: p.x, y: p.y };
};

describe('item lock (fake Nakama)', () => {
  it('locks and unlocks a bag item, and only bag items', () => {
    const w = fake();
    w.put('i1');
    w.put('ib', { inBook: true });
    handleItemLock(w.nk, w.logger, w.dispatcher, w.f, { instanceId: 'i1', locked: true });
    expect(w.store.get(w.key('items', 'i1', 'A')).locked).toBe(true);
    handleItemLock(w.nk, w.logger, w.dispatcher, w.f, { instanceId: 'i1', locked: true });
    handleItemLock(w.nk, w.logger, w.dispatcher, w.f, { instanceId: 'i1', locked: false });
    expect('locked' in w.store.get(w.key('items', 'i1', 'A'))).toBe(false);
    handleItemLock(w.nk, w.logger, w.dispatcher, w.f, { instanceId: 'ib', locked: true });
    handleItemLock(w.nk, w.logger, w.dispatcher, w.f, { instanceId: 'nope', locked: true });
    handleItemLock(w.nk, w.logger, w.dispatcher, w.f, { instanceId: 'i1' });
    const r = w.sent.filter((m) => m.op === OpCode.ITEM_LOCK_RESULT).map((m) => [m.body.ok, m.body.locked, m.body.reason]);
    expect(r).toEqual([[true, true, undefined], [true, true, undefined], [true, false, undefined], [false, false, 'NOT_OWNED'], [false, false, 'NOT_OWNED'], [false, false, 'BAD_REQUEST']]);
  });

  it('refuses to sell, salvage, merge or craft with a locked item', () => {
    const w = fake();
    w.put('i1', { locked: true });
    w.put('i2');
    w.put('i3');
    standAt(w.f, 'tackle_shop');
    handleEconomy(w.nk, w.logger, w.dispatcher, w.f, 'sell', { items: ['i1'] });
    handleEconomy(w.nk, w.logger, w.dispatcher, w.f, 'salvage', { items: ['i2', 'i1'] });
    standAt(w.f, 'craftsman');
    handleCraft(w.nk, w.logger, w.dispatcher, w.f, 'merge', { items: ['i1', 'i2', 'i3'] });
    handleCraft(w.nk, w.logger, w.dispatcher, w.f, 'craft', { recipeId: 'x', items: ['i1'] });
    expect(w.sent.map((m) => [m.body.ok, m.body.reason])).toEqual([[false, 'LOCKED'], [false, 'LOCKED'], [false, 'LOCKED'], [false, 'LOCKED']]);
  });

  it('refuses every NPC job away from its NPC, before anything else', () => {
    const w = fake();
    w.put('i1');
    w.f.move = { ...LAKE_MAP.spawn };
    handleEconomy(w.nk, w.logger, w.dispatcher, w.f, 'sell', { items: ['i1'] });
    handleEconomy(w.nk, w.logger, w.dispatcher, w.f, 'salvage', 'bad body');
    handleShop(w.nk, w.logger, w.dispatcher, w.f, 'buy_bait', { defId: 'bait.shiny', count: 1 });
    handleShop(w.nk, w.logger, w.dispatcher, w.f, 'repair', {});
    handleCraft(w.nk, w.logger, w.dispatcher, w.f, 'merge', { items: ['i1', 'i2', 'i3'] });
    handleCraft(w.nk, w.logger, w.dispatcher, w.f, 'craft', { recipeId: 'x' });
    for (const action of ['open', 'put', 'take', 'expand'] as const) handleStash(w.nk, w.logger, w.dispatcher, w.f, action, {});
    expect(w.sent.map((m) => m.body.reason)).toEqual([
      'NOT_AT_SHOP', 'NOT_AT_SHOP', 'NOT_AT_SHOP', 'NOT_AT_SHOP',
      'NOT_AT_CRAFTSMAN', 'NOT_AT_CRAFTSMAN',
      'NOT_AT_BANK', 'NOT_AT_BANK', 'NOT_AT_BANK', 'NOT_AT_BANK',
    ]);
    expect(w.sent.every((m) => m.body.ok === false)).toBe(true);
    // Refusals still carry the balances.
    expect(w.sent[0].body).toMatchObject({ coin: 0, dust: 100 });
    expect(w.sent[2].body).toMatchObject({ coin: 0 });
    expect(w.sent[4].body).toMatchObject({ dust: 100 });
  });

  it('keeps a locked item out of a trade window', () => {
    const w = fake();
    w.put('i1', { locked: true });
    const b: TradePlayer = { ...w.f, presence: { userId: 'B', sessionId: 'sb', username: 'B', node: 'n' } as any, name: 'B' };
    const env: TradeEnv = { nk: w.nk, logger: w.logger, dispatcher: w.dispatcher, fishing: {} as any, serverId: 'mercan', players: { A: w.f, B: b }, trades: {} as { [id: string]: TradeRec } };
    handleTradeOp(env, w.f, OpCode.TRADE_OFFER, { userId: 'B' }, 0);
    handleTradeOp(env, b, OpCode.TRADE_REPLY, { accept: true }, 1);
    handleTradeOp(env, w.f, OpCode.TRADE_SET, { items: ['i1'] }, 2);
    const last = w.sent.filter((m) => m.op === OpCode.TRADE_STATE).slice(-1)[0].body;
    expect(last.reason).toBe('LOCKED');
    expect(last.you.items).toEqual([]);
  });
});
