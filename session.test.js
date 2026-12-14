const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
require('./engine.js');
const GameSession = require('./session.js');

class Storage {
  constructor() { this.data = {}; }
  getItem(k) { return this.data[k] || null; }
  setItem(k, v) { this.data[k] = v; }
}

test('replays saved cursor and redo, and branches on a new move', () => {
  const storage = new Storage();
  const game = new GameSession(storage, '1');
  assert.equal(game.state.number, '1');
  assert.equal(game.play({ type: 'draw', count: 3 }), true);
  assert.equal(game.play({ type: 'draw', count: 1 }), true);
  const after = JSON.stringify(game.state);
  assert.equal(game.undo(), true);
  const loaded = new GameSession(storage);
  assert.equal(loaded.count, 1);
  assert.equal(loaded.canRedo, true);
  assert.equal(loaded.redo(), true);
  assert.equal(JSON.stringify(loaded.state), after);
  assert.equal(loaded.undo(), true);
  assert.equal(loaded.play({ type: 'draw', count: 3 }), true);
  assert.equal(loaded.canRedo, false);
});

test('separate games, restart, invalid actions, and unavailable storage', () => {
  const storage = new Storage();
  const game = new GameSession(storage, '1');
  assert.equal(game.play({ type: 'unknown' }), false);
  assert.equal(game.play({ type: 'draw', count: 1 }), true);
  assert.equal(game.switchMode('freecell'), true);
  assert.equal(game.switchMode('invalid'), false);
  assert.equal(game.switchMode('klondike'), true);
  assert.equal(game.count, 1);
  assert.equal(game.restart(), true);
  assert.equal(game.state.number, '1');
  assert.equal(game.count, 0);
  assert.deepEqual(game.stats('klondike'), { wins: 0, losses: 0, fastWin: null, fastLoss: null });
  const broken = new GameSession({ getItem() { throw Error('blocked'); }, setItem() { throw Error('blocked'); } }, '1');
  assert.equal(broken.persistent, false);
  assert.equal(broken.play({ type: 'draw', count: 3 }), true);
});

test('rejects corrupted replay without inventing a result', () => {
  const storage = new Storage();
  const game = new GameSession(storage, '1');
  game.play({ type: 'draw', count: 3 });
  const key = Object.keys(storage.data)[0];
  const data = JSON.parse(storage.data[key]);
  data.games.klondike.actions[0] = { type: 'deal' };
  storage.data[key] = JSON.stringify(data);
  const restored = new GameSession(storage, '1');
  assert.equal(restored.count, 0);
  assert.equal(restored.result, 'playing');
  assert.equal(restored.stats('klondike').losses, 0);
});

test('clock starts on accepted play and excludes pause', () => {
  const original = Date.now;
  let now = 1000;
  Date.now = () => now;
  try {
    const game = new GameSession(null, '1');
    now += 100;
    assert.equal(game.elapsed, 0);
    game.play({ type: 'draw', count: 3 });
    now += 50;
    game.pause();
    now += 1000;
    assert.equal(game.elapsed, 50);
    game.resume(); now += 25;
    game.undo();
    assert.equal(game.elapsed, 75);
  } finally { Date.now = original; }
});

test('terminal result is committed once and cannot be undone after reload', () => {
  const fakeEngine = {
    create(mode, suits, number) { return { mode, suits, number: number || '1', crc: '12345678', step: 0 }; },
    apply(state, action) { return action.type === 'draw' ? { ...state, step: state.step + 1 } : null; },
    outcome(state) { return state.step ? 'won' : 'playing'; }
  };
  const context = { Solitaire: fakeEngine, Date, JSON };
  vm.runInNewContext(fs.readFileSync(require.resolve('./session.js'), 'utf8'), context);
  const storage = new Storage();
  const game = new context.GameSession(storage, '1');
  assert.equal(game.play({ type: 'draw', count: 3 }), true);
  assert.equal(game.result, 'won');
  assert.equal(game.stats('klondike').wins, 1);
  assert.equal(game.stats('klondike').fastWin.overrides, 0);
  assert.equal(game.undo(), false);
  assert.equal(game.play({ type: 'draw', count: 1 }), false);
  const loaded = new context.GameSession(storage);
  assert.equal(loaded.result, 'won');
  assert.equal(loaded.stats('klondike').wins, 1);
  assert.equal(loaded.undo(), false);
  assert.equal(loaded.restart(), true);
  assert.equal(loaded.stats('klondike').wins, 1);
  assert.equal(loaded.play({ type: 'draw', count: 3 }), true);
  assert.equal(loaded.stats('klondike').wins, 2);
});

