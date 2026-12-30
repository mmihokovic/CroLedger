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
    let searches = 0, pending;
    const one = {name:'Auto',number:'12345678',street:'Street',postal:'10000',place:'Zagreb',status:'Active',activity:'62.10',started:'2026'};
    const two = {...one,name:'Other',number:'12345679'};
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
        ],pending:1,unlinked:2,disputed:1,check:{issues:[]}} });
      }
      if(path==='/api/imports/history')return route.fulfill({json:[{id:'sample',savedAt:'2026-03-16',added:2,duplicates:1}]});
      if (path === '/api/registry/owner' && request.postDataJSON().text) {
        assert.deepEqual(request.postDataJSON(), {oib:'00000000010',text:'Synthetic fixture'});
        return route.fulfill({ json:{entries:[{name:'Test obrt',number:'12345678',street:'Test 1',
          postal:'10000',place:'Zagreb',status:'',activity:'62.10',started:'01.01.2026.',certificate:true}]} });
      }
      if (path === '/api/registry/owner') {
        assert.equal(request.method(),'POST');
        assert.equal(url.search,'');
        searches++;
        if (searches === 1) { pending = route; return; }
        if (searches === 2) return route.fulfill({json:{entries:[]}});
        if (searches === 3) return route.fulfill({status:503,json:{code:'ownerUnavailable'}});
        return route.fulfill({json:{entries:searches === 5 ? [one,two] : [one]}});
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
      if (path === '/api/payment-accounts') return route.fulfill({json:[]});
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
    const step = key => page.locator('app-setup-sections').first().locator('[data-step='+key+']');
    await step('billing').focus();
    await page.keyboard.press('Enter');
    await expect(page.getByText('2026-INV-000001',{exact:true})).toBeVisible();
    const help=page.locator('[data-help=firstNumber]');
    await help.locator('summary').focus();
    await page.keyboard.press('Enter');
    await expect(help.locator('p')).toContainText('Pregled ništa ne rezervira');
    await field('firstNumber').fill('24');
    await expect(page.getByText('2026-INV-000024',{exact:true})).toBeVisible();
    await step('business').click();
    const owner = page.getByLabel('OIB vlasnika obrta');
    await expect(page.getByText(/Izravni dohvat iz Obrtnog registra je isključen/)).toBeVisible();
    await owner.fill('00000000011');
    await expect(page.getByText(/zadnju kontrolnu/)).toBeVisible();
    await page.waitForTimeout(500);
    assert.equal(searches,0);
    await owner.fill('00000000010');
    await expect.poll(() => searches).toBe(1);
    await owner.fill('11000000004');
    await expect(page.getByText(/U lokalnim dokumentima/)).toBeVisible();
    await pending.fulfill({json:{entries:[one]}});
    await page.waitForTimeout(150);
    await expect(field('name')).toHaveValue('');
    const retry = page.getByText('Pokušaj ponovno',{exact:true});
    await retry.click();
    await expect(page.getByText(/Lokalni dokumenti nisu/)).toBeVisible();
    await retry.click();
    await expect(field('name')).toHaveValue('Auto');
    await expect(field('address')).toHaveValue('Street, 10000 Zagreb');
    await owner.fill('00000000010');
    await expect(field('name')).toHaveValue('');
    await page.getByRole('button',{name:/MBO 12345679/}).click();
    await expect(field('name')).toHaveValue('Other');
    await field('name').fill('Edited');
    await owner.fill('000');
    await expect(field('address')).toHaveValue('');
    await expect(field('name')).toHaveValue('Edited');
    assert.equal(searches,5);
    await fill({name: 'Test', address: 'Test', email: 'test@example.invalid', oib: '00000000000'});
    await field('oib').fill('00000000010');
    const registry = page.locator('app-registry-lookup');
    await registry.locator('summary').click();
    await expect(registry.locator('select')).toHaveCount(0);
    await expect(registry.locator('a[href="/registry-preview"]')).toHaveAttribute('target','_blank');
    await registry.locator('textarea').fill('Synthetic fixture');
    await registry.getByText('Dohvati podatke').click();
    await expect(registry.getByText(/Obrtnica · MBO 12345678/)).toBeVisible();
    await expect(field('name')).toHaveValue('Test');
    await registry.getByText('Primijeni na obrazac').click();
    await expect(field('name')).toHaveValue('Test obrt');
    await expect(field('address')).toHaveValue('Test 1, 10000 Zagreb');
    await expect(field('vat')).toHaveValue('unknown');
    assert.equal(taxpayer,null);
    await field('vat').selectOption('outsideRegister');
    await step('billing').click();
    await expect(field('firstNumber')).toHaveValue('24');
    await step('business').click();
    await expect(field('name')).toHaveValue('Test obrt');
    // Resume a pre-existing, saved business with no tax revision. Full manual creation runs against PostgreSQL.
    taxpayer={name:'Test obrt',oib:'00000000010',form:'obrt',address:'Test 1',email:'test@example.invalid',
      vatStatus:'outsideRegister',currency:'GBP',language:'en',paymentTermsDays:30,series:'INV',firstNumber:24};
    await page.reload();
    await step('billing').click();
    await step('history').click();
    const choose = choice => page.locator('[data-plan='+choice+']').click();
    await choose('new');
    await expect(page.locator('app-prior-activity a[href="/invoices/new"]')).toBeVisible();
    await choose('later');
    await expect(page.getByText('Povijest ostaje neprovjerena.',{exact:false})).toBeVisible();
    await choose('numbers');
    await page.locator('app-prior-activity button[mat-stroked-button]').click();
    assert.deepEqual(writes,[]);
    await field('previous').fill('23-1-1');
    await expect(page.getByText('23-1-1 → 24-1-1')).toBeVisible();
    const apply = page.getByRole('button', {name: 'Nastavi bez uvoza'});
    await expect(apply).toBeDisabled();
    await field('confirmSequence').check();
    await apply.click();
    await expect(field('previous')).toHaveCount(0);
    await page.reload();
    await step("billing").click();
    await expect(page.getByText('23-1-1 → 24-1-1')).toBeVisible();
    await page.goto(dashboard);
    await guide.getByText(/2\/2/).click();

    await expect(page.locator('h2').first()).toContainText('Porezni profil');
    await field('insurance').selectOption('mainActivity');
    await page.locator('details:has([name=evidence]) > summary').click();
    await fill({activities: 'Software', units: 'Test', residence: 'Test', evidence: 'Synthetic'});
    const save = page.locator('form button[type=submit]');
    await expect(save).toBeDisabled();
    await field('reviewed').check();
    await save.click();
    await page.locator('form a[href="/dashboard"]').click();
    await page.waitForLoadState('networkidle');
    await expect(guide).toHaveCount(0);
    assert.deepEqual(writes, ['/api/taxpayer/continue-series', '/api/tax/profile']);
    await page.locator('a[href="/settings?section=history"]').click();
    await choose('import');
    await field('pastStatements').check();
    await fill({planFrom:'2026-03-01',planTo:'2026-03-31'});
    const preview=page.getByText('Provjeri postojeće podatke');
    await preview.click();
    await expect(page.getByText(/2026-03-15 – 2026-03-15/)).toBeVisible();
    const panel=page.locator('app-prior-activity');
    await expect(panel.locator('a[href="/imports"]')).toHaveCount(0);
    await expect(panel.locator('a[href="/receipts/revolut"]')).toBeVisible();
    await field('pastInvoices').check();
    await field('pastUnpaid').check();
    await preview.click();
    await expect(panel.locator('a[href="/imports/sample/transfer"]')).toBeVisible();
    await step('billing').click();
    await step('history').click();
    await expect(field('pastStatements')).toBeChecked();
    await page.locator('.language-switch [lang=en]').click();
    await expect(panel).toContainText('Missing statement coverage');
    assert.equal(await page.evaluate(() => localStorage.getItem('croledger-language')), 'en');
    assert(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
    await page.locator('.language-switch [lang=hr]').click();
    await page.goto(dashboard);
    await page.getByText('Mjesečna provjera',{exact:true}).first().click();
    const check = page.getByText('Provjeri razdoblje izvoda');
    await check.click();
    await expect(page.getByText(/Razdoblje izvoda nepotpuno/)).toBeVisible();
    const row=page.locator('tr').filter({hasText:'Q1 TEST'});
    await expect(row).toContainText('20,85');
    await expect(row).toContainText('30,00');
    complete=true;
    await page.reload();
    await expect(page.locator('html')).toHaveAttribute('lang', 'hr');
    assert.equal(await page.evaluate(() => localStorage.getItem('croledger-language')), 'hr');
    await check.click();
    await expect(page.getByText(/Datumi pokriveni/)).toBeVisible();
    await expect(row).toContainText('0,00');
    await expect(row).not.toContainText('20,85');
    assert.equal(writes.length,2);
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
    assert.equal(writes.length,2);
  } finally { await browser.close(); }
}

run().catch(error => { console.error(error); process.exitCode = 1; });
