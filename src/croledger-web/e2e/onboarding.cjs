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
    await expect(page.getByText(/Lokalni dokumenti nisu/)).toBeVisible();
    const upload=page.locator('app-registry-lookup');
    await upload.locator('summary').click();
    await upload.locator('textarea').fill(`OBRTNICA
Vlasnik obrta
Test Vlasnik
OIB vlasnika 00000000010
Matični broj obrta 12345678
Tvrtka
Primjer, obrt za usluge, vl. Test Vlasnik, Zagreb, Testna 1
Datum upisa u Obrtni registar
01.01.2025.
Datum početka obavljanja obrta
03.01.2025.`);
    await upload.getByText('Dohvati podatke').click();
    await expect(upload.getByText(/Obrtnica · MBO 12345678/)).toBeVisible();
    await expect(page.locator('[name=name]')).toHaveValue('');
    await upload.getByText('Primijeni na obrazac').click();
    await expect(page.locator('[name=name]')).toHaveValue(/^Primjer,/);
    await expect(page.locator('[name=address]')).toHaveValue('Testna 1, Zagreb');
    assert.equal(await get('taxpayer'),null);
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
    if(process.env.TEST_MANUAL==='1'){
      await page.locator('[name=email]').fill('owner@example.invalid');
      await page.locator('[data-step=billing]').click();
      await page.locator('[name=currency]').selectOption('GBP');
      await page.locator('form button[type=submit]:visible').click();
      const input=path=>page.locator('[data-field="'+path+'"]').first();
      await input('tax.insurance').selectOption({label:'Preko obrta'});
      await input('tax.activities').fill('Software');
      await input('tax.units').fill('Test');
      await input('tax.residence').fill('Zagreb');
      await input('tax.from').fill('2025-01-01');
      await expect(input('tax.ongoing')).toBeChecked();
      await expect(input('tax.to')).toHaveCount(0);
      await input('tax.ongoing').uncheck();
      await expect(input('tax.to')).toHaveAttribute('required','');
      await input('tax.to').fill('2025-12-31');
      await page.getByText('Dodaj razdoblje',{exact:true}).click();
      await expect(input('tax.from')).toHaveValue('2026-01-01');
      await expect(input('history[0].ongoing')).toBeDisabled();
      await expect(input('tax.ongoing')).toBeChecked();
      await input('tax.regime').selectOption({label:'Dohodak'});
      await page.getByRole('button',{name:'English',exact:true}).click();
      await expect(page.getByLabel('No end date').last()).toBeChecked();
      await page.getByRole('button',{name:'Hrvatski',exact:true}).click();
      await page.locator('[data-step=banks]').click();
      await input('accounts[0].route').selectOption({label:'Lokalno UK'});
      await input('accounts[0].sortCode').fill('001122');
      await input('accounts[0].accountNumber').fill('00001234');
      await page.getByText('Provjeri izmjene',{exact:true}).click();
      await page.locator('[name=confirmSetup]').check();
      await page.getByRole('button',{name:'Spremi',exact:true}).click();
      await page.locator('[data-plan=numbers]').waitFor();
      await page.locator('[data-step=business]').click();
      await page.locator('[name=email]').fill('changed@example.invalid');
      const saved=page.waitForResponse(r=>r.url().endsWith('/api/taxpayer')&&r.request().method()==='PUT');
      await page.locator('form button[type=submit]:visible').click();
      assert((await saved).ok());
      await page.locator('[data-step=history]').click();
      await page.locator('[data-plan=numbers]').click();
      await page.locator('app-prior-activity button[mat-stroked-button]').click();
      await page.locator('[name=previous]').fill('23-1-1');
      await expect(page.getByText('23-1-1 → 24-1-1',{exact:true})).toBeVisible();
      assert.equal((await get('taxpayer')).gbpBank.accountNumber,'00001234');
      assert.equal((await get('taxpayer')).email,'changed@example.invalid');
      const periods=(await get('tax/profile'))[0].timeline.periods;
      assert.equal(periods.length,2);
      assert.equal(periods[0].to,'2025-12-31');
      assert.equal(periods[1].from,'2026-01-01');
      assert.equal(periods[1].to,'9999-12-31');
      assert.equal(periods[1].regime,'income');
      await page.goto('/taxes/profile');
      await expect(page.locator('[name=to]').first()).toHaveValue('2025-12-31');
      await expect(page.locator('[name=ongoing]').first()).toBeDisabled();
      await page.getByRole('button',{name:/2026-01-01.*Vrijedi do promjene/}).click();
      await expect(page.locator('[name=ongoing]:visible')).toBeChecked();
      await page.locator('[name=state]:visible').selectOption('closed');
      await expect(page.locator('[name=ongoing]:visible')).toBeDisabled();
      await expect(page.locator('[name=to]:visible')).toHaveValue('');
      await page.reload();
      await expect(page.locator('[name=ongoing]').last()).toBeChecked();
      console.log('Verified manual GBP-only setup through numbering preview.');
      return;
    }
    await page.locator('a[href="/setup-import"]').first().click();
    const example=await get('setup-import/example');
    const guide=await page.locator('textarea[aria-label=AI]').inputValue();
    assert(guide.includes('CroLedgerSetup') && guide.includes('email*') && !guide.includes(example.business.oib));
    assert(guide.includes('bankovne transakcije') && guide.includes('samo za porezna razdoblja'));
    delete example.business.email;
    delete example.business.terms;
    delete example.tax.vat;
    delete example.tax.to;
    example.tax.ongoing='yes';
    example.tax.activities=['Software','Design'];
    const runCheck=()=>page.getByText('Provjeri JSON',{exact:true}).click();
    const change=structuredClone(example);
    change.business.email='studio@example.invalid';
    change.tax.from='2026-07-01';
    change.history=[{...change.tax,from:'2025-01-01',insurance:'otherActivity'}];
    const fieldAt=key=>page.locator('[data-field="'+key+'"]');
    const language=name=>page.getByRole('button',{name,exact:true}).click();
    for (const hr of [true,false]){
      await page.locator('[name=setupJson]').fill(JSON.stringify(change));
      await runCheck();
      await expect(page.locator('.jump')).toHaveCount(1);
      if(!hr) await language('English');
      await page.locator('.jump').click();
      await expect(page.locator('.notice')).toContainText(hr?'Samo posljednje':'Only the last');
      await expect(fieldAt('history[0].ongoing')).toBeDisabled();
      await expect(fieldAt('history[0].to')).toHaveValue('');
      await expect(page.locator('button.row').first()).toContainText(hr?'Nedostaje završni datum':'End date missing');
      await expect(page.locator('button.row').first()).toContainText(hr?'Po drugoj osnovi':'Other basis');
      await expect(page.locator('button.row').last()).toContainText(hr?'Preko obrta':'Through this trade');
      await page.getByRole('button',{name:(hr?'Primijeni ':'Use ')+'2026-06-30',exact:true}).click();
      await expect(fieldAt('history[0].to')).toHaveValue('2026-06-30');
      await page.getByText(hr?'Provjeri izmjene':'Check changes',{exact:true}).click();
      await expect(page.locator('[name=confirmSetup]')).toBeVisible();
      await expect(page.locator('.jump')).toHaveCount(0);
      await expect(fieldAt('tax.ongoing')).toBeChecked();
      if(!hr)await language('Hrvatski');
      await page.getByText('Odustani',{exact:true}).click();
    }
    const repeated=structuredClone(change);
    repeated.history.unshift({...change.history[0]});
    repeated.sources={'history[0].from':'Extra','history[1].from':'Original','tax.from':'New'};
    await page.locator('[name=setupJson]').fill(JSON.stringify(repeated));
    await runCheck();
    await page.locator('.jump').first().click();
    await fieldAt('history[0].residence').fill('Extra');
    await page.getByRole('button',{name:'Ukloni razdoblje iz nacrta'}).click();
    await expect(page.locator('button.row')).toHaveCount(2);
    await page.getByText('Uredi JSON',{exact:true}).click();
    const corrected=JSON.parse(await page.locator('[name=setupJson]').inputValue());
    assert.deepEqual(corrected.sources,{'history[0].from':'Original','tax.from':'New'});
    assert.equal(corrected.history[0].residence,change.tax.residence);
    assert.equal(await get('taxpayer'),null);
    await page.locator('[name=setupJson]').fill(JSON.stringify(example));
    await runCheck();
    await expect(page.locator('.jump')).toContainText('Kontaktna e-adresa');
    await page.locator('.jump').click();
    await expect(page.locator('[data-field="business.email"]')).toBeFocused();
    await page.getByText('Odustani',{exact:true}).click();
    assert.equal(await get('taxpayer'),null);
    delete change.tax.ongoing;
    delete change.business.email;
    await page.locator('input[type=file]').setInputFiles({name:'setup.json',mimeType:'application/json',buffer:Buffer.from(JSON.stringify(change))});
    await runCheck();
    await page.locator('[data-field="business.email"]').fill('studio@example.invalid');
    await page.locator('[data-step=banks]').click();
    await expect(page.locator('[data-field="accounts[0].sortCode"]')).toBeVisible();
    await page.locator('[data-step=tax]').click();
    await expect(page.locator('[data-help=insurance] summary:visible')).toBeVisible();
    await page.getByRole('button',{name:'Primijeni 2026-06-30',exact:true}).click();
    await page.locator('button.row').last().click();
    await expect(fieldAt('tax.ongoing')).toBeChecked();
    await page.locator('[data-step=business]').click();
    await expect(page.locator('[data-field="business.email"]')).toHaveValue('studio@example.invalid');
    assert(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
    await expect(page.locator('[data-field="business.terms"]')).toHaveValue('30');
    await expect(page.locator('[data-field="tax.activities"]')).toHaveCount(2);
    await page.getByText('Provjeri izmjene',{exact:true}).click();
    const save=page.getByRole('button',{name:'Spremi',exact:true});
    await expect(save).toBeDisabled();
    await page.locator('[name=confirmSetup]').check();
    await save.click();
    await page.locator('.success').waitFor();
    assert.equal((await get('tax/profile')).length,1);
    const savedPeriods=(await get('tax/profile'))[0].timeline.periods;
    assert.deepEqual(savedPeriods.map(p=>[p.from,p.to,p.regime,p.insurance]),[
      ['2025-01-01','2026-06-30','flatRate','otherActivity'],
      ['2026-07-01','9999-12-31','flatRate','mainActivity']
    ]);
    assert.equal((await get('taxpayer')).gbpBank.accountNumber,'00001234');
    await page.locator('a[href="/settings?section=history"]').click();
    await page.locator('[data-plan=import]').click();
    await page.locator('[name=pastStatements]').check();
    await page.getByText('Provjeri postojeće podatke').click();
    await expect(page.getByText(/Nedostaje potvrda pokrivenosti/)).toBeVisible();
    await page.goto('/settings');
    const section = key => page.locator('app-setup-sections').first().locator('[data-step='+key+']');
    await expect(section('business')).toBeVisible();
    await expect(page.locator('[name=iban], [name=gbpAccountNumber]')).toHaveCount(0);
    await section('tax').click();
    await expect(page.locator('[name=activities]')).toHaveCount(4);
    await expect(page.locator('[name=activities]:visible')).toHaveValue('Software');
    await page.getByRole('button',{name:/2 · Design/}).click();
    await expect(page.locator('[name=activities]:visible')).toHaveValue('Design');
    await language('English');
    await page.getByRole('button',{name:/2026-07-01.*No end date.*Through this trade/}).click();
    await expect(page.locator('[name=ongoing]:visible')).toBeChecked();
    await expect(page.locator('[name=to]:visible')).toHaveCount(0);
    await expect(page.locator('app-trade-profile')).not.toContainText('9999-12-31');
    await language('Hrvatski');
    await section('banks').click();
    await expect(page.locator('[data-field="accounts[0].accountNumber"]')).toHaveValue('00001234');
    await expect(section('banks')).toContainText('•••• 1234');
    await page.setViewportSize({width:1280,height:850});
    await page.locator('a[href="/setup-import"]').first().click();
    await page.getByRole('button',{name:'Uredi bankovne račune'}).click();
    await expect(page.locator('[data-field="accounts[0].accountNumber"]')).toHaveValue('00001234');
    await page.getByText('Odustani',{exact:true}).click();
    const bank={format:example.format,version:example.version,scope:'banks',business:{oib:example.business.oib},accounts:example.accounts};
    bank.accounts[0].accountNumber='00005678';
    const eur=(iban,primary,bankName)=>({iban,primary,bankName,currency:'EUR',bic:'DEMOGB20',route:'international',beneficiary:'Example Studio'});
    bank.accounts.push(eur('GB96DEMO00000000001234','yes','Bank A'),eur('GB29NWBK60161331926819','no','Bank B'));
    await page.locator('[name=setupJson]').fill(JSON.stringify(bank));
    await runCheck();
    await page.locator('[name=confirmSetup]').check();
    await save.click();
    await page.locator('.success').waitFor();
    assert.equal((await get('taxpayer')).gbpBank.accountNumber,'00005678');
    assert.equal((await get('tax/profile')).length,1);
    const options=await get('payment-accounts');
    assert.equal(options.length,3);
    const primary=options.find(b=>b.currency==='EUR'&&b.primary);
    const secondary=options.find(b=>b.currency==='EUR'&&!b.primary);
    const field=name=>page.locator('[name='+name+']');
    await page.goto('/customers');
    await page.locator('.page-head button').first().click();
    await field('name').fill('Test client');
    await field('address').fill('Example Street');
    await page.getByLabel('Račun za uplatu · EUR').selectOption(secondary.id);
    await page.locator('form button[type=submit]').first().click();
    await page.locator('.success').waitFor();
    await page.goto('/invoices/new');
    await field('customer').selectOption({label:'Test client'});
    await expect(field('paymentAccount')).toHaveValue(secondary.id);
    await field('paymentAccount').selectOption(primary.id);
    await expect(field('paymentAccount')).toHaveValue(primary.id);
    const due=new Date(session.today+'T00:00:00Z');
    due.setUTCDate(due.getUTCDate()+30);
    await expect(field('dueDate')).toHaveValue(due.toISOString().slice(0,10));
    await field('dueDate').fill(session.today);
    await expect(page.getByText(/Dospijeće mora/)).toBeVisible();
    await field('currency').selectOption('GBP');
    await expect(field('paymentAccount')).toHaveValue(options.find(b=>b.currency==='GBP').id);
    console.log('Verified guided setup, review, bank update, customer preference, override, currency change and due dates.');
  }finally{await browser.close();}
}
run().catch(e=>{console.error(e);process.exitCode=1;});
