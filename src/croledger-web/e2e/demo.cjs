// Use a clean, disposable demo installation. This test provisions its first administrator.
const { chromium } = require('@playwright/test');
const { readFileSync } = require('node:fs');
const { join } = require('node:path');
const { randomUUID } = require('node:crypto');
const assert = require('node:assert/strict');

async function run() {
  const browser = await chromium.launch({ channel: process.env.CI_BROWSER || undefined });
  try {
    const page = await browser.newPage({ baseURL: 'http://127.0.0.1:18258', viewport: { width: 390, height: 850 } });
    const get = async path => {
      const response = await page.request.get('/api/' + path);
      assert.equal(response.status(), 200);
      return response.json();
    };
    const session = await get('session');
    assert(session.isDemo && session.form === 'obrt' && session.setupRequired);
    await page.goto('/');
    await page.locator('[name=setupCode]').fill(readFileSync(join(process.env.CroLedger__StatePath, 'setup-code'), 'utf8').trim());
    const password = page.locator('[name=password]');
    const submit = page.locator('form button[type=submit]');
    const secret = randomUUID();
    await password.fill(secret.slice(0, 13));
    assert.match(await page.locator('#password-progress').innerText(), /· 1$/);
    assert(await submit.isDisabled());
    await password.fill(secret.slice(0, 14));
    assert(await submit.isEnabled());
    await password.fill(secret);
    await submit.click();
    await page.locator('.sign-out').waitFor();
    // Capture only writes from this synthetic page and leave the system clipboard untouched.
    await page.addInitScript(() => Object.defineProperty(navigator, 'clipboard', {
      value: { writeText: async text => { window.demoCopy = text; } }
    }));
    await page.goto('/imports');
    await page.getByRole('heading', { name: 'Uvoz podataka' }).waitFor();
    assert.equal(await page.locator('a[href="/api/imports/schema"]').count(), 1);
    assert.equal(await page.locator('a[href="/api/imports/example"]').count(), 1);
    const button = name => page.getByRole('button', { name, exact: true });
    const guide = page.locator('.guide');
    await guide.locator('summary').click();
    await button('Kopiraj upute').click();
    await page.getByText('Upute su kopirane.').waitFor();
    assert.equal(await page.evaluate(() => window.demoCopy), await guide.locator('textarea').inputValue());
    assert.match(await guide.locator('textarea').inputValue(), /uncertainFields/);
    await page.evaluate(() => localStorage.setItem('croledger-language', 'en'));
    await page.reload();
    await guide.locator('summary').click();
    await page.evaluate(() => { navigator.clipboard.writeText = async () => { throw Error('Denied'); }; });
    await button('Copy instructions').click();
    await page.getByText('Select the instructions and copy them manually.').waitFor();
    assert.match(await guide.locator('textarea').inputValue(), /sourceLocation/);
    assert(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth));

    // Exercise hand-reviewed CLIF outputs from the three layouts in docs/requirements/clif.md.
    // No original invoices or external AI service are needed in CI.
    const book = () => Promise.all([get('invoices?page=1'), get('receipts/2026/kpr'), get('imports/invoices?page=1')]);
    const before = await book();
    const sample = await get('imports/example');
    delete sample.transactions;
    const preview = async (sourceFile, sourceLocation, changes = {}) => {
      const row = { ...sample.invoices[0], sourceFile, sourceLocation, ...changes };
      const data = JSON.stringify({ ...sample, invoices: [row] });
      await page.locator('input[type=file]').setInputFiles({
        name: sourceFile + '.json', mimeType: 'application/json', buffer: Buffer.from(data)
      });
      const response = page.waitForResponse(r => r.url().endsWith('/api/imports/preview'));
      await button('Preview file').click();
      const report = await (await response).json();
      await page.getByText('SHA-256 · ' + report.digest, { exact: true }).first().waitFor();
      return report;
    };
    for (const [changes, code] of [[{ total: '4000.01' }, 'clifMath'], [{ uncertainFields: ['issueDate'] }, 'clifUncertain']]) {
      const invalid = await preview('list.xlsx', 'Sales!A2:J2', changes);
      assert(invalid.errors.some(e => e.code === code));
      assert.equal(await button('Save proposals').count(), 0);
    }
    const discounted = await preview('list.xlsx','Sales!A2:J2', {
      lines:[{...sample.invoices[0].lines[0],discountPercent:'10',lineTotal:'3600'}],
      discountAmount:'100', total:'3500'
    });
    assert.equal(discounted.added,1);
    assert.deepEqual(discounted.errors,[]);
    const first = await preview('list.xlsx', 'Sales!A2:J2');
    assert.equal(first.added, 1);
    await page.getByLabel('I reviewed the sources and want to save the new proposals.').check();
    await button('Save proposals').click();
    await page.getByText(/Proposals saved/).waitFor();
    for (const source of [['form.xlsx', 'Invoice!A1:F22'], ['invoice.pdf', 'Page 1, row 8']]) {
      const repeat = await preview(...source);
      assert.equal(repeat.added, 0);
      assert.equal(repeat.duplicates, 1);
      await page.getByText(/All rows already exist/).waitFor();
    }
    assert.deepEqual(await book(), before);
    await require('./revolut.cjs')(page, get);
    await require('./first-invoice.cjs')(page, get);
    await require('./registry.cjs')(page, get);
    await require('./customer-import.cjs')(page, get);
    console.log('Verified both languages, clipboard fallback, invalid rows, three layouts and unchanged registers.');
  } finally {
    await browser.close();
  }
}

run().catch(error => { console.error(error); process.exitCode = 1; });
