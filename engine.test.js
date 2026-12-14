const test = require('node:test');
const assert = require('node:assert/strict');
const game = require('./engine');
const card = (rank, suit = 0, up = true, id = rank + suit * 13) => ({id, rank, suit, up});
function empty(mode) { const s = game.create(mode, 1, '1'); s.tableau.forEach(p => p.splice(0)); s.cells.forEach(p => p.splice(0)); s.foundations.forEach(p => p.splice(0)); s.stock = []; s.waste = []; s.completed = []; return s; }
test('deal numbers reconstruct physical cards and reject invalid ranks', () => {
  for (const mode of ['klondike', 'freecell', 'spider']) { const a = game.create(mode); assert.deepEqual(game.create(mode, 1, a.number), a); const b = game.create(mode, 1, '1'); assert.equal(b.number, '1'); assert.match(b.crc, /^[0-9A-F]{8}$/); assert.throws(() => game.create(mode, 1, '0')); assert.throws(() => game.create(mode, 1, String(BigInt(game.total(mode)) + 1n))); }
});
test('klondike draws, override, recycling, and immutable moves', () => {
  const s = empty('klondike'); s.stock = [card(1), card(2), card(3), card(4)]; const before = JSON.stringify(s); let n = game.apply(s, {type:'draw', count:3}); assert.deepEqual(n.waste.map(c => c.rank), [4,3,2]); n = game.apply(n, {type:'draw', count:1}); n = game.apply(n, {type:'recycle'}); assert.deepEqual(n.stock.map(c => c.rank), [1,2,3,4]); assert.equal(JSON.stringify(s), before); assert.equal(game.apply(s, {type:'draw', count:2}), null);
});
test('full runs, destinations, and malformed actions are checked', () => {
  const s = empty('klondike'); s.tableau[0] = [card(8,0), card(7,1), card(6,0)]; s.tableau[1] = [card(9,1)]; assert.ok(game.apply(s, {type:'move',from:'t0',to:'t1',count:3})); s.tableau[0][1].suit = 0; assert.equal(game.apply(s, {type:'move',from:'t0',to:'t1',count:3}), null); assert.equal(game.apply(s, {type:'move',from:'t00',to:'t1',count:1}), null); assert.equal(game.apply(s, {type:'move',from:'t0',to:'t1',count:0}), null);
});
test('freecell supermove capacity excludes destination and foundations cannot roll back', () => {
  const s = empty('freecell'); s.tableau.forEach((p,i) => { if (i > 1) p.push(card(2,0)); }); s.cells.forEach(p => p.push(card(1))); s.tableau[0] = [card(6,0),card(5,1)]; assert.equal(game.apply(s,{type:'move',from:'t0',to:'t1',count:2}),null); s.cells[0] = []; assert.ok(game.apply(s,{type:'move',from:'t0',to:'t1',count:2})); s.foundations[0] = [card(1)]; assert.equal(game.apply(s,{type:'move',from:'f0',to:'c0',count:1}),null);
});
test('spider deals require all columns and clears a same-suit run', () => {
  const s = empty('spider'); s.stock = Array.from({length:10}, (_,i) => card(i+1)); assert.equal(game.apply(s,{type:'deal'}),null); s.tableau.forEach(p => p.push(card(5))); assert.ok(game.apply(s,{type:'deal'})); s.tableau[0] = Array.from({length:12}, (_,i) => card(13-i)); s.tableau[1] = [card(1)]; const n = game.apply(s,{type:'move',from:'t1',to:'t0',count:1}); assert.equal(n.completed.length,1); assert.equal(n.tableau[0].length,0);
});
test('outcome sees waste cards reachable by repeated draw and detects no progress', () => {
  const s = empty('klondike'); s.tableau[0] = [card(13)]; assert.equal(game.outcome(s),'lost'); s.stock = [card(1),card(9)]; assert.equal(game.outcome(s),'playing'); assert.ok(game.hint(s));
  const f = empty('freecell'); f.foundations.forEach((p,i) => { for (let r=1;r<=13;r++) p.push(card(r,i)); }); assert.equal(game.outcome(f),'won');
});
test('spider suit variants use spades and hearts', () => {
  for (const [count, expected] of [[1,[3]], [2,[2,3]], [4,[0,1,2,3]]]) {
    const s = game.create('spider', count, '1');
    assert.deepEqual([...new Set([...s.tableau.flat(), ...s.stock].map(c => c.suit))].sort(), expected);
  }
  assert.throws(() => game.create('spider', 3, '1'));
});
test('winning requires all distinct cards and no remaining stock', () => {
  const s = empty('freecell');
  s.foundations.forEach((p,i) => { for (let r=1;r<=13;r++) p.push(card(r,i)); });
  assert.equal(game.outcome(s), 'won');
  s.foundations[1][0].id = s.foundations[0][0].id;
  assert.notEqual(game.outcome(s), 'won');
  s.foundations[1][0].id = 14;
  s.stock.push(card(1));
  assert.notEqual(game.outcome(s), 'won');
});
