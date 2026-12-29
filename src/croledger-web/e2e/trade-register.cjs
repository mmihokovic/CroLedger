// Run the actual extension in a temporary Chromium profile. All pages are intercepted.
const {chromium,expect}=require('@playwright/test');
const {join,basename}=require('node:path');
const assert=require('node:assert/strict');
const extension=join(__dirname,'../trade-register');
const portal='https://pretrazivac-obrta.gov.hr';
const local='https://localhost:8089';
const sample='00000000010';
const form=`<a class="naprednaLink" onclick="document.forms[0].hidden=false">Napredno</a>
  <form hidden id="naprednaPretraga" action="pretraga" method="post">
    <input name="vlasnikOib"><button>Search</button>
  </form>`;

function details(owner,closed){
  function section(title,entries){
    return `<div class="detaljiParagraph"><span>${title}</span><table>`+
      entries.map(row=>'<tr>'+row.map(v=>'<td>'+v+'</td>').join('')+'</tr>').join('')+'</table></div>';
  }
  return section('Vlasnik',[['OIB:',owner]])+
    section('Obrt - sjedište',[['Naziv obrta:','Example trade'],['MBO:','12345678'],
      ['Stanje obrta:','U radu'],['Ulica:','Example 12'],['Naselje:','Zagreb'],
      ['Početak obrta:','02.03.2025','Prestanak obrta:',closed?'04.04.2025':'']])+
    section('Djelatnosti sjedišta',[['Prema NKD 2025:',''],['Djelatnost:','62.10.9 - Test'],
      ['OIB:',sample],['Djelatnost:','95.10.0.01 - Testing (pretežita djelatnost)'],
      ['Prema NKD 2007:',''],['Djelatnost:','74.10 - Legacy']]);
}

async function run(){
  const context=await chromium.launchPersistentContext('',{channel:'chromium',headless:true,
    args:[`--disable-extensions-except=${extension}`,`--load-extension=${extension}`]});
  try {
    let owner=sample, closed=false, rejected=false, submissions=0;
    const unexpected=[];
    context.setDefaultTimeout(7500);
    await context.route('**/*',route=>{
      const r=route.request(), {origin,pathname,search}=new URL(r.url());
      const html=body=>route.fulfill({contentType:'text/html; charset=utf-8',body});
      if(origin===portal && pathname==='/pretraga.htm') return html(rejected?'Rejected':form);
      if(origin===portal && pathname==='/pretraga' && r.method()==='POST'
          && !search && r.postData()==='vlasnikOib='+sample) {
        submissions++;
        return html('<a target="_blank" rel="opener" href="/detalji.htm?id=71">Example trade</a>');
      }
      if(origin===portal && pathname==='/detalji.htm') return html(details(owner,closed));
      if(origin===local){
        if(!pathname.startsWith('/api/')) return route.fulfill({path:join(__dirname,'../dist/croledger-web/browser',
          r.resourceType()==='document'?'index.html':basename(pathname))});
        if(pathname==='/api/session') return route.fulfill({json:{signedIn:true,isAdmin:true,form:'obrt',isDemo:false,today:'2026-03-01'}});
        if(pathname==='/api/taxpayer' && r.method()==='GET') return route.fulfill({contentType:'application/json',body:'null'});
        if(pathname==='/api/registry/owner') return route.fulfill({status:503,json:{code:'ownerUnavailable'}});
        if(r.method()==='GET') return route.fulfill({json:[]});
      }
      unexpected.push(r.resourceType());
      return route.abort();
    });
    const page=await context.newPage();
    await page.goto(local+'/settings');
    const oib=page.locator('input[name=oib]');
    const panel=page.locator('app-owner-register');
    await oib.fill('00000000011');
    await expect(panel).toHaveCount(0);
    await oib.fill(sample);
    async function open(){
      const wait=context.waitForEvent('page');
      await panel.getByText('Otvori registar s mojim OIB-om').click();
      return await wait;
    }
    async function select(){
      const before=submissions;
      const search=await open();
      await expect(search.locator('input')).toHaveValue(sample);
      assert.equal(submissions,before);
      await search.getByText('Search').click();
      const wait=context.waitForEvent('page');
      await search.getByText('Example trade').click();
      const detail=await wait;
      const button=detail.getByRole('button');
      await expect(button).toBeVisible();
      return button;
    }
    rejected=true;
    await open();
    await expect(panel.getByRole('alert')).toBeVisible();
    rejected=false;
    const stale=await select();
    await oib.fill('00000000028');
    await stale.click();
    await expect(stale).toContainText('Ponovi');
    await oib.fill(sample);
    owner='00000000028';
    await (await select()).click();
    await expect(panel.getByRole('alert')).toBeVisible();
    owner=sample;
    closed=true;
    await (await select()).click();
    await expect(panel).toContainText('Samo pregled');
    const apply=panel.getByText('Primijeni na obrazac');
    await expect(apply).toHaveCount(0);
    closed=false;
    await (await select()).click();
    await expect(panel.locator('li')).toHaveCount(2);
    await expect(panel.locator('li').last()).toContainText('Pretežita');
    const name=page.locator('[name=name]');
    await expect(name).toHaveValue('');
    await apply.click();
    await expect(name).toHaveValue('Example trade');
    await expect(page.locator('[name=address]')).toHaveValue('Example 12, Zagreb');
    await expect(page.locator('[name=vat]')).toHaveValue('unknown');
    await oib.fill('');
    await expect(name).toHaveValue('');
    const worker=context.serviceWorkers()[0];
    const stored=await worker.evaluate(async()=>JSON.stringify(await chrome.storage.session.get(null)));
    assert(!stored.includes(sample) && !stored.includes('Example trade'));
    assert.equal(submissions,4);
    assert.deepEqual(unexpected,[]);
    console.log('Passed assisted register transfer in Chromium');
  } finally {await context.close()}
}
run().catch(e=>{console.error(e);process.exitCode=1;});
