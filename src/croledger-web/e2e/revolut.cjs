const assert = require('node:assert/strict');

// Build an A4 statement from synthetic text only. Positions are in PDF points.
async function statementPdf(page, day) {
  const sheet = await page.context().browser().newPage();
  try {
    const rows = [
      ['Početni saldo', '0.00'], ['Prihodi', '100.00'], ['Izdatci', '0.00'], ['Završni saldo', '100.00']
    ];
    const cell = (x, y, text) => '<span style="left:' + x + 'pt;top:' + y + 'pt">' + text + '</span>';
    await sheet.setContent('<style>span{position:absolute;font:8pt Arial;white-space:nowrap}</style>' +
      rows.map(([label, amount], i) => cell(46, 120 + 20*i, label) + cell(205, 120 + 20*i, '£' + amount)).join('') +
      cell(46, 210, 'Datum: (UTC)') + cell(340, 210, 'Izdatci') + cell(430, 210, 'Prihodi') + cell(525, 210, 'Saldo') +
      cell(48, 240, day + ' pro 2025') + cell(115, 240, 'MOA') + cell(175, 240, 'Synthetic') +
      cell(435, 240, '£100.00') + cell(520, 240, '£100.00'));
    return await sheet.pdf({ format: 'A4' });
  } finally {
    await sheet.close();
  }
}

module.exports = async function verifyRevolut(page, get) {
  const root = 'receipts/revolut/';
  const state = () => Promise.all(['2025', '2026', 'archive?page=1'].map(path => get(root + path)));
  const books = () => Promise.all([get('receipts/2025/kpr'), get('receipts/2026/kpr')]);
  const before = await books();
  await page.goto('/receipts/revolut');
  const button = name => page.getByRole('button', { name, exact: true }).first();
  async function preview(buffer, pdf = false, status = 200) {
    await page.locator('input[type=file]').setInputFiles({
      name: pdf ? 'demo.pdf' : 'demo.csv', mimeType: pdf ? 'application/pdf' : 'text/csv', buffer
    });
    const response = page.waitForResponse(r => r.url().endsWith('/api/' + root + 'preview'));
    await button('Preview statement').click();
    const result = await response;
    const body = await result.json();
    assert.equal(result.status(), status, JSON.stringify(body).slice(0, 100));
    if (status === 200) await page.getByLabel(/I checked the account/).waitFor();
    else await page.getByRole('alert').first().waitFor();
    return body;
  }
  async function confirm() {
    await page.getByLabel(/I checked the account/).check();
    await button('Import statement').click();
    await page.locator('h3').filter({ hasText: /Archived statement/ }).waitFor();
    await button('Preview statement').waitFor();
  }
  const header = '"Extra; column",Completed Date (UTC),Transaction ID,Type,Currency,Amount,Fee,Description';
  const csv = (...rows) => Buffer.from(['\uFEFF' + header, ...rows].join('\r\n'));
  const a = ',2025-12-30,A,TRANSFER,GBP,100,0,"Test, ""one"""';
  const b = ',2025-12-31T23:00:00Z,B,TRANSFER,GBP,100,0,';
  const c = b.replace(',B,', ',C,');
  const file = csv(a, b, c);
  assert.equal((await preview(await statementPdf(page, 30), true)).added, 1);
  await confirm();
  const first = await preview(file);
  assert.equal(first.linked, 3);
  assert.equal(first.rows[0].status, 'overlap');
  await page.getByText(/Possible overlap\s*1/).first().waitFor();
  await confirm();
  const saved = await state();
  assert.deepEqual(saved[1].map(t => t.transactionId).sort(), ['B', 'C']);
  assert(saved[1].every(t => t.receivedOn === '2026-01-01'));
  const repeat = await preview(file);
  assert.deepEqual([repeat.added, repeat.linked, repeat.duplicates], [0, 0, 3]);
  await confirm();
  assert.deepEqual(await state(), saved);
  await preview(csv(a.replace(',A,', ',D,'), b.replace('100', '101')), false, 409);
  await page.getByText(/A transaction ID already exists/).waitFor();
  assert.equal(await button('Import statement').count(), 0);
  assert.deepEqual(await state(), saved);
  const last = await preview(await statementPdf(page, 31), true);
  assert.equal(last.rows[0].status, 'overlap');
  await confirm();
  assert.deepEqual((await state()).slice(0, 2), saved.slice(0, 2));
  assert.deepEqual(await books(), before);
  await preview(csv(',2026-01-02,SELF,TOPUP,GBP,80,0,Own funds'));
  await confirm();
  const select = page.getByRole('combobox', {name:'Statement entry'});
  await select.selectOption(await select.locator('option').filter({hasText:'SELF'}).getAttribute('value'));
  await page.locator('[name=kind]').selectOption('own');
  await page.locator('[name=proof]').fill('Synthetic transfer from own account');
  await page.locator('[name=verified]').check();
  await button('Save classification').click();
  await select.locator('option').filter({hasText:/SELF.*Own transfer/}).waitFor({state:'attached'});
  assert.deepEqual(await books(), before);
  await page.locator('[name=account]').fill('TESTGBP');
  await page.locator('[name=from]').fill('2025-01-01');
  await page.locator('[name=to]').fill('2025-01-31');
  await page.locator('input[type=file]').setInputFiles({
    name: 'test.mt940', mimeType: 'text/plain',
    buffer: Buffer.from(':20:TEST\n:25:TESTGBP\n:28C:1/1\n:60F:C250101GBP5000,00\n:61:250103C100,00NTRFTEST//A\n:62F:C250131GBP5100,00')
  });
  await button('Preview statement').click();
  await confirm();
  await button('Check balances').click();
  await page.getByText('Balances agree for the listed periods.').waitFor();
  assert.deepEqual(await books(), before);
  console.log('Verified both PDF/CSV orders, duplicates, conflict, Zagreb year boundary and unchanged KPR.');
};
