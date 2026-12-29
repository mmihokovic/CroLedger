// Static browser fixture. Exercise the signed-in route and the standalone build.
const {chromium,expect}=require('@playwright/test');
const {join,basename}=require('node:path');
const {pathToFileURL}=require('node:url');
const assert=require('node:assert/strict');

async function run(){
  const browser=await chromium.launch({channel:process.env.CI_BROWSER||undefined});
  try {
    for(const standalone of [true,false]){
      const root=join(__dirname,'../dist',standalone?'registry-preview':'croledger-web','browser');
      const page=await browser.newPage({viewport:{width:standalone?390:1280,height:844}});
      const errors=[], unexpected=[];
      page.on('pageerror',e=>errors.push(e.message));
      const file=pathToFileURL(join(root,'../CroLedger-UAT-005.html')).href;
      if(standalone) page.on('request',r=>{if(r.url()!==file) unexpected.push(r.resourceType())});
      else await page.route('**/*',route=>{
        const request=route.request();
        const {origin,pathname}=new URL(request.url());
        if(origin==='https://test.invalid' && request.method()==='GET'){
          if(pathname==='/api/session')
            return route.fulfill({json:{signedIn:true,isAdmin:true,form:'obrt',isDemo:false,today:'2026-03-01'}});
          if(request.resourceType()==='document')return route.fulfill({path:join(root,'index.html')});
          if(/^\/[\w.-]+\.(js|css)$/.test(pathname))return route.fulfill({path:join(root,basename(pathname))});
        }
        unexpected.push(request.resourceType());
        return route.abort();
      });
      await page.goto(standalone?file:'https://test.invalid/registry-preview');
      const app=page.locator('app-register-preview');
      const button=name=>app.getByRole('button',{name,exact:true});
      const oib=app.getByLabel('OIB vlasnika obrta');
      const matches=app.locator('.match');
      await oib.fill('00000000011');
      await expect(app).toContainText('Provjeri znamenke');
      await expect(app.locator('code')).toHaveCount(0);
      await oib.fill('00000000077');
      await expect(app).toContainText('Odaberi jedan');
      await expect(app.locator('code')).toHaveCount(0);
      await button('Dva obrta').click();
      await expect(matches).toHaveCount(2);
      await expect(matches.first()).toContainText('U radu');
      await expect(app.locator('dd')).toHaveCount(0);
      await matches.last().click();
      await expect(app).toContainText('samo pregledati');
      await expect(app.locator('.apply')).toHaveCount(0);
      await matches.first().click();
      await expect(app.locator('li')).toHaveCount(4);
      await expect(app.locator('li').nth(1)).toContainText('Pretežita');
      await expect(app).toContainText('95.10.0.01');
      await expect(app).not.toContainText('74.10 -');
      await app.locator('.apply').click();
      await expect(app.getByLabel('Poštanski broj')).toHaveValue('');
      await expect(app.getByLabel('Ulica',{exact:true})).toHaveValue('Primjerna ulica 12');
      await expect(app.locator('code')).toHaveText(['GET /pretraga.htm','POST /pretraga',
        'POST /pretraga?izvrsiDohvat','GET /detalji.htm','GET /detalji.htm']);
      assert(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
      await button('Jedan obrt').click();
      await expect.poll(() => app.locator('code').count()).toBeGreaterThan(0);
      await button('Bez rezultata').click();
      await expect(app).toContainText('Nema obrta');
      await expect(app.locator('dd')).toHaveCount(0);
      for(const scenario of ['Pogrešan vlasnik','Nedostupni detalji','Nepotpun popis']){
        await button(scenario).click();
        await expect(app).toContainText('Ne mogu pouzdano');
        await expect(app.locator('.apply')).toHaveCount(0);
      }
      await button('Pokušaj ponovno').click();
      await expect(app).toContainText('Ne mogu pouzdano');
      await button('Jedan obrt').click();
      await expect(app.locator('.apply')).toBeVisible();
      await button('EN').click();
      await expect(app).toContainText('Use in sample form');
      await button('Reset').click();
      await expect(matches).toHaveCount(0);
      assert.deepEqual(errors,[]);
      assert.deepEqual(unexpected,[]);
      await page.close();
    }
    console.log('Passed both registry previews. No unplanned requests.');
  }finally{await browser.close()}
}
run().catch(error=>{console.error(error);process.exitCode=1;});
