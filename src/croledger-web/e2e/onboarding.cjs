const {chromium,expect}=require('@playwright/test');
const {randomUUID}=require('node:crypto');
const {readFileSync}=require('node:fs');
const {join}=require('node:path');
const assert=require('node:assert/strict');

async function run(){
  const url='https://127.0.0.1:18259';
  const state=process.env.CroLedger__StatePath;
  assert(process.env.CroLedger__Mode==='Local' && state && state.includes('synthetic-setup-'));
  const browser=await chromium.launch({channel:process.env.CI_BROWSER||undefined});
  try {
    const page=await browser.newPage({baseURL:url,ignoreHTTPSErrors:true,viewport:{width:390,height:850}});
    await page.route('**/*',r=>new URL(r.request().url()).origin===url?r.continue():r.abort());
    page.setDefaultTimeout(15000);
    const get=async path=>{
      const response=await page.request.get('/api/'+path);
      assert(response.ok());
      return response.json();
    };
    const session=await get('session');
    assert(session.setupRequired && !session.isDemo);
    await page.goto('/');
    await page.locator('[name=setupCode]').fill(readFileSync(join(state,'setup-code'),'utf8').trim());
    await page.locator('[name=password]').fill(randomUUID());
    await page.locator('form button[type=submit]').click();
    await page.locator('[aria-labelledby=setup-title]').getByText(/1\/2/).click();
    const owner=page.getByLabel('OIB vlasnika obrta');
    await owner.fill('00000000010');
    await expect(page.getByText(/Lokalni izvaci nisu/)).toBeVisible();
    const folder=join(state,'trade-register');
    const {mkdirSync,writeFileSync}=require('node:fs');
    mkdirSync(folder);
    writeFileSync(join(folder,'test.txt'),`IZVADAK IZ OBRTNOG REGISTRA
MBO 12345678 Br. obrtnice 001
Stanje obrta U radu
Naziv obrta Test obrt
Datum početka obav. obrta 01.01.2026.
Sjedište obrta
Ptt broj 10000
Ptt ured Zagreb
Općina/grad - Naselje ZAGREB - ZAGREB
Ulica i kućni broj Primjer 1
Vlasnik / ortaci
Osoba Test (OIB: 00000000010)
Pretežita djelatnost (NKD 2025) 62.10`);
    await owner.fill('00000000011');
    await expect(page.getByText(/zadnju kontrolnu/)).toBeVisible();
    await owner.fill('00000000010');
    await expect(page.locator('[name=name]')).toHaveValue('Test obrt');
    await expect(page.locator('[name=address]')).toHaveValue(/Primjer 1/);
    assert.equal(await get('taxpayer'),null);
    await page.locator('a[href="/setup-import"]').first().click();
    const example=await get('setup-import/example');
    delete example.business.email;
    const runCheck=()=>page.getByText('Provjeri JSON',{exact:true}).click();
    await page.locator('[name=setupJson]').fill(JSON.stringify(example));
    await runCheck();
    await expect(page.locator('ul.error')).toContainText('business.email');
    await page.getByText('Odustani',{exact:true}).click();
    assert.equal(await get('taxpayer'),null);
    await page.locator('input[type=file]').setInputFiles({name:'setup.json',mimeType:'application/json',buffer:Buffer.from(JSON.stringify(example))});
    await runCheck();
    await page.locator('[data-field="business.email"]').fill('studio@example.invalid');
    await page.getByText('Provjeri izmjene',{exact:true}).click();
    const save=page.getByRole('button',{name:'Spremi',exact:true});
    await expect(save).toBeDisabled();
    await page.locator('[name=confirmSetup]').check();
    await save.click();
    await page.locator('.success').waitFor();
    assert.equal((await get('tax/profile')).length,1);
    assert.equal((await get('taxpayer')).gbpBank.accountNumber,'00001234');
    await page.goto('/settings');
    await page.locator('a[href="/setup-import"]').first().click();
    const bank={format:example.format,version:example.version,scope:'banks',business:{oib:example.business.oib},accounts:example.accounts};
    bank.accounts[0].accountNumber='00005678';
    await page.locator('[name=setupJson]').fill(JSON.stringify(bank));
    await runCheck();
    await page.locator('[name=confirmSetup]').check();
    await save.click();
    await page.locator('.success').waitFor();
    assert.equal((await get('taxpayer')).gbpBank.accountNumber,'00005678');
    assert.equal((await get('tax/profile')).length,1);
    console.log('Verified isolated local setup, cancel, missing email, confirmation and bank-only update.');
  }finally{await browser.close();}
}
run().catch(e=>{console.error(e);process.exitCode=1;});
