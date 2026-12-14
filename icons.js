'use strict';
const icons = {
  klondike: '<rect x="9.5" y="5.5" width="11" height="15" rx="2" transform="rotate(12 15 13)"/><path d="M7 18l-2 .3a1.5 1.5 0 0 1-1.6-1.4L1.8 5.7a1.6 1.6 0 0 1 1.4-1.9l8-1a1.5 1.5 0 0 1 1.7 1.3M15.6 10l1.4 3.3-2.6 2.3-1.3-3.2z"/>',
  freecell: '<rect x="2" y="3" width="8.3" height="8.3" rx="1.5"/><rect x="13.7" y="3" width="8.3" height="8.3" rx="1.5"/><path d="M2 15h8.3M2 19h8.3m3.4-4H22m-8.3 4H22"/>',
  spider: '<ellipse cx="12" cy="14.5" rx="3.7" ry="5.2" fill="currentColor"/><circle cx="12" cy="7.5" r="2.3" fill="currentColor"/><path d="M9 10 5 6V2m10 8 4-4V2M9 12 3.5 9 1.8 6M15 12l5.5-3 1.7-3M9 14l-5 1-2 4m13-5 5 1 2 4M9 16l-3 2-1 4m10-6 3 2 1 4"/>',
  decks: '<g transform="rotate(-20 8 13)"><rect x="3" y="5" width="11" height="15" rx="2"/></g><path d="M12 4.5 13 3a2 2 0 0 1 2.2-.5L21 5a2 2 0 0 1 1 2.5l-4.4 12a2 2 0 0 1-2.5 1.2l-1.5-.6M8 10.5l2.7 2-1.1 3-2.7-2z"/>',
  trophy: '<path d="M6.5 3h11v5.5q0 6.6-5.5 7-5.5-.4-5.5-7zM6 5H2.5q0 7 5.2 7.2M18 5h3.5q0 7-5.2 7.2M12 16v3.5M8 21h8"/>',
  help: '<circle cx="12" cy="12" r="9.2"/><path d="M9.4 9a2.7 2.7 0 0 1 5.4.4c0 2-2.8 2.1-2.8 4.2M12 17h.01" stroke-width="2"/>',
  clock: '<circle cx="12" cy="12" r="9"/><path d="M12 6.8V12l3.7 2.2"/>',
  moves: '<path d="M3 7h17l-4-4m5 14H4l4 4"/>',
  undo: '<path d="m9 4-6 6 6 6M4 10h10a6 6 0 0 1 6 6v3"/>',
  redo: '<path d="m15 4 6 6-6 6m5-6H10a6 6 0 0 0-6 6v3"/>',
  hint: '<path d="M9 16c0-3-3.7-3.7-3.7-8a6.7 6.7 0 0 1 13.4 0c0 4.3-3.7 5-3.7 8zM9.5 19h5M11 22h2M12 15V9"/>',
  shuffle: '<path d="M3 6h2.5c6 0 7 12 13 12H21m-3.5-3.5L21 18l-3.5 3.5M3 18h2.5c2.2 0 3.8-1.7 5.2-4M13.4 9.7c1.5-2.2 3-3.7 5.1-3.7H21m-3.5-3.5L21 6l-3.5 3.5"/>',
  expand: '<path d="M8 4H4v4m12-4h4v4M4 16v4h4m8 0h4v-4"/>',
  shrink: '<path d="M4 8h4V4m8 0v4h4M8 20v-4H4m16 0h-4v4"/>',
  sound: '<path d="M3 9v6h4l5 4V5L7 9zM16 8.5a5 5 0 0 1 0 7M19 5.5a9 9 0 0 1 0 13"/>',
  muted: '<path d="M3 9v6h4l5 4V5L7 9zM16 10l5 5m-5 0 5-5"/>',
  close: '<path d="m6 6 12 12M18 6 6 18"/>',
  reset: '<path d="M3.5 10a8.5 8.5 0 1 1 1 7M3 4v6h6"/>',
  one: '<rect x="5" y="2.5" width="14" height="19" rx="2.5"/><path d="m12 8 2.5 4-2.5 4-2.5-4z" fill="currentColor" stroke="none"/>',
  three: '<path d="M2 15V5a2 2 0 0 1 2-2h7M6 18V8a2 2 0 0 1 2-2h7"/><rect x="10" y="9" width="11" height="13" rx="1.5"/>',
  check: '<path d="m4 12 5 5L20 6"/>',
  copy: '<rect x="8" y="8" width="12" height="13" rx="2"/><path d="M4 16H3V5a2 2 0 0 1 2-2h10v1"/>',
  play: '<path d="m7 4 12 8-12 8z" fill="currentColor"/>',
  info: '<circle cx="12" cy="12" r="9.3"/><path d="M12 11v5m0-9v.1"/>',
  arrow: '<path d="m9 5 7 7-7 7"/>'
};
function icon(name) {
  return '<svg class="icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">' + icons[name] + '</svg>';
}
document.querySelectorAll('[data-icon]').forEach(el => { el.innerHTML = icon(el.dataset.icon); });
