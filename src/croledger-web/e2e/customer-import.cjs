const assert = require('node:assert/strict');
const { expect } = require('@playwright/test');

module.exports = async function customerImport(page, get) {
  const button = name => page.getByRole('button', { name, exact: true });
  const session = await get('session');
  assert(session.isDemo && session.form === 'obrt');
  const book = () => get('receipts/' + session.today.slice(0, 4) + '/kpr');
  const before = await book();
  await page.setViewportSize({width:390,height:850});
  const prior = (await get('customers?page=1')).total;
  const data = {
    format: 'CroLedger', version: '1.0', business: { form:'obrt', oib:'00000000000' },
    customers: [
      { id:'SYN-CUSTOMER-1', name:'Example Shipping UK Ltd', country:'GB', address:'Test Quay', sourceFile:'list.xlsx' },
      { id:'SYN-CUSTOMER-2', name:'Testni Studio', country:'HR', sourceFile:'sample.pdf' },
    ],
  };
  await page.goto('/customers');
  await button('Hrvatski').click();
  await page.getByRole('link', {name:'Uvezi kupce'}).click();
  await page.getByLabel('Ili zalijepi JSON').fill(JSON.stringify(data));
  await button('Pregledaj kupce').click();
  const rows = page.locator('article.row');
  await expect(rows).toHaveCount(2);
  assert(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth));
  assert.equal((await get('customers?page=1')).total, prior);
  await rows.first().getByRole('button').click();
  await rows.first().getByLabel('Valuta').selectOption('GBP');
  await rows.last().getByRole('button').click();
  await rows.last().getByLabel(/Poštanska adresa/).fill('Testna 5');
  await rows.last().getByRole('checkbox').check();
  await button('Provjeri odabrane').click();
  await page.getByLabel('Provjerio sam podatke odabranih kupaca.').check();
  await button('Uvezi kupce (2)').click();
  await page.getByText('Dodano kupaca · 2').waitFor();
  await page.setViewportSize({width:1280,height:850});
  await button('English').click();
  await page.getByRole('link',{ name:'New invoice' }).click();
  const select = page.locator('[name=customer]');
  const item = select.locator('option').filter({ hasText:'Example Shipping UK Ltd' });
  await expect(item).toHaveCount(1);
  await select.selectOption(await item.getAttribute('value'));
  await page.goto('/customers');
  await page.getByRole('link',{ name:'Import customers' }).click();
  await page.locator('input[type=file]').setInputFiles({
    name:'repeat.json', mimeType:'application/json', buffer:Buffer.from(JSON.stringify(data)),
  });
  await button('Preview customers').click();
  await expect(rows).toHaveCount(2);
  await expect(rows.locator('input[type=checkbox]:disabled')).toHaveCount(2);
  await expect(button('Check selected customers')).toBeDisabled();
  assert.equal((await get('customers?page=1')).total, prior+2);
  await page.goto('/imports');
  data.customers = [{id:'SYN-CUSTOMER-3', name:'Demo Archive Ltd', country:'GB', address:'Test Quay', sourceFile:'archive.xlsx'}];
  await page.locator('input[type=file]').setInputFiles({
    name:'saved-customers.json', mimeType:'application/json', buffer:Buffer.from(JSON.stringify(data)),
  });
  await button('Preview file').click();
  await page.getByLabel('I reviewed the sources and want to save the new proposals.').check();
  await button('Save proposals').click();
  await page.getByRole('link',{name:'Import customers'}).click();
  await expect(rows).toHaveCount(1);
  await expect(rows.first()).toContainText('Demo Archive Ltd');
  assert.equal((await get('customers?page=1')).total, prior+2);
  assert.deepEqual(await book(),before);
  console.log('Customer import passed in both languages with reviewed edits and duplicate prevention.');
};
