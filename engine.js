/* Dependency-free solitaire rules. Arrays are bottom-to-top; deal numbers are
   one-based lexicographic ranks of the physical-card permutation. apply never
   changes its input. moves includes both draw-three and draw-one options. */
(function (root) {
  'use strict';
  const factorial = [1n];
  function fact(n) {
    while (factorial.length <= n) {
      factorial.push(factorial.at(-1) * BigInt(factorial.length));
    }
    return factorial[n];
  }
  function size(mode) {
    switch (mode) {
      case 'klondike': case 'freecell': return 52;
      case 'spider': return 104;
      default: throw new Error('Invalid mode');
    }
  }
  function checkSuits(mode, suits) {
    if (mode !== 'spider') return;
    switch (suits) {
      case 1: case 2: case 4: return;
      default: throw new Error('Invalid suit count');
    }
  }
  function total(mode, suits = 1) {
    checkSuits(mode, suits);
    return String(fact(size(mode)));
  }
  function randomIndex(n) {
    const limit = Math.floor(4294967296 / n) * n;
    const a = new Uint32Array(1);
    let x;
    do {
      if (root.crypto && root.crypto.getRandomValues) {
        root.crypto.getRandomValues(a);
      } else if (typeof require === 'function') {
        a[0] = require('node:crypto').randomBytes(4).readUInt32LE();
      } else {
        throw new Error('Secure randomness unavailable');
      }
      x = a[0];
    } while (x >= limit);
    return x % n;
  }
  function rank(ids) {
    let n = 0n;
    const pool = Array.from({length: ids.length}, (_, i) => i);
    for (const id of ids) {
      const k = pool.indexOf(id);
      n = n * BigInt(pool.length) + BigInt(k);
      pool.splice(k, 1);
    }
    return n + 1n;
  }
  function unrank(n, length) {
    n--;
    const pool = Array.from({length}, (_, i) => i), ids = [];
    for (let i = length; i; i--) {
      const f = fact(i - 1), k = Number(n / f);
      n %= f;
      ids.push(pool.splice(k, 1)[0]);
    }
    return ids;
  }
  function crc(ids) {
    let c = 0xffffffff;
    for (const b of ids) {
      c ^= b;
      for (let i = 0; i < 8; i++) c = (c >>> 1) ^ (-(c & 1) & 0xedb88320);
    }
    return ((c ^ 0xffffffff) >>> 0).toString(16).toUpperCase().padStart(8, '0');
  }
  function create(mode, suits = 1, numberString) {
    const length = size(mode);
    checkSuits(mode, suits);
    let ids;
    if (numberString === undefined) {
      ids = Array.from({length}, (_, i) => i);
      for (let i = length - 1; i > 0; i--) {
        const j = randomIndex(i + 1);
        [ids[i], ids[j]] = [ids[j], ids[i]];
      }
    } else {
      if (typeof numberString !== 'string' || !/^[1-9]\d*$/.test(numberString)) throw new Error('Invalid deal number');
      const n = BigInt(numberString);
      if (n > fact(length)) throw new Error('Invalid deal number');
      ids = unrank(n, length);
    }
    const number = String(rank(ids));
    const deck = ids.map(id => ({
      id,
      rank: id % 13 + 1,
      suit: mode === 'spider'
        ? (suits === 1 ? 3 : suits === 2 ? 3 - Math.floor(id / 13) % 2 : Math.floor(id / 13) % 4)
        : Math.floor(id / 13),
      up: false
    }));
    const s = {
      mode, suits, number, crc: crc(ids), tableau: [], cells: [], foundations: [],
      stock: [], waste: [], completed: []
    };
    if (mode === 'klondike') {
      s.tableau = Array.from({length: 7}, () => []);
      s.foundations = Array.from({length: 4}, () => []);
      for (let i = 0; i < 7; i++) {
        for (let j = 0; j <= i; j++) {
          const c = deck.shift();
          c.up = j === i;
          s.tableau[i].push(c);
        }
      }
      s.stock = deck;
    } else if (mode === 'freecell') {
      s.tableau = Array.from({length: 8}, () => []);
      s.cells = Array.from({length: 4}, () => []);
      s.foundations = Array.from({length: 4}, () => []);
      deck.forEach((c, i) => {
        c.up = true;
        s.tableau[i % 8].push(c);
      });
    } else {
      s.tableau = Array.from({length: 10}, () => []);
      for (let i = 0; i < 10; i++) {
        for (let j = 0; j < (i < 4 ? 6 : 5); j++) {
          const c = deck.shift();
          c.up = j === (i < 4 ? 5 : 4);
          s.tableau[i].push(c);
        }
      }
      s.stock = deck;
    }
    return s;
  }
  const top = a => a[a.length - 1];
  const color = c => c.suit === 1 || c.suit === 2;
  function stackValid(run, mode) {
    return run.every((c, i) => c.up && (!i || (
      run[i - 1].rank === c.rank + 1 &&
      (mode === 'spider' ? run[i - 1].suit === c.suit : color(run[i - 1]) !== color(c))
    )));
  }
  function pile(s, name) {
    if (name === 'w') return s.waste;
    if (typeof name !== 'string' || !/^[tcf](0|[1-9]\d*)$/.test(name)) return null;
    const a = name[0] === 't' ? s.tableau : name[0] === 'c' ? s.cells : s.foundations;
    return a[Number(name.slice(1))] || null;
  }
  // An empty destination cannot double as space to park a card in transit.
  function carryLimit(s, destination = -1) {
    const free = s.cells.filter(p => !p.length).length;
    const spare = s.tableau.filter((p, i) => !p.length && i !== destination).length;
    return (free + 1) * 2 ** spare;
  }
  function legalMove(s, a) {
    if (!a || a.type !== 'move' || !Number.isSafeInteger(a.count) || a.count < 1 || a.from === a.to) return false;
    const src = pile(s, a.from), dst = pile(s, a.to);
    if (!src || !dst || src.length < a.count || a.to === 'w') return false;
    const from = a.from[0], to = a.to[0];
    switch (from) {
      case 't': case 'c': case 'f': case 'w': break;
      default: return false;
    }
    switch (to) {
      case 't': case 'c': case 'f': break;
      default: return false;
    }
    if (from !== 't' && a.count !== 1) return false;
    if (from === 'f' && s.mode !== 'klondike') return false;
    const run = src.slice(-a.count), c = run[0], d = top(dst);
    if (!stackValid(run, s.mode)) return false;
    if (to === 'c') return s.mode === 'freecell' && a.count === 1 && !dst.length;
    if (to === 'f') {
      return s.mode !== 'spider' && a.count === 1 && Number(a.to.slice(1)) === c.suit &&
        (d ? d.suit === c.suit && d.rank + 1 === c.rank : c.rank === 1);
    }
    if (s.mode === 'freecell' && a.count > 1) {
      if (a.count > carryLimit(s, Number(a.to.slice(1)))) return false;
    }
    if (!d) return s.mode !== 'klondike' || c.rank === 13;
    return d.up && d.rank === c.rank + 1 && (s.mode === 'spider' || color(d) !== color(c));
  }
  function moves(s) {
    const out = [];
    const sources = [
      ...s.tableau.map((_, i) => 't' + i), ...s.cells.map((_, i) => 'c' + i),
      ...s.foundations.map((_, i) => 'f' + i), ...(s.mode === 'klondike' ? ['w'] : [])
    ];
    const dests = [
      ...s.tableau.map((_, i) => 't' + i), ...s.cells.map((_, i) => 'c' + i),
      ...s.foundations.map((_, i) => 'f' + i)
    ];
    for (const from of sources) {
      for (let count = 1; count <= (from[0] === 't' ? pile(s, from).length : 1); count++) {
        for (const to of dests) {
          const a = {type: 'move', from, to, count};
          if (legalMove(s, a)) out.push(a);
        }
      }
    }
    if (s.mode === 'klondike') {
      if (s.stock.length) out.push({type: 'draw', count: 3}, {type: 'draw', count: 1});
      else if (s.waste.length) out.push({type: 'recycle'});
    }
    if (canDealSpider(s)) out.push({type: 'deal'});
    return out;
  }
  function canDealSpider(s) {
    return s.mode === 'spider' && s.tableau.length === 10 &&
      s.stock.length >= 10 && s.stock.length <= 50 && s.stock.length % 10 === 0 &&
      (s.tableau.every(p => p.length) || s.tableau.reduce((n, p) => n + p.length, 0) < 10);
  }
  function clearSpider(s) {
    let changed;
    do {
      changed = false;
      for (const p of s.tableau) {
        const run = p.slice(-13);
        if (run.length === 13 && run[0].rank === 13 && run[12].rank === 1 && stackValid(run, 'spider')) {
          s.completed.push(p.splice(-13));
          if (p.length) top(p).up = true;
          changed = true;
        }
      }
    } while (changed);
  }
  function apply(s, a) {
    if (!a || typeof a !== 'object') return null;
    if (a.type === 'move') {
      if (!legalMove(s, a)) return null;
    } else if (a.type === 'draw') {
      if (s.mode !== 'klondike' || !s.stock.length || (a.count !== 1 && a.count !== 3)) return null;
    } else if (a.type === 'recycle') {
      if (s.mode !== 'klondike' || s.stock.length || !s.waste.length) return null;
    } else if (a.type === 'deal') {
      if (!canDealSpider(s)) return null;
    } else return null;
    const n = JSON.parse(JSON.stringify(s));
    if (a.type === 'move') {
      const src = pile(n, a.from), dst = pile(n, a.to);
      dst.push(...src.splice(-a.count));
      if (a.from[0] === 't' && src.length) top(src).up = true;
    } else if (a.type === 'draw') {
      for (let i = 0; i < a.count && n.stock.length; i++) {
        const c = n.stock.pop();
        c.up = true;
        n.waste.push(c);
      }
    } else if (a.type === 'recycle') {
      while (n.waste.length) {
        const c = n.waste.pop();
        c.up = false;
        n.stock.push(c);
      }
    } else {
      for (const p of n.tableau) {
        const c = n.stock.pop();
        c.up = true;
        p.push(c);
      }
    }
    if (n.mode === 'spider') clearSpider(n);
    return n;
  }
  function progress(s, a) {
    if (a.type !== 'move') return a.type === 'deal';
    const src = pile(s, a.from), dst = pile(s, a.to);
    if (a.from[0] === 'c' && a.to[0] === 'c') return false;
    if (a.from[0] === 't' && a.to[0] === 't' && !dst.length && a.count === src.length) return false;
    return true;
  }
  function won(s) {
    if (s.tableau.some(p => p.length) || s.cells.some(p => p.length) || s.stock.length || s.waste.length) return false;
    const piles = s.mode === 'spider' ? s.completed : s.foundations;
    if (s.mode === 'spider') {
      if (s.foundations.some(p => p.length) || piles.length !== 8 ||
          !piles.every(p => p.length === 13 && p[0].rank === 13 && p[12].rank === 1 && stackValid(p, 'spider'))) return false;
    } else if (s.completed.length || piles.length !== 4 ||
        !piles.every((p, i) => p.length === 13 && p.every((c, j) => c.suit === i && c.rank === j + 1))) return false;
    const cards = piles.flat();
    return new Set(cards.map(c => c.id)).size === cards.length;
  }
  function outcome(s) {
    if (won(s)) return 'won';
    if (moves(s).some(a => progress(s, a))) return 'playing';
    if (s.mode === 'klondike') {
      let n = s;
      const seen = new Set();
      while (true) {
        const key = n.stock.map(c => c.id).join(',') + '|' + n.waste.map(c => c.id).join(',');
        if (seen.has(key)) break;
        seen.add(key);
        if (moves(n).some(a => a.type === 'move' && progress(n, a))) return 'playing';
        n = apply(n, n.stock.length ? {type: 'draw', count: 1} : {type: 'recycle'});
        if (!n) break;
      }
    }
    return 'lost';
  }
  // A column's screen position and the order of the free cells do not affect
  // future moves. The order of the stock and waste does. Keep these two piles
  // separate even when one is empty.
  function positionKey(s) {
    const encode = p => p.map(c => String.fromCharCode(65 + 13*c.suit + c.rank + (c.up ? 0 : 64))).join('');
    return [
      s.mode, s.suits, s.tableau.map(encode).sort().join(','), s.cells.map(encode).sort().join(','),
      s.foundations.map(p=>p.length).join(','), s.completed.length, encode(s.stock), encode(s.waste)
    ].join('|');
  }
  function repeatDistance(history) {
    if(history.length<2)return 0;
    const key=positionKey(history.at(-1));
    for(let i=history.length-2;i>=0;i--){
      if(positionKey(history[i])===key)return history.length-1-i;
    }
    return 0;
  }
  function orderedMoves(s) {
    const all=moves(s).filter(a=>a.type!=='draw'||a.count===3);
    function score(a){
      if(a.type==='deal')return -5;
      if(a.type!=='move')return -10;
      const src=pile(s,a.from), dst=pile(s,a.to), moving=src[src.length-a.count];
      if(!progress(s,a))return -1000;
      if(src.length>a.count && !src.at(-a.count-1).up)return 200;
      if(a.to[0]==='f')return 100;
      if(a.from==='w')return 70;
      if(a.from[0]==='f')return -100;
      if(a.to[0]==='c')return -20;
      if(s.mode==='spider' && dst.length && top(dst).suit===moving.suit)return 40;
      return a.from[0]==='c'?30:10;
    }
    return all.sort((a,b)=>score(b)-score(a));
  }

  // Search only the reversible part of a position. Reaching a reveal, a stock
  // card that can be played, or another irreversible advance is an exit.
  // The search never needs to inspect the card underneath a face-down card.
  // Only complete exhaustion is proof; a budget cutoff is inconclusive.
  function* inspectLoop(start,history=[],budget=1400) {
    if(won(start))return {status:'open',action:null};
    const exposed=new Set();
    for(const s of history)for(const c of s.waste)exposed.add(c.id);
    const prior=new Set(history.map(positionKey));
    const visited=new Set([positionKey(start)]);
    const queue=[{s:start,first:null}];
    let fallback=null;
    for(let i=0;i<queue.length;i++){
      const {s,first}=queue[i];
      queue[i]=null;
      const actions=orderedMoves(s);
      for(const a of actions){
        const choice=first||a;
        if(a.type==='deal')return {status:'open',action:choice};
        if(a.type==='draw' && history.length && s.stock.slice(-3).some(c=>!exposed.has(c.id))){
          // A packet the player has never seen is a reason to explore, not a
          // license to inspect the next three cards when choosing a hint.
          return {status:'open',action:choice};
        }
        if(a.type==='move'){
          const source=pile(s,a.from);
          if(a.from==='w' || (a.to[0]==='f' && s.mode==='freecell') ||
            (source.length>a.count && !source.at(-a.count-1).up)){
            return {status:'open',action:choice};
          }
          if(!progress(s,a))continue;
        }
        const next=apply(s,a);
        if(!next)return {status:'unknown',action:null};
        if(next.completed.length>s.completed.length || won(next))return {status:'open',action:choice};
        const key=positionKey(next);
        if(visited.has(key))continue;
        visited.add(key);
        if(!first && !prior.has(key) && !fallback && a.from?.[0]!=='f')fallback=a;
        queue.push({s:next,first:choice});
      }
      if(visited.size>budget)return {status:'unknown',action:fallback};
      yield;
    }
    return {status:'blocked',action:null,positions:visited.size};
  }
  function analyzeDeadEnd(s){
    const it=inspectLoop(s);
    let step;
    do {step=it.next();} while(!step.done);
    return step.value.status;
  }
  function hint(s,history=[s]){
    const it=inspectLoop(s,history);
    let step;
    do {step=it.next();} while(!step.done);
    return step.value.action;
  }
  const api = {create, moves, apply, outcome, hint, total, carryLimit, stackValid, canDealSpider,
    positionKey, repeatDistance, inspectLoop, analyzeDeadEnd};
  if (typeof module !== 'undefined' && module.exports) module.exports = api;
  root.Solitaire = api;
})(globalThis);