test('an initially lost deal is recorded once and restored without recounting', () => {
  const fakeEngine = {
    create(mode, suits, number) { return { mode, suits, number: number || '1', crc: '12345678' }; },
    apply() { return null; },
    outcome() { return 'lost'; }
  };
  const context = { Solitaire: fakeEngine, Date, JSON };
  vm.runInNewContext(fs.readFileSync(require.resolve('./session.js'), 'utf8'), context);
  const storage = new Storage();
  const game = new context.GameSession(storage, '1');
  assert.equal(game.result, 'lost');
  assert.equal(game.stats('klondike').losses, 1);
  assert.equal(game.stats('klondike').fastLoss.moves, 0);
  assert.equal(game.undo(), false);
  const loaded = new context.GameSession(storage);
  assert.equal(loaded.result, 'lost');
  assert.equal(loaded.stats('klondike').losses, 1);
  assert.equal(loaded.restart(), true);
  assert.equal(loaded.stats('klondike').losses, 2);
  const again = new context.GameSession(storage);
  assert.equal(again.stats('klondike').losses, 2);
});

test('logs cumulative counters once on abandonment and preserves progress', () => {
  const storage = new Storage();
  storage.commits = [];
  storage.commit = function (key, snapshot, events) { this.data[key] = snapshot; this.commits.push(events); };
  const game = new GameSession(storage, '1', true);
  game.hintUsed();
  assert.equal(game.elapsed, 0);
  game.play({ type: 'draw', count: 1 });
  game.undo(); game.redo(); game.undo();
  game.play({ type: 'draw', count: 1 });
  assert.equal(game.progress('klondike').count, 1);
  const reload = new GameSession(storage);
  reload.restart();
  assert.equal(reload.events.length, 1);
  const event = reload.events[0];
  assert.equal(event.result, 'abandoned');
  assert.equal(event.hints, 1);
  assert.equal(event.undos, 2);
  assert.equal(event.overrides, 2);
  assert.equal(storage.commits.flat().length, 1);
  assert.equal(new GameSession(storage).events.length, 0);
  assert.equal(reload.stats('klondike').losses, 0);
  assert.equal(reload.progress('spider'), null);
});

test('commit failure and malformed storage do not overwrite data', () => {
  const storage = new Storage();
  storage.data['solitaire.session.v1'] = '{invalid';
  const game = new GameSession(storage, '1');
  assert.equal(game.persistent, false);
  game.play({ type: 'draw', count: 1 }); game.restart();
  assert.equal(storage.data['solitaire.session.v1'], '{invalid');
  assert.equal(game.events.length, 1);
  const failing = new Storage();
  failing.commit = () => { throw Error('quota'); };
  const failed = new GameSession(failing, '1');
  assert.equal(failed.persistent, false);
  failed.play({ type: 'draw', count: 1 }); failed.restart();
  assert.equal(failed.events.length, 1);
  assert.equal(failed._pending.length, 1);
});

