(function () {
  'use strict';

  const decks = [
    { id: 'royal', name: 'Royal Blue' },
    { id: 'oxblood', name: 'Oxblood' },
    { id: 'emerald', name: 'Emerald' },
    { id: 'nocturne', name: 'Nocturne' }
  ];
  const palettes = {
    royal: ['#153c81', '#eef1e2', '#c7a85a'],
    oxblood: ['#782b35', '#f5e6cd', '#d5ad69'],
    emerald: ['#17594d', '#e8efdd', '#d6bd78'],
    nocturne: ['#202727', '#e6ce91', '#b99a57']
  };
  const shapes = [
    '<path d="M50 9C42 9 36 16 36 24c0 4 2 7 5 9-9-4-19 1-19 11 0 8 6 13 14 13 5 0 8-2 12-6-1 8-4 14-9 19h22c-5-5-8-11-9-19 4 4 7 6 12 6 8 0 14-5 14-13 0-10-10-15-19-11 3-2 5-5 5-9 0-8-6-15-14-15z"/>',
    '<path d="M50 8 77 39 50 70 23 39z"/>',
    '<path d="M50 69C44 62 23 49 23 33c0-13 16-19 27-5 11-14 27-8 27 5 0 16-21 29-27 36z"/>',
    '<path d="M50 8C43 17 20 28 20 43c0 9 7 15 16 15 5 0 9-3 12-7-1 8-4 14-9 19h22c-5-5-8-11-9-19 3 4 7 7 12 7 9 0 16-6 16-15C80 28 57 17 50 8z"/>'
  ];
  function suit(s) {
    return '<svg viewBox="0 0 100 78" xmlns="http://www.w3.org/2000/svg" aria-hidden="true" fill="currentColor">' + shapes[s] + '</svg>';
  }
  function pip(s, x, y, scale, flip) {
    return '<g transform="translate(' + x + ' ' + y + ') rotate(' + (flip ? 180 : 0) + ') scale(' + scale + ') translate(-50 -39)">' + shapes[s] + '</g>';
  }
  function indices(rank, s, color, compact) {
    const label = ({ 1: 'A', 11: 'J', 12: 'Q', 13: 'K' })[rank] || String(rank);
    const one = '<text x="12.5" y="19" text-anchor="middle" font-family="Georgia,Times New Roman,serif" font-weight="bold" font-size="' + (rank === 10 ? 16 : 20) + '">' + label + '</text>' +
      (compact ? pip(s, 31, 12.5, .235, false) : pip(s, 12.5, 29.5, .195, false));
    return '<g fill="' + color + '">' + one + '<g transform="translate(100 140) rotate(180)">' + one + '</g></g>';
  }
  const patterns = {
    2: [[50,43],[50,97]],
    3: [[50,37],[50,70],[50,103]],
    4: [[36,42],[64,42],[36,98],[64,98]],
    5: [[36,42],[64,42],[50,70],[36,98],[64,98]],
    6: [[36,37],[64,37],[36,70],[64,70],[36,103],[64,103]],
    7: [[36,35],[64,35],[50,52],[36,70],[64,70],[36,105],[64,105]],
    8: [[36,35],[64,35],[50,52],[36,70],[64,70],[50,88],[36,105],[64,105]],
    9: [[34,27],[66,27],[34,55],[66,55],[50,70],[34,85],[66,85],[34,113],[66,113]],
    10: [[34,27],[66,27],[50,41],[34,55],[66,55],[34,85],[66,85],[50,99],[34,113],[66,113]]
  };
  function court(rank, s, palette) {
    const queen = rank === 12, king = rank === 13;
    const ink = '#20222a', blue = palette[0], gold = '#ebbd59', red = '#c3292f';
    const hair = queen ? '#c68c32' : king ? '#473529' : '#5d3428';
    const robe = queen ? red : blue, sash = queen ? blue : red;
    const fabric = Array.from({length:6}, (_,i) =>
      '<path d="M' + (23+i*10) + ' 65l3-5 3 5-3 4z" fill="' + gold + '"/>').join('');
    const crown = rank===11 ?
      '<path fill="'+red+'" d="M36 14Q47-1 64 10L61 15Z"/><path fill="'+gold+'" d="M35 13q14-3 28 0l-1 4q-14-3-26 0z"/><path fill="#fff9de" d="M53 10Q63-3 70 3q-3 8-17 7Z"/><path d="M53 11l15-7"/>' :
      '<path fill="'+gold+'" d="M36 16 33 3l8 6 3-6 6 6 6-6 3 6 8-6-3 13Z"/>' +
      '<path d="M36 12h28m-28 2h28"/><circle cx="50" cy="11" r="2.4" fill="'+red+'"/>' +
      '<path fill="'+blue+'" d="m38 8 3 2-2 2zm24 0-3 2 2 2z"/>';
    const face = '<path fill="'+hair+'" d="M37 13q-5 5-4 13t-5 12q5 5 12 1l10-5 11 5q7 4 12-1-6-4-5-13t-5-13z"/>' +
      '<path d="M36 19q-1 15-5 18m9-19q-2 17-5 20m29-19q1 15 5 18m-9-20q2 18 5 21" fill="none" stroke="'+gold+'"/>' +
      '<path fill="#ffe1b8" d="M39 15h22v11l-3 7-8 5-8-5-3-7z"/>' +
      '<path fill="'+hair+'" d="M38 20q10-1 13-6 2 3 11 6l-1-6H38z"/>' +
      '<path d="M41 22q2-2 6-1m6 0q4-1 6 1m-18 2q3-2 6 0m6 0q3-2 6 0m-9-1-2 5 3 .5" fill="none"/>' +
      '<circle cx="44" cy="24" r=".85"/><circle cx="56" cy="24" r=".85"/>' +
      (king ? '<path fill="'+hair+'" d="M39 25q4 6 10 5 6-1 12-5l-2 11-9 7-9-7z"/><path fill="#fbe3b7" d="M46 32q4 1 8 0l-4 3z"/><path fill="'+hair+'" d="M50 30q-4-3-10 2 6 3 10-1 4 4 10 1-6-5-10-2Z"/><path stroke="#e5ab58" d="M44 35l5 5m7-5-5 5"/>' :
        '<path fill="'+red+'" stroke="'+red+'" d="M46 31q4-1 8 0-4 3-8 0Z"/>') +
      (queen?'<g fill="'+gold+'"><circle cx="37" cy="29" r="2"/><circle cx="63" cy="29" r="2"/></g>':'') + crown;
    const half = '<g stroke="'+ink+'" stroke-width=".8" stroke-linejoin="round" stroke-linecap="round">' +
      '<path fill="'+robe+'" d="M20 70V45l15-8 15 5 15-5 15 8v25Z"/>' +
      '<path fill="'+gold+'" d="M20 46l16-9 14 11 14-11 16 9v5l-15-8-15 12-15-12-15 8z"/>' +
      '<path fill="'+sash+'" d="M20 55l12-9 18 14 18-14 12 9v15H20z"/>' +
      '<path fill="#fff4d2" d="M34 35l7-2h18l7 2-5 5-4-1-2 4-5 3-5-3-2-4-4 1z"/>' +
      '<path fill="'+gold+'" d="m20 56 10-7 20 14 20-14 10 7-1 4-9-6-20 14-20-14-9 6z"/>' +
      '<path d="M20 60h60v10H20z" fill="'+robe+'"/>'+fabric+face+
      '<path fill="'+gold+'" d="M44 61l6-7 6 7-6 7z"/><circle fill="'+red+'" cx="50" cy="61" r="2"/>' +
      '<g fill="'+(s===1||s===2?red:ink)+'" stroke="none">'+pip(s,27,24,.16,false)+pip(s,73,24,.16,false)+'</g></g>';
    const frame = '<rect x="21" y="15" width="58" height="110" rx="1" fill="#fff4d2" stroke="'+ink+'" stroke-width="1"/><rect x="22.5" y="16.5" width="55" height="107" fill="none" stroke="#bb913f" stroke-width=".7"/>';
    const portrait = '<svg x="23.5" y="18" width="53" height="52" viewBox="20 0 60 70" preserveAspectRatio="none">'+half+'</svg>';
    return frame+portrait+'<g transform="translate(100 140) rotate(180)">'+portrait+'</g><path d="M23 70h54" stroke="'+ink+'" stroke-width=".8"/>';
  }
  function face(rank, s, deckId, compact = false, bigIndex = false, zoom = 1) {
    const palette = palettes[deckId] || palettes.royal;
    const red = s === 1 || s === 2;
    const color = red ? '#b92f2d' : '#20262a';
    let center = '';
    if (rank >= 11) center = court(rank, s, palette);
    else if (rank === 1 && s === 3) {
      center = '<g fill="' + color + '">' + pip(s, 50, 67, .76, false) + '</g><g fill="none" stroke="' + color + '" stroke-width=".8"><path d="M31 75q-8 13 4 21m34-21q8 13-4 21M35 96q15 8 30 0M32 78q-5 7 1 12m35-12q5 7-1 12"/><path d="M38 97l-3 4m27-4 3 4"/></g><path d="M45 68q5-9 10 0-1 6-5 10-4-4-5-10z" fill="#f8f2e2"/><circle cx="50" cy="69" r="1.3" fill="' + color + '"/>';
    } else if (rank === 1) center = '<g fill="' + color + '">' + pip(s, 50, 70, .72, false) + '</g>';
    else center = '<g fill="' + color + '">' + patterns[rank].map(function (p) { return pip(s, p[0], p[1], rank > 8 ? .295 : .34, p[1] > 70); }).join('') + '</g>';
    let marks = indices(rank, s, color, compact);
    if (bigIndex) {
      const label = ({1:'A',11:'J',12:'Q',13:'K'})[rank] || rank;
      const corner = '<text x="23" y="31" text-anchor="middle" font-family="Arial,sans-serif" font-weight="bold" font-size="' + (rank===10 ? 30 : 35) + '">' + label + '</text>' + pip(s, 61, 19, .45, false);
      marks = '<g fill="' + color + '">' + corner + '</g>';
      center = rank >= 11 ? '<g transform="translate(9 25) scale(.82)">' + center + '</g>' :
        '<g fill="' + color + '">' + pip(s, 50, 86, .95, false) + '</g>';
    }
    if (compact) {
      center = '';
      marks = '<g transform="scale(' + Math.sqrt(zoom) + ' ' + zoom + ')">' + marks + '</g>';
    }
    return '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 140" width="100%" height="100%" preserveAspectRatio="none"><rect width="100" height="140" fill="#fffcf4"/>' + marks + center + '</svg>';
  }
  function back(deckId) {
    const p = palettes[deckId] || palettes.royal;
    const corner = '<path d="M9 30V10h20M12 26V13h13M14 23q1-7 8-8M13 29q10-1 12-11m-9 9q8 0 11-8M16 18q3 0 3 3m-6 9q8 1 12-4"/><circle cx="13" cy="13" r="1.2"/><path d="M22 12q3 1 4 4m-14 6q1 3 4 4"/>';
    let rays = '';
    for (let i = 0; i < 12; i++) rays += '<g transform="rotate(' + (i * 30) + ' 50 70)"><path d="M50 47q-7 8 0 15 7-7 0-15z"/><path d="M50 49v11m-3-7 3 4 3-4"/><circle cx="50" cy="44" r="1"/></g>';
    let edge = '';
    for (let i = 0; i < 8; i++) edge += '<path d="M' + (29 + i * 6) + ' 12l3 3 3-3m-6 116 3-3 3 3"/>';
    const deco = deckId === 'nocturne' ? '<path d="M19 49 31 37 50 30 69 37 81 49M19 91l12 12 19 7 19-7 12-12M24 46l9-6 17-6 17 6 9 6M24 94l9 6 17 6 17-6 9-6"/>' : '<path d="M18 51q8-16 21-15-7 3-7 9 0 5 5 5 4 0 4-4 0-3-3-3m44 8q-8-16-21-15 7 3 7 9 0 5-5 5-4 0-4-4 0-3 3-3M18 89q8 16 21 15-7-3-7-9 0-5 5-5 4 0 4 4 0 3-3 3m44-8q-8 16-21 15 7-3 7-9 0-5-5-5-4 0-4 4 0 3 3 3"/>';
    let texture = '';
    let medallion = '';
    if (!deckId || deckId === 'royal' || !palettes[deckId]) {
      for (let y = 20; y <= 120; y += 5) {
        for (let x = 20; x <= 80; x += 5) {
          if (Math.abs(x - 50) > 27 || Math.abs(y - 70) > 29) texture += '<path d="M' + (x - 1) + ' ' + (y - 1) + 'l2 2m-2 0 2-2"/>';
        }
      }
      medallion = '<circle cx="50" cy="70" r="27"/><circle cx="50" cy="70" r="24"/><circle cx="50" cy="70" r="12"/>' + rays + '<circle cx="50" cy="70" r="7"/><path d="M50 63q7 7 0 14-7-7 0-14zm-7 7q7-7 14 0-7 7-14 0z"/><circle cx="50" cy="70" r="2" fill="' + p[2] + '"/>';
    } else if (deckId === 'oxblood') {
      let sun = '';
      for (let i = 0; i < 24; i++) sun += '<path transform="rotate(' + (i * 15) + ' 50 70)" d="M50 44l-2 12 2-3 2 3z"/>';
      medallion = '<circle cx="50" cy="70" r="28"/><circle cx="50" cy="70" r="25"/>' + sun + '<circle cx="50" cy="70" r="15"/><g fill="' + p[1] + '" stroke="none">' + pip(2, 50, 70, .4, false) + '</g><circle cx="50" cy="70" r="19" stroke-dasharray="1 3"/>';
    } else if (deckId === 'emerald') {
      const sprig = '<path d="M50 97q-18-12-20-35m2 22q-8-1-9-9 8 0 9 9zm-2-8q-8-3-7-10 7 2 7 10zm1-8q-6-5-3-11 6 4 3 11zm3 22q-7 1-10-6 7-2 10 6z"/>';
      medallion = '<circle cx="50" cy="70" r="28"/><circle cx="50" cy="70" r="25" stroke-dasharray="1 2"/>' + sprig + '<g transform="translate(100 0) scale(-1 1)">' + sprig + '</g><g fill="' + p[1] + '" stroke="none">' + pip(0, 50, 67, .53, false) + '</g><path d="M40 91q10 5 20 0"/>';
    } else {
      medallion = '<path d="M50 31 79 70 50 109 21 70zM50 36 75 70 50 104 25 70zM50 43 69 70 50 97 31 70zM50 50 64 70 50 90 36 70z"/><path d="M19 54h5v-5h5v-5h5m47 10h-5v-5h-5v-5h-5M19 86h5v5h5v5h5m47-10h-5v5h-5v5h-5"/><path d="M50 57 59 70 50 83 41 70z" fill="' + p[2] + '"/><path d="M50 61v18m-6-9h12" stroke="' + p[0] + '"/>';
    }
    return '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 140" width="100%" height="100%" preserveAspectRatio="none"><rect width="100" height="140" fill="' + p[1] + '"/><rect x="4" y="4" width="92" height="132" rx="2" fill="' + p[0] + '"/><g fill="none" stroke="#668bc0" stroke-width=".35" opacity=".35">' + texture + '</g><g fill="none" stroke="' + p[1] + '" stroke-width=".65" stroke-linecap="round" stroke-linejoin="round"><rect x="7" y="7" width="86" height="126" rx="1"/><rect x="10" y="10" width="80" height="120"/><rect x="16" y="16" width="68" height="108"/>' + corner + '<g transform="translate(100 0) scale(-1 1)">' + corner + '</g><g transform="translate(100 140) rotate(180)">' + corner + '</g><g transform="translate(0 140) scale(1 -1)">' + corner + '</g>' + edge + deco + medallion + '</g></svg>';
  }
  window.CardArt = { face: face, back: back, suit: suit, decks: decks };
}());
