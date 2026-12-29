const test = require('node:test');
const assert = require('node:assert/strict');
const { mkdtempSync, readFileSync, writeFileSync, rmSync } = require('node:fs');
const { join } = require('node:path');
const { tmpdir } = require('node:os');
const { spawnSync } = require('node:child_process');
const migrate = require('./migrate-env.cjs');

test('only recognised keys change, preserving original database, paths and formatting', () => {
  const data = [
    '# OldApp_MODE=Demo', 'OLDAPP_MODE=Local', 'export OLDAPP_PORT = 18259',
    'OldApp__Mode=Local', 'OldApp__StatePath="D:/OldApp/state"',
    'ConnectionStrings__OldApp="Host=db;Database=OldApp;Password=x=y"',
    'OTHER=OldApp', '',
  ];
  const expected = [...data];
  expected.splice(1, 5, 'CROLEDGER_MODE=Local', 'export CROLEDGER_PORT = 18259',
    'CroLedger__Mode=Local', 'CroLedger__StatePath="D:/OldApp/state"',
    'ConnectionStrings__CroLedger="Host=db;Database=OldApp;Password=x=y"');
  assert.equal(migrate(data.join('\r\n'), 'oldapp'), expected.join('\r\n'));
});

test('reject ambiguous, multiline or interpolated settings without exposing values', () => {
  for (const text of ['OldApp_MODE=Local\nCROLEDGER_MODE=Demo', 'OLDAPP_PORT=1\nOldApp_port=2',
    'OldApp_MODE=$SECRET', "OTHER='first\nOldApp_MODE=SECRET\nlast'", 'OTHER=SECRET']) {
    assert.throws(() => migrate(text, 'OldApp'), e => !e.message.includes('SECRET'));
  }
});

test('CLI never replaces either input or an existing destination', t => {
  const dir = mkdtempSync(join(tmpdir(), 'croledger-env-'));
  t.after(() => rmSync(dir, {recursive:true, force:true}));
  const from = join(dir, 'input');
  const to = join(dir, 'output');
  writeFileSync(from, 'OldApp_MODE=Local');
  const run = file => spawnSync(process.execPath, [require.resolve('./migrate-env.cjs'), 'OldApp', from, file]);
  assert.equal(run(from).status, 1);
  assert.equal(run(to).status, 0);
  assert.equal(readFileSync(to, 'utf8'), 'CROLEDGER_MODE=Local');
  writeFileSync(to, 'preserved');
  assert.equal(run(to).status, 1);
  assert.equal(readFileSync(to, 'utf8'), 'preserved');
  assert.equal(readFileSync(from, 'utf8'), 'OldApp_MODE=Local');
});
