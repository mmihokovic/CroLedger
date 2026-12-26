const assert = require('node:assert/strict');
const { expect } = require('@playwright/test');

module.exports = async function registry(page,get) {
  const oid = '00000000010';
  const lines = ['IZVADAK IZ OBRTNOG REGISTRA', 'MBO 12345678', 'Naziv obrta Test obrt', 'Stanje obrta U radu',
    'Ptt broj 10000', 'Ptt ured Zagreb', 'Ulica i kućni broj Test 1', 'Vlasnik / ortaci', 'Test (OIB: '+oid+')'];
  const sheet = await page.context().browser().newPage();
  async function pdf(index) {
    await sheet.setContent(lines.map(t => '<div>' + t.replace('12345678','1234567'+index).replace('Test obrt','Test obrt '+index) + '</div>').join(''));
    return {name:'extract'+index+'.pdf',mimeType:'application/pdf',buffer:await sheet.pdf({format:'A4'})};
  }
  const files = [await pdf(1),await pdf(2)];
  await sheet.close();
  const before = await get('customers?page=1');
  await page.goto('/customers');
  const field = name => page.locator('[name='+name+']');
  const lookup = page.locator('app-registry-lookup');
  const preview = async () => {
    const pending = page.waitForResponse(r => r.url().endsWith('/api/registry/preview'));
    await lookup.getByText('Get details').click();
    const response = await pending;
    assert.equal(response.request().method(),'POST');
    assert.equal(response.status(),200);
  };
  await page.getByRole('button',{name:'New customer'}).click();
  await field('name').fill('Existing');
  await field('businessId').fill(oid);
  await lookup.locator('summary').click();
  await lookup.locator('input[type=file]').setInputFiles(files);
  await preview();
  await lookup.getByRole('button',{name:/12345672/}).click();
  await expect(field('name')).toHaveValue('Existing');
  await field('businessId').fill('11000000004');
  await expect(lookup.getByText('Apply to form')).toHaveCount(0);
  await field('businessId').fill(oid);
  await lookup.locator('textarea').fill(lines.join('\n'));
  await preview();
  await lookup.getByText('Apply to form').click();
  await expect(field('name')).toHaveValue('Test obrt');
  await expect(field('address')).toHaveValue('Test 1, 10000 Zagreb');
  await expect(field('vatId')).toHaveValue('');
  assert.deepEqual(await get('customers?page=1'),before);
  await field('kind').selectOption('business');
  await page.getByRole('button',{name:'Save',exact:true}).click();
  await expect(lookup).toHaveCount(0);
  await page.getByRole('button',{name:'New customer'}).click();
  await field('businessId').fill(oid);
  await lookup.locator('summary').click();
  await lookup.locator('textarea').fill(lines.join('\n'));
  await preview();
  await expect(lookup.getByText(/already listed/)).toBeVisible();
  await field('billingCountry').fill('GB');
  await expect(lookup).toHaveCount(0);
  console.log('Verified registry PDF selection, stale OIB invalidation, preview, duplicate warning and manual entry.');
};