test('legacy metadata-free saves load without logging synthetic events', () => {
  const storage = new Storage();
  const original = new GameSession(storage, '1');
  original.play({ type: 'draw', count: 1 });
  const key = 'solitaire.session.v1';
  const data = JSON.parse(storage.data[key]);
  const attempt = data.games.klondike;
  for (const field of ['id', 'startedAt', 'hints', 'undos', 'overrides']) delete attempt[field];
  storage.data[key] = JSON.stringify(data);
  const loaded = new GameSession(storage);
  assert.equal(loaded.count, 1);
  assert.equal(loaded.events.length, 0);
  loaded.restart();
  assert.equal(loaded.events[0].overrides, 1);
});

test('assistance survives undo and excludes a win from standard statistics', () => {
  const fakeEngine = {
    create(mode, suits, number) { return { mode, suits, number: number || '1', crc: '12345678', step: 0 }; },
    apply(state) { return { ...state, step: state.step + 1 }; },
    outcome(state) { return state.step >= 2 ? 'won' : 'playing'; },
    analyzeDeadEnd() { return 'blocked'; }
  };
  const context = { Solitaire: fakeEngine, Date, JSON };
  vm.runInNewContext(fs.readFileSync(require.resolve('./session.js'), 'utf8'), context);
  const game = new context.GameSession(new Storage(), '1');
  game.play({ type: 'draw', count: 1 }); game.undo();
  assert.equal(game.assisted, true);
  assert.equal(game.recordDeadEnd(), false);
  game.play({ type: 'draw', count: 3 }); game.play({ type: 'draw', count: 3 });
  assert.equal(game.result, 'won'); assert.equal(game.events[0].overrides, 1);
  assert.equal(game.stats('klondike').wins, 0);
});

test('proof is required and active branch states exclude redo', () => {
  let proof = 'unknown';
  const fakeEngine = {
    create(mode, suits, number) { return { mode, suits, number: number || '1', crc: '12345678', step: 0 }; },
    apply(state) { return { ...state, step: state.step + 1 }; },
    outcome() { return 'playing'; }, analyzeDeadEnd() { return proof; }
  };
  const context = { Solitaire: fakeEngine, Date, JSON };
  vm.runInNewContext(fs.readFileSync(require.resolve('./session.js'), 'utf8'), context);
  const storage = new Storage(), game = new context.GameSession(storage, '1');
  game.play({ type: 'draw', count: 3 }); game.undo();
  assert.equal(game.recentStates().length, 1);
  assert.equal(game.recordDeadEnd(), false);
  proof = 'blocked'; assert.equal(game.recordDeadEnd(), true);
  assert.equal(game.recordDeadEnd(), false);
  assert.equal(new context.GameSession(storage).stats('klondike').losses, 1);
});

test('migrates assisted legacy totals once and fails visibly on conflicts', () => {
  const storage = new Storage();
  new GameSession(storage, '1');
  const key = 'solitaire.session.v1', data = JSON.parse(storage.data[key]);
  delete data.standardStatsMigrated;
  const initial = globalThis.Solitaire.create('klondike', 1, '1');
  const base = { mode: 'klondike', suits: 1, number: '1', crc: initial.crc, result: 'won', ms: 50, moves: 10, overrides: 1 };
  storage.events = [{ ...base, id: 'assisted' }, { ...base, id: 'standard', ms: 100, overrides: 0 }];
  data.stats.klondike.wins = 3;
  data.stats.klondike.fastWin = { ms: 50, number: '1', crc: initial.crc, suits: 1, moves: 10, overrides: 1 };
  storage.data[key] = JSON.stringify(data);
  const migrated = new GameSession(storage);
  assert.equal(migrated.stats('klondike').wins, 2);
  assert.equal(migrated.stats('klondike').fastWin.ms, 100);
  assert.equal(new GameSession(storage).stats('klondike').wins, 2);
  delete data.standardStatsMigrated; storage.data[key] = JSON.stringify(data);
  storage.events.push({ ...storage.events[0], ms: 60 });
  const conflict = new GameSession(storage);
  assert.equal(conflict.persistent, false);
  assert.equal(storage.data[key], JSON.stringify(data));
});
