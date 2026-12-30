// Intercept all requests. No public register or running CroLedger instance is involved.
const {chromium,expect}=require('@playwright/test');
const {join,basename}=require('node:path');
const assert=require('node:assert/strict');

async function run(){
  const browser=await chromium.launch({channel:process.env.CI_BROWSER||undefined});
  try {
    const page=await browser.newPage({viewport:{width:390,height:844}});
    page.setDefaultTimeout(7500);
    const active={mbo:'12345678',name:'Example trade',status:'U radu'};
    const closed={mbo:'12345679',name:'Former trade',status:'Odjava'};
    const first='00000000010',second='00000000028';
    let count=0,pending,details=0,local=0;
    const unexpected=[];
    await page.route('**/*',route=>{
      const r=route.request(), {origin,pathname,search}=new URL(r.url());
      if(origin==='https://test.invalid'){
        if(!pathname.startsWith('/api/')) return route.fulfill({path:join(__dirname,'../dist/croledger-web/browser',
          r.resourceType()==='document'?'index.html':basename(pathname))});
        if(pathname==='/api/session') return route.fulfill({json:{signedIn:true,isAdmin:true,form:'obrt',
          isDemo:false,tradeRegisterEnabled:true,today:'2026-03-01'}});
        if(pathname==='/api/taxpayer' && r.method()==='GET') return route.fulfill({contentType:'application/json',body:'null'});
        if(pathname.startsWith('/api/registry/owner')){
          assert.equal(search,'');
          assert.equal(r.method(),'POST');
          if(pathname.endsWith('/owner')){
            local++;
            return route.fulfill({json:{entries:[]}});
          }
          if(pathname.endsWith('/search')){
            count++;
            assert.deepEqual(r.postDataJSON(),{oib:count===1?first:second});
            if(count===1){pending=route;return;}
            if(count===2)return route.fulfill({json:{matches:[],search:null}});
            if(count===3)return route.fulfill({status:503,json:{code:'registerUnavailable'}});
            if(count===4)return route.fulfill({status:429,json:{code:'rateLimited'}});
            return route.fulfill({json:{matches:[active,closed],search:'opaque'}});
          }
          if(pathname.endsWith('/select')){
            const item=++details===1?closed:active;
            assert.deepEqual(r.postDataJSON(),{oib:second,search:'opaque',mbo:item.mbo});
            return route.fulfill({json:{...item,start:'2025-03-02',end:'',town:'Zagreb',street:'Test 1',
              activities:[{code:'62.10.9',name:'Example',primary:true}]}});
          }
        }
        if(r.method()==='GET') return route.fulfill({json:[]});
      }
      unexpected.push(r.resourceType());
      return route.abort();
    });
    await page.goto('https://test.invalid/settings');
    const oib=page.locator('input[name=oib]');
    const panel=page.locator('app-owner-register');
    const retry=panel.getByText('Pokušaj ponovno');
    const name=page.locator('[name=name]');
    await oib.fill('00000000011');
    await page.waitForTimeout(500);
    assert.equal(count,0);
    await oib.fill(first);
    await expect.poll(()=>count).toBe(1);
    await oib.fill(second);
    await expect(panel).toContainText('nema rezultata');
    await pending.fulfill({json:{matches:[active],search:'stale'}});
    await retry.click();
    await expect(panel.getByRole('alert')).toContainText('nije dostupan');
    await retry.click();
    await expect(panel.getByRole('alert')).toContainText('Previše upita');
    await retry.click();
    await expect(panel.getByRole('button')).toHaveCount(2);
    assert.equal(details,0);
    await panel.getByText(/Former trade/).click();
    await expect(panel).toContainText('Samo pregled');
    const apply=panel.getByText('Primijeni na obrazac');
    await expect(apply).toHaveCount(0);
    await panel.getByText(/Example trade/).click();
    await expect(panel).toContainText('Pretežita');
    await expect(name).toHaveValue('');
    await apply.click();
    await expect(name).toHaveValue('Example trade');
    await expect(page.locator('[name=address]')).toHaveValue('Test 1, Zagreb');
    await expect(page.locator('[name=vat]')).toHaveValue('unknown');
    await page.locator('[name=onlineTrade]').uncheck();
    await expect.poll(()=>local).toBe(1);
    await expect(name).toHaveValue('');
    await expect(panel).toHaveCount(0);
    assert.equal(count,5);
    assert.deepEqual(unexpected,[]);
    console.log('Passed direct owner setup, selection, stale response, retry and local fallback.');
  }finally{await browser.close()}
}
run().catch(e=>{console.error(e);process.exitCode=1;});
