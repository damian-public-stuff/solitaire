// Assemble the portable game from the same sources used by index.html.
'use strict';
const fs = require('node:fs');
const path = require('node:path');
const read = name => fs.readFileSync(path.join(__dirname, name), 'utf8');
const logo = 'data:image/svg+xml;base64,' + Buffer.from(read('spade.svg')).toString('base64');
const sources = ['node_modules/sql.js/dist/sql-wasm-inline.js', 'engine.js', 'session.js', 'storage.js', 'trends.js', 'cards.js', 'icons.js', 'table.js', 'lobby.js', 'sound.js', 'app.js'];
let html = read('index.html').replaceAll('spade.svg', logo)
  .replace('<head>', '<head>\n  <meta name="application-version" content="' + require('./package.json').version + '">')
  .replace('<link rel="stylesheet" href="table.css">', () => '<style>\n' + read('table.css') + '\n</style>')
  .replace('<link rel="stylesheet" href="lobby.css">', () => '<style>\n' + read('lobby.css') + '\n</style>')
  .replace('</head>', () => '<!--\n' + read('LICENSE') + '\n-->\n' +
    '<!-- sql.js dependency license\n' + read('node_modules/sql.js/LICENSE') + '\n-->\n</head>');
const scripts = sources.map(name => {
  html = html.replace('  <script defer src="' + name + '"></script>', '');
  return '<script>\n' + read(name) + '\n</script>';
});
html = html.replace('</body>', () => scripts.join('\n') + '\n</body>');
fs.writeFileSync(path.join(__dirname, 'Solitaire.html'), html);
fs.mkdirSync(path.join(__dirname, 'docs'), {recursive:true});
fs.writeFileSync(path.join(__dirname, 'docs', 'index.html'), html);
