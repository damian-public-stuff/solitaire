const test = require('node:test');
const assert = require('node:assert/strict');
const { summarize } = require('./trends.js');
const now = new Date(2026, 10, 8, 12).getTime();
function event(id, result, extras = {}) {
  return { id, mode: 'klondike', suits: 1, number: '1', crc: 'ABCDEF12', result, endedAt: now - 1000, startedAt: now - 5000, ms: 4000, moves: 10, hints: 1, undos: 2, overrides: 0, ...extras };
}

test('aggregates completed results and breaks streak on abandonment', () => {
  const rows = [event('a', 'won'), event('b', 'won', { ms: 2000 }), event('c', 'abandoned'), event('d', 'lost'), event('e', 'lost')];
  const s = summarize(rows, 'klondike', 'all', 0, now);
  assert.equal(s.wins, 2); assert.equal(s.losses, 2); assert.equal(s.abandoned, 1);
  assert.equal(s.bestWinStreak, 2); assert.equal(s.lossStreak, 2); assert.equal(s.winStreak, 0);
  assert.equal(s.avgWinMs, 3000); assert.equal(s.avgMoves, 10);
  assert.equal(s.hints, 4); assert.equal(s.undos, 8);
  assert.equal(s.fastWin.id, 'b'); assert.equal(s.rows[0].id, 'e');
});

test('filters variants and rejects unsupported classifications', () => {
  const rows = [event('a', 'won'), event('b', 'lost', { overrides: 1 }), event('c', 'won', { mode: 'spider', suits: 2 }), event('d', 'won', { mode: 'freecell' })];
  assert.equal(summarize(rows, 'klondike', 'standard', 0, now).wins, 1);
  assert.equal(summarize(rows, 'klondike', 'override', 0, now).losses, 1);
  assert.equal(summarize(rows, 'spider', '2', 0, now).wins, 1);
  assert.equal(summarize(rows, 'spider', '1', 0, now).wins, 0);
  assert.equal(summarize(rows, 'freecell', 'override', 0, now).rows.length, 0);
  assert.equal(summarize(rows, 'klondike', 'all', 8, now).rows.length, 0);
});

test('uses inclusive local calendar days and rejects future dates', () => {
  const midnight = new Date(2026, 10, 2).getTime();
  const rows = [event('edge', 'won', { endedAt: midnight, startedAt: midnight }), event('old', 'lost', { endedAt: midnight - 1, startedAt: midnight - 1 }), event('future', 'won', { endedAt: now + 1 })];
  const s = summarize(rows, 'klondike', 'all', 7, now);
  assert.equal(s.daily.length, 7); assert.equal(s.daily[0].date, '2026-11-02');
  assert.equal(s.daily[6].date, '2026-11-08'); assert.equal(s.daily[0].wins, 1);
  assert.equal(s.wins, 1); assert.equal(s.losses, 0);
});

test('deduplicates identical attempts and rejects conflicting or invalid records', () => {
  const a = event('a', 'won');
  const s = summarize([a, { ...a }, event('b', 'lost'), event('b', 'won'), event('c', 'won', { number: '01' }), event('d', 'won', { endedAt: now + 1 })], 'klondike', 'all', 0, now);
  assert.equal(s.rows.length, 1); assert.equal(s.rows[0].id, 'a');
  assert.equal(s.wins, 1); assert.equal(s.losses, 0);
});
