'use strict';
const fs = require('node:fs');
const engine = require('../../engine.js');
global.Solitaire = engine;
const Session = require('../../session.js');
const cases = [];
for (const [mode, suits] of [['klondike', 1], ['freecell', 1], ['spider', 1], ['spider', 2], ['spider', 4]]) {
  for (const number of ['1', engine.total(mode), '30049075799529427238824045727080010904484541431109879625878480152858']) {
    let board = engine.create(mode, suits, number);
    const steps = [];
    for (let i = 0; i < 12; i++) {
      const moves = engine.moves(board);
      const action = moves.find(m => m.type === (mode === 'klondike' ? 'draw' : 'deal')) || moves[i % Math.max(1, moves.length)] || null;
      steps.push({ board, moves, action });
      if (!action || engine.outcome(board) !== 'playing') break;
      board = engine.apply(board, action);
    }
    cases.push({ mode, suits, number, steps });
  }
}
let stored = null;
const storage = { getItem: () => stored, setItem: (_key, value) => { stored = value; } };
const session = new Session(storage, '1', true);
session.play({ type: 'draw', count: 3 });
session.play({ type: 'draw', count: 1 });
session.undo();
session.save();
const endings = require('../memory/hands.json').map(({mode, number, actions, expect}) => {
  let board = engine.create(mode, 1, number);
  const steps = actions.map(action => {
    const current = {action, key: engine.positionKey(board), outcome: engine.outcome(board)};
    board = engine.apply(board, action);
    if (!board) throw Error('Fixture contains an illegal action');
    return current;
  });
  if (engine.outcome(board) !== expect) throw Error('Incorrect fixture outcome');
  return {mode, number, steps, board, expect};
});
fs.writeFileSync(process.argv[2], JSON.stringify({ cases, endings, snapshot: JSON.parse(stored), snapshotBoard: session.state }));
