(function (root) {
  'use strict';
  function validModeVariant(mode, variant) {
    switch (mode) {
      case 'klondike': switch (variant) { case 'all': case 'standard': case 'override': return true; default: return false; }
      case 'freecell': return variant === 'all';
      case 'spider': switch (variant) { case 'all': case '1': case '2': case '4': return true; default: return false; }
      default: return false;
    }
  }
  function validDays(days) { switch (days) { case 0: case 7: case 30: return true; default: return false; } }
  function nonnegative(n) { return Number.isSafeInteger(n) && n >= 0; }
  function validEvent(e, now) {
    if (!e || typeof e !== 'object' || Array.isArray(e) || typeof e.id !== 'string' || !/^[A-Za-z0-9_-]{1,128}$/.test(e.id) || typeof e.number !== 'string' || !/^[1-9][0-9]{0,199}$/.test(e.number) || typeof e.crc !== 'string' || !/^[0-9A-F]{8}$/.test(e.crc)) return false;
    if (!validModeVariant(e.mode, 'all')) return false;
    switch (e.mode) {
      case 'spider': switch (e.suits) { case 1: case 2: case 4: break; default: return false; } break;
      case 'klondike': case 'freecell': if (e.suits !== 1) return false; break;
      default: return false;
    }
    switch (e.result) { case 'won': case 'lost': case 'abandoned': break; default: return false; }
    return nonnegative(e.endedAt) && e.endedAt <= now && nonnegative(e.startedAt) && e.startedAt <= e.endedAt && nonnegative(e.ms) && nonnegative(e.moves) && nonnegative(e.hints) && nonnegative(e.undos) && nonnegative(e.overrides) && Number.isFinite(new Date(e.endedAt).getTime());
  }
  function dateKey(date) {
    return String(date.getFullYear()).padStart(4, '0') + '-' + String(date.getMonth() + 1).padStart(2, '0') + '-' + String(date.getDate()).padStart(2, '0');
  }
  function summarize(events, mode, variant = 'all', days = 0, now = Date.now()) {
    const out = { rows: [], wins: 0, losses: 0, abandoned: 0, fastWin: null, fastLoss: null, avgWinMs: null, avgMoves: null, hints: 0, undos: 0, overrides: 0, winStreak: 0, lossStreak: 0, bestWinStreak: 0, bestLossStreak: 0, daily: [] };
    if (!validModeVariant(mode, variant) || !validDays(days) || !nonnegative(now) || !Number.isFinite(new Date(now).getTime()) || !Array.isArray(events)) return out;
    const today = new Date(now);
    const start = new Date(today.getFullYear(), today.getMonth(), today.getDate() - (days ? days - 1 : 0));
    const dailyByDate = new Map();
    for (let i = 0; i < days; i++) {
      const date = new Date(today.getFullYear(), today.getMonth(), today.getDate() - (days - 1 - i));
      const row = { date: dateKey(date), wins: 0, losses: 0 }; out.daily.push(row); dailyByDate.set(row.date, row);
    }
    const byId = new Map();
    const conflicts = new Set();
    const fields = ['id', 'mode', 'suits', 'number', 'crc', 'result', 'endedAt', 'startedAt', 'ms', 'moves', 'hints', 'undos', 'overrides'];
    for (const event of events) {
      if (!event || typeof event !== 'object' || typeof event.id !== 'string') continue;
      const signature = JSON.stringify(fields.map(field => event[field]));
      if (byId.has(event.id)) { if (byId.get(event.id).signature !== signature) conflicts.add(event.id); }
      else byId.set(event.id, { event, signature });
    }
    let winMs = 0, moveSum = 0, completed = 0, winRun = 0, lossRun = 0;
    for (const { event: e } of byId.values()) {
      if (conflicts.has(e.id) || !validEvent(e, now) || e.mode !== mode || (days && e.endedAt < start.getTime())) continue;
      if (mode === 'klondike' && ((variant === 'standard' && e.overrides !== 0) || (variant === 'override' && e.overrides === 0))) continue;
      if (mode === 'spider' && variant !== 'all' && String(e.suits) !== variant) continue;
      out.rows.push(e);
      if (e.result === 'abandoned') { out.abandoned++; winRun = 0; lossRun = 0; continue; }
      completed++; moveSum += e.moves; out.hints += e.hints; out.undos += e.undos; out.overrides += e.overrides;
      const daily = dailyByDate.get(dateKey(new Date(e.endedAt)));
      if (e.result === 'won') {
        out.wins++; winMs += e.ms; winRun++; lossRun = 0;
        out.bestWinStreak = Math.max(out.bestWinStreak, winRun);
        if (!out.fastWin || e.ms < out.fastWin.ms) out.fastWin = e;
        if (daily) daily.wins++;
      } else {
        out.losses++; lossRun++; winRun = 0;
        out.bestLossStreak = Math.max(out.bestLossStreak, lossRun);
        if (!out.fastLoss || e.ms < out.fastLoss.ms) out.fastLoss = e;
        if (daily) daily.losses++;
      }
    }
    out.winStreak = winRun; out.lossStreak = lossRun;
    out.avgWinMs = out.wins ? winMs / out.wins : null;
    out.avgMoves = completed ? moveSum / completed : null;
    out.rows.reverse();
    return out;
  }
  const api = { summarize };
  root.Trends = api;
  if (typeof module !== 'undefined' && module.exports) module.exports = api;
})(globalThis);
