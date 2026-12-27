// Run after npm run build. All requests are intercepted, including the first sign-in session.
const { chromium, expect } = require('@playwright/test');
const { join } = require('node:path');
const assert = require('node:assert/strict');

async function run() {
  const browser = await chromium.launch({channel: process.env.CI_BROWSER || undefined});
  try {
    const page = await browser.newPage({viewport: {width: 390, height: 844}});
    page.setDefaultTimeout(5000);
    const session = {signedIn: true, isAdmin: true, form: 'obrt', today: '2026-03-01', isDemo: false};
    const history = [];
    let taxpayer = null;
    let complete = false;
    let continued = false;
    const writes = [];
    await page.route('**/*', route => {
      const request = route.request();
      const url = new URL(request.url());
      if (url.origin !== 'https://test.invalid') return route.abort();
      const path = url.pathname;
      if (!path.startsWith('/api/')) {
        const file = request.resourceType() === 'document' ? 'index.html' : path;
        return route.fulfill({path: join(__dirname, '../dist/croledger-web/browser', file)});
      }
      if (path === '/api/tax/calendar/2026') return route.fulfill({ json:{
        year:2026, hasPosdWorkflow:true, confirmedDeadlines:[], entries:[{
          kind:'advance', period:1, dueOn:'2026-03-31', dateBasis:'confirmed', evidence:'Q1 TEST',
          assessedEur:'50.85', paidEur:complete?'50.85':'20.85', outstandingEur:complete?'0':'30',
          creditRemainingEur:null, status:complete?'settled':'open'
        }] } });
      if (path === '/api/receipts/revolut/coverage') {
        assert.equal(request.method(),'GET');
        return route.fulfill({ json:{account:'MAIN',currency:'GBP',windows:[
          {from:'2026-03-01',to:'2026-03-14'}, {from:complete?'2026-03-15':'2026-03-16',to:'2026-03-31'}
        ]} });
      }
      if (path === '/api/registry/preview') {
        assert.equal(request.method(), 'POST');
        assert.equal(url.search, '');
        if (session.form === 'jdoo') {
          assert.deepEqual(request.postDataJSON(), {oib:'00000000010',register:'court',excluding:null});
          return route.fulfill({ json:{ duplicate:false, entries:[{ name:'Supplier Test', number:'001234567', street:'Test 1',
            postal:'10000', place:'Zagreb', status:'1', activity:'62.10', started:'2026-01-01' }] } });
        }
        assert.equal(request.postDataJSON().register, 'trade');
        return route.fulfill({ json:{ duplicate:false, entries:[{ name:'Test obrt', number:'12345678', street:'Test 1',
          postal:'10000', place:'Zagreb', status:'U radu', activity:'62.10', started:'01.01.2026.' }] } });
      }
      if (request.method() !== 'GET') writes.push(path);
      if (path === '/api/session') return route.fulfill({json: session});
      if (path === '/api/company/books') return route.fulfill({json:{openedOn:'2026-01-01',accounts:[]}});
      if (path === '/api/company/items') return route.fulfill({json:[]});
      if (path === '/api/dashboard') return route.fulfill({json: {balances: [], recentPayments: []}});
      if (path === '/api/taxpayer/continue-series') {
        assert.deepEqual(request.postDataJSON(), {year: 2026, series: 'INV', previous: '23-1-1', expectedNext: '24-1-1', confirmed: true});
        continued = true;
        return route.fulfill({json: {year: 2026, series: 'INV', previous: '23-1-1', next: '24-1-1'}});
      }
      if (path === '/api/taxpayer/number-preview') {
        if (continued) return route.fulfill({json: {year: 2026, series: 'INV', previous: '23-1-1', next: '24-1-1'}});
        const first = url.searchParams.get('firstNumber');
        return route.fulfill({json: {year: 2026, series: 'INV', next: '2026-INV-' + first.padStart(6, '0')}});
      }
      if (path === '/api/taxpayer') {
        if (request.method() === 'PUT') taxpayer = request.postDataJSON();
        return route.fulfill({contentType: 'application/json', body: JSON.stringify(taxpayer)});
      }
      if (path === '/api/tax/profile') {
        if (request.method() === 'POST') history.push({...request.postDataJSON(), version: 1, savedAt: session.today});
        return route.fulfill({json: history});
      }
      return route.fulfill({status: 404, json: {code: 'missing'}});
    });
    const dashboard = 'https://test.invalid/dashboard';
    const guide = page.locator('[aria-labelledby=setup-title]');
    const field = name => page.locator('[name=' + name + ']');
    const fill = async values => {
      for (const [name, value] of Object.entries(values)) await field(name).fill(value);
    };
    await page.goto(dashboard);
    await guide.getByText(/1\/2/).click();
    await expect(page.getByText('2026-INV-000001')).toBeVisible();
    await field('firstNumber').fill('24');
    await expect(page.getByText('2026-INV-000024')).toBeVisible();
    await fill({name: 'Test', address: 'Test', email: 'test@example.invalid', oib: '00000000000'});
    await field('oib').fill('00000000010');
    const registry = page.locator('app-registry-lookup');
    await registry.locator('summary').click();
    await expect(registry.locator('select')).toHaveCount(0);
    await registry.locator('textarea').fill('Synthetic fixture');
    await registry.getByText('Dohvati podatke').click();
    await expect(registry.getByText(/MBO 12345678/)).toBeVisible();
    await expect(field('name')).toHaveValue('Test');
    await registry.getByText('Primijeni na obrazac').click();
    await expect(field('name')).toHaveValue('Test obrt');
    await expect(field('address')).toHaveValue('Test 1, 10000 Zagreb');
    await expect(field('vat')).toHaveValue('unknown');
    assert.equal(taxpayer,null);
    await field('vat').selectOption('outsideRegister');
    await page.locator('form button[type=submit]').first().click();
    await field('previous').fill('23-1-1');
    await expect(page.getByText('23-1-1 → 24-1-1')).toBeVisible();
    const apply = page.getByRole('button', {name: 'Nastavi bez uvoza'});
    await expect(apply).toBeDisabled();
    await field('confirmSequence').check();
    await apply.click();
    await expect(field('previous')).toHaveCount(0);
    await page.reload();
    await expect(page.getByText('23-1-1 → 24-1-1')).toBeVisible();
    await page.goto(dashboard);
    await guide.getByText(/2\/2/).click();

    await expect(page.locator('h2').first()).toContainText('Porezni profil');
    await field('insurance').selectOption('mainActivity');
    await fill({activities: 'Software', units: 'Test', residence: 'Test', evidence: 'Synthetic'});
    const save = page.locator('form button[type=submit]');
    await expect(save).toBeDisabled();
    await field('reviewed').check();
    await save.click();
    await page.locator('form a[href="/dashboard"]').click();
    await page.waitForLoadState('networkidle');
    await expect(guide).toHaveCount(0);
    assert.deepEqual(writes, ['/api/taxpayer', '/api/taxpayer/continue-series', '/api/tax/profile']);
    await page.getByText('Mjesečna provjera',{exact:true}).first().click();
    const check = page.getByText('Provjeri razdoblje izvoda');
    await check.click();
    await expect(page.getByText(/Razdoblje izvoda nepotpuno/)).toBeVisible();
    const row=page.locator('tr').filter({hasText:'Q1 TEST'});
    await expect(row).toContainText('20,85');
    await expect(row).toContainText('30,00');
    complete=true;
    await page.reload();
    await check.click();
    await expect(page.getByText(/Datumi pokriveni/)).toBeVisible();
    await expect(row).toContainText('0,00');
    await expect(row).not.toContainText('20,85');
    assert.equal(writes.length,3);
    taxpayer = null;
    for (const mode of [{isDemo: true}, {isDemo: false, isAdmin: false}, {isAdmin: true, form: 'jdoo'}]) {
      Object.assign(session, mode);
      await page.goto(dashboard, {waitUntil: 'networkidle'});
      await expect(page.locator('a[href="/invoices/new"]').first()).toBeVisible();
      await expect(guide).toHaveCount(0);
    }
    await page.goto('https://test.invalid/company/items');
    await page.getByRole('button',{name:'Evidentiraj ulazni račun'}).click();
    await fill({partner:'Manual',partnerOib:'00000000010'});
    await registry.locator('summary').click();
    await registry.locator('select').selectOption('court');
    await registry.getByText('Dohvati podatke').click();
    await expect(registry.getByText(/MBS 001234567/)).toBeVisible();
    await expect(field('partner')).toHaveValue('Manual');
    await registry.getByText('Primijeni na obrazac').click();
    await expect(field('partner')).toHaveValue('Supplier Test');
    assert.equal(writes.length,3);
  } finally { await browser.close(); }
}

run().catch(error => { console.error(error); process.exitCode = 1; });
