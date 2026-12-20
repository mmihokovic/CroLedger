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
    const setup = await page.request.post('/api/session/setup', {
      headers: { 'X-CroLedger-CSRF': session.csrf },
      data: { password: randomUUID(), setupCode: readFileSync(join(process.env.CroLedger__StatePath, 'setup-code'), 'utf8').trim() }
    });
    assert.equal(setup.status(), 204);
    await page.goto('/imports');
    await page.getByRole('heading', { name: 'Uvoz podataka' }).waitFor();
    assert.equal(await page.locator('a[href="/api/imports/schema"]').count(), 1);
    assert.equal(await page.locator('a[href="/api/imports/example"]').count(), 1);
    assert.equal((await get('receipts/2026/kpr')).entries.length, 0);
  } finally {
    await browser.close();
  }
}

run().catch(error => { console.error(error); process.exitCode = 1; });
