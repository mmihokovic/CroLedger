// Package the isolated build for offline review without a server or a user session.
const { readFileSync, readdirSync, writeFileSync } = require('node:fs');
const { join } = require('node:path');
const assert = require('node:assert/strict');

const root = join(__dirname, '../dist/registry-preview');
const browser = join(root, 'browser');
function bundle(pattern) {
  const files = readdirSync(browser).filter(name => pattern.test(name));
  assert.equal(files.length, 1, 'Expected one self-contained bundle per asset');
  return readFileSync(join(browser, files[0]), 'utf8');
}
const js = bundle(/\.js$/);
const css = bundle(/\.css$/);
assert(!/<\/script/i.test(js) && !/<\/style/i.test(css));
const notices = readFileSync(join(root, '3rdpartylicenses.txt'), 'utf8')
  .replaceAll('&', '&amp;').replaceAll('<', '&lt;');

writeFileSync(join(root, 'CroLedger-UAT-005.html'), `<!doctype html>
<html lang="hr">
<head>
  <meta charset="utf-8">
  <meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'none'; base-uri 'none'; form-action 'none'">
  <title>CroLedger · UAT-005 · Obrtni registar</title>
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <style>${css}</style>
</head>
<body>
  <app-root></app-root>
  <script type="module">${js}</script>
  <template id="licenses">${notices}</template>
</body>
</html>`);
