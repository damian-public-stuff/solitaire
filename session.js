(function (root) {
  'use strict';
  const engine = root.Solitaire;
  const key = 'solitaire.session.v1';
  const modes = ['klondike', 'freecell', 'spider'];
  const emptyStats = () => ({ wins: 0, losses: 0, fastWin: null, fastLoss: null });
  let sequence = 0;
  function attemptId() {
    if (root.crypto && typeof root.crypto.randomUUID === 'function') return root.crypto.randomUUID();
    return Date.now().toString(36) + '-' + (++sequence).toString(36) + '-' + Math.random().toString(36).slice(2);
  }
  function clock() { return root.window === root && root.performance && typeof root.performance.now === 'function' ? root.performance.now() : Date.now(); }
  function modeOK(mode) {
    switch (mode) { case 'klondike': case 'freecell': case 'spider': return true; default: return false; }
  }
  function suitsOK(mode, suits) {
    switch (mode) {
      case 'klondike': case 'freecell': return suits === 1;
      case 'spider': switch (suits) { case 1: case 2: case 4: return true; default: return false; }
      default: return false;
    }
  }
  function resultOK(result) {
    switch (result) { case 'playing': case 'won': case 'lost': return true; default: return false; }
  }
  const nonnegative = n => Number.isSafeInteger(n) && n >= 0;
  function actionCopy(a) {
    if (!a || typeof a !== 'object' || Array.isArray(a)) return null;
    switch (a.type) {
      case 'move': return typeof a.from === 'string' && typeof a.to === 'string' && Number.isSafeInteger(a.count) ? { type: 'move', from: a.from, to: a.to, count: a.count } : null;
      case 'draw': return a.count === 1 || a.count === 3 ? { type: 'draw', count: a.count } : null;
      case 'recycle': return { type: 'recycle' };
      case 'deal': return { type: 'deal' };
      default: return null;
    }
  }
  function validRecord(r, mode) {
    if (r === null) return true;
    if (!r || typeof r !== 'object' || !nonnegative(r.ms) || !nonnegative(r.moves) || !nonnegative(r.overrides) || typeof r.number !== 'string' || !/^[1-9]\d*$/.test(r.number) || typeof r.crc !== 'string' || !/^[0-9A-F]{8}$/.test(r.crc)) return false;
    if (!suitsOK(mode, r.suits)) return false;
    try { return engine.create(mode, r.suits, r.number).crc === r.crc; } catch (_) { return false; }
  }
  function readStats(s, mode) {
    if (!s || !nonnegative(s.wins) || !nonnegative(s.losses) || !validRecord(s.fastWin, mode) || !validRecord(s.fastLoss, mode) || (!s.wins && s.fastWin !== null) || (!s.losses && s.fastLoss !== null)) return null;
    return { wins: s.wins, losses: s.losses, fastWin: s.fastWin, fastLoss: s.fastLoss };
  }
  function makeAttempt(mode, suits, number) {
    const state = engine.create(mode, suits, number);
    return { id: attemptId(), mode, suits, number: state.number, actions: [], cursor: 0, elapsed: 0, started: false, startedAt: null, hints: 0, undos: 0, overrides: 0, provenBlocked: false, result: 'playing', states: [state] };
  }
  function restore(a, mode) {
    try {
      if (!a || a.mode !== mode || !suitsOK(mode, a.suits) || typeof a.number !== 'string' || !Array.isArray(a.actions) || a.actions.length > 100000 || !nonnegative(a.cursor) || a.cursor > a.actions.length || !nonnegative(a.elapsed) || typeof a.started !== 'boolean' || (!a.started && (a.elapsed || a.actions.length)) || !resultOK(a.result)) return null;
      const attempt = makeAttempt(mode, a.suits, a.number);
      for (const item of a.actions) {
        const previousOutcome = engine.outcome(attempt.states[attempt.states.length - 1]);
        if (previousOutcome !== 'playing') return null;
        const action = actionCopy(item);
        if (!action) return null;
        const next = engine.apply(attempt.states[attempt.states.length - 1], action);
        if (!next) return null;
        attempt.actions.push(action); attempt.states.push(next);
      }
      let checkState = attempt.states[a.cursor];
      if (mode === 'spider' && a.result === 'lost' && engine.canDealSpider(checkState) && checkState.tableau.some(p => !p.length))
        checkState = {...checkState, stock: []};
      const outcome = engine.outcome(checkState);
      if (a.provenBlocked !== undefined && typeof a.provenBlocked !== 'boolean') return null;
      if (a.provenBlocked) {
        if (a.result !== 'lost' || (mode === 'klondike' && a.overrides !== 0) || typeof engine.analyzeDeadEnd !== 'function' || engine.analyzeDeadEnd(checkState) !== 'blocked') return null;
      } else if (a.result !== outcome) return null;
      if (a.result !== 'playing' && a.cursor !== a.actions.length) return null;
      attempt.cursor = a.cursor; attempt.elapsed = a.elapsed; attempt.started = a.started; attempt.result = a.result;
      if (a.id !== undefined && (typeof a.id !== 'string' || !a.id)) return null;
      for (const field of ['hints', 'undos', 'overrides']) if (a[field] !== undefined && !nonnegative(a[field])) return null;
      if (a.startedAt !== undefined && a.startedAt !== null && !nonnegative(a.startedAt)) return null;
      attempt.id = a.id || attempt.id;
      attempt.hints = a.hints || 0; attempt.undos = a.undos || 0;
      attempt.overrides = a.overrides === undefined ? attempt.actions.slice(0, a.cursor).filter(item => item.type === 'draw' && item.count === 1).length : a.overrides;
      attempt.startedAt = a.startedAt == null ? null : a.startedAt;
      attempt.provenBlocked = !!a.provenBlocked;
      return attempt;
    } catch (_) { return null; }
  }
  class GameSession {
    constructor(storage, firstNumber, startPaused = false) {
      this.storage = storage || null; this.persistent = !!storage; this._paused = !!startPaused; this._since = null;
      this.events = []; this._pending = []; this._standardStatsMigrated = true;
      this._games = {}; this._stats = {}; this._mode = 'klondike';
      for (const mode of modes) this._stats[mode] = emptyStats();
      let data = null;
      try { if (this.storage) { const raw = this.storage.getItem(key); if (raw) { data = JSON.parse(raw); if (!data || data.version !== 1 || !data.games || typeof data.games !== 'object' || !data.stats || typeof data.stats !== 'object' || !modeOK(data.mode)) { data = null; this.persistent = false; } } } } catch (_) { this.persistent = false; }
      if (data && data.version === 1 && data.games && data.stats) {
        for (const mode of modes) {
          this._games[mode] = restore(data.games[mode], mode);
          if (data.games[mode] && !this._games[mode]) this.persistent = false;
          const stats = readStats(data.stats[mode], mode);
          if (!stats) this.persistent = false;
          this._stats[mode] = stats || emptyStats();
        }
        if (modeOK(data.mode)) this._mode = data.mode;
        if (data.standardStatsMigrated === true) this._standardStatsMigrated = true;
        else if (data.standardStatsMigrated === undefined || data.standardStatsMigrated === false) this._standardStatsMigrated = false;
        else this.persistent = false;
        if (!this._standardStatsMigrated && this.persistent && this.storage && this.storage.events !== undefined) this._migrateStandard(this.storage.events);
        else if (!this._standardStatsMigrated && this.storage && this.storage.events === undefined) this._standardStatsMigrated = true;
      }
      if (!this._games[this._mode]) {
        try { this._games[this._mode] = makeAttempt(this._mode, 1, this._mode === 'klondike' ? firstNumber : undefined); }
        catch (_) { this._games[this._mode] = makeAttempt(this._mode, 1); }
        this._finishInitial();
        this.save();
      }
      this._startClock();
      if (data && data.standardStatsMigrated !== true && this._standardStatsMigrated) this.save();
    }
    get _attempt() { return this._games[this._mode]; }
    get state() { return this._attempt.states[this._attempt.cursor]; }
    get result() { return this._attempt.result; }
    get count() { return this._attempt.cursor; }
    get canUndo() { return this.result === 'playing' && this.count > 0; }
    get canRedo() { return this.result === 'playing' && this.count < this._attempt.actions.length; }
    get assisted() { return this._mode === 'klondike' && this._attempt.overrides > 0; }
    recentStates() { return this._attempt.states.slice(0, this.count + 1); }
    get elapsed() { return Math.floor(this._attempt.elapsed + (this._since === null ? 0 : Math.max(0, clock() - this._since))); }
    stats(mode) { return modeOK(mode) ? JSON.parse(JSON.stringify(this._stats[mode])) : emptyStats(); }
    progress(mode) {
      if (!modeOK(mode) || !this._games[mode]) return null;
      const a = this._games[mode];
      return { count: a.cursor, started: a.started, result: a.result, suits: a.suits, number: a.number, elapsed: mode === this._mode ? this.elapsed : a.elapsed };
    }
    hintUsed() { this._attempt.hints++; this.save(); }
    _stopClock() { if (this._since !== null) { this._attempt.elapsed = this.elapsed; this._since = null; } }
    _startClock() { if (!this._paused && this._attempt.started && this.result === 'playing' && this._since === null) this._since = clock(); }
    _log(result) {
      const a = this._attempt;
      const event = { id: a.id, mode: a.mode, suits: a.suits, number: a.number, crc: this.state.crc, result, endedAt: Date.now(), startedAt: a.startedAt === null ? Date.now() : a.startedAt, ms: a.elapsed, moves: a.cursor, hints: a.hints, undos: a.undos, overrides: a.overrides };
      this.events.push(event); this._pending.push(event);
    }
    _finish(result) {
      this._stopClock(); this._attempt.result = result;
      const stats = this._stats[this._mode], win = result === 'won', field = win ? 'fastWin' : 'fastLoss';
      const record = { ms: this._attempt.elapsed, number: this.state.number, crc: this.state.crc, suits: this.state.suits, moves: this.count, overrides: this._attempt.overrides };
      if (!this.assisted) {
        stats[win ? 'wins' : 'losses']++;
        if (!stats[field] || record.ms < stats[field].ms) stats[field] = record;
      }
      this._log(result);
    }
    _migrateStandard(events) {
      if (!Array.isArray(events)) { this.persistent = false; return; }
      const seen = new Map();
      for (const event of events) {
        if (!event || typeof event.id !== 'string' || !event.id || !modeOK(event.mode) || !resultOK(event.result) && event.result !== 'abandoned' || !nonnegative(event.overrides)) { this.persistent = false; return; }
        const text = JSON.stringify(event);
        if (seen.has(event.id) && seen.get(event.id) !== text) { this.persistent = false; return; }
        seen.set(event.id, text);
      }
      const history = Array.from(seen.values(), value => JSON.parse(value)).filter(e => e.mode === 'klondike' && (e.result === 'won' || e.result === 'lost'));
      const stats = this._stats.klondike;
      const wins = history.filter(e => e.result === 'won' && e.overrides > 0).length;
      const losses = history.filter(e => e.result === 'lost' && e.overrides > 0).length;
      if (wins > stats.wins || losses > stats.losses) { this.persistent = false; return; }
      for (const event of history) {
        if (!nonnegative(event.ms) || !nonnegative(event.moves) || !validRecord({ ms: event.ms, number: event.number, crc: event.crc, suits: event.suits, moves: event.moves, overrides: event.overrides }, 'klondike')) { this.persistent = false; return; }
      }
      stats.wins -= wins; stats.losses -= losses;
      for (const [result, field] of [['won', 'fastWin'], ['lost', 'fastLoss']]) {
        if (stats[field] && stats[field].overrides > 0) {
          stats[field] = null;
          for (const e of history) if (e.result === result && e.overrides === 0 && (!stats[field] || e.ms < stats[field].ms)) stats[field] = { ms: e.ms, number: e.number, crc: e.crc, suits: e.suits, moves: e.moves, overrides: 0 };
        }
      }
      this._standardStatsMigrated = true;
    }
    _finishInitial() {
      switch (engine.outcome(this.state)) {
        case 'playing': return;
        case 'won': this._finish('won'); return;
        case 'lost': this._finish('lost'); return;
        default: throw new Error('Invalid engine outcome');
      }
    }
    play(input) {
      if (this.result !== 'playing') return false;
      const action = actionCopy(input); if (!action) return false;
      let next; try { next = engine.apply(this.state, action); } catch (_) { return false; }
      if (!next) return false;
      const a = this._attempt; a.actions.length = a.cursor; a.states.length = a.cursor + 1;
      a.actions.push(action); a.states.push(next); a.cursor++;
      if (!a.started) { a.started = true; a.startedAt = Date.now(); }
      if (action.type === 'draw' && action.count === 1) a.overrides++;
      this._startClock();
      const outcome = engine.outcome(next); if (outcome === 'won' || outcome === 'lost') this._finish(outcome);
      this.save(); return true;
    }
    undo() { if (!this.canUndo) return false; this._attempt.cursor--; this._attempt.undos++; this.save(); return true; }
    redo() {
      if (!this.canRedo) return false;
      this._attempt.cursor++;
      const outcome = engine.outcome(this.state); if (outcome === 'won' || outcome === 'lost') this._finish(outcome);
      this.save(); return true;
    }
    recordDeadEnd() {
      if (this.result !== 'playing' || this.assisted || typeof engine.analyzeDeadEnd !== 'function') return false;
      let proof; try { proof = engine.analyzeDeadEnd(this.state); } catch (_) { return false; }
      if (proof !== 'blocked') return false;
      this._attempt.actions.length = this.count; this._attempt.states.length = this.count + 1;
      this._attempt.provenBlocked = true; this._finish('lost'); this.save(); return true;
    }
    switchMode(mode) {
      if (!modeOK(mode)) return false;
      if (mode === this._mode) return true;
      this._stopClock(); this._mode = mode;
      if (!this._games[mode]) { this._games[mode] = makeAttempt(mode, 1); this._finishInitial(); }
      this._startClock(); this.save(); return true;
    }
    newDeal(suits = 1, number) {
      if (!suitsOK(this._mode, suits)) return false;
      let a; try { a = makeAttempt(this._mode, suits, number); } catch (_) { return false; }
      this._stopClock();
      if (this._attempt.started && this.result === 'playing') this._log('abandoned');
      this._games[this._mode] = a; this._finishInitial(); this._startClock(); this.save(); return true;
    }
    restart() { return this.newDeal(this.state.suits, this.state.number); }
    pause() { this._stopClock(); this._paused = true; this.save(); }
    resume() { this._paused = false; this._startClock(); }
    save() {
      if (!this.storage || !this.persistent) return false;
      const games = {};
      for (const mode of modes) {
        const a = this._games[mode]; if (!a) continue;
        games[mode] = { id: a.id, mode: a.mode, suits: a.suits, number: a.number, actions: a.actions, cursor: a.cursor, elapsed: mode === this._mode ? this.elapsed : a.elapsed, started: a.started, startedAt: a.startedAt, hints: a.hints, undos: a.undos, overrides: a.overrides, provenBlocked: a.provenBlocked, result: a.result };
      }
      try {
        const snapshot = JSON.stringify({ version: 1, mode: this._mode, games, stats: this._stats, standardStatsMigrated: this._standardStatsMigrated });
        if (typeof this.storage.commit === 'function') this.storage.commit(key, snapshot, this._pending.slice());
        else this.storage.setItem(key, snapshot);
        this._pending.length = 0; return true;
      }
      catch (_) { this.persistent = false; return false; }
    }
  }
  root.GameSession = GameSession;
  if (typeof module !== 'undefined' && module.exports) module.exports = GameSession;
})(globalThis);
