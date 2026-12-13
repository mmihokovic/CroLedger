import assert from 'node:assert/strict';
import { createHash, randomUUID } from 'node:crypto';
import { readFile, writeFile } from 'node:fs/promises';
import { createRequire } from 'node:module';
import { join } from 'node:path';

const [proofDirectory, appUrl, setupCodeFile] = process.argv.slice(2);
assert.ok(proofDirectory && appUrl && setupCodeFile,
  'Expected the AS4 evidence directory, local CroLedger URL and demo setup-code file.');
const endpoint = new URL(appUrl);
assert.equal(endpoint.hostname, '127.0.0.1', 'Use a loopback CroLedger instance.');
assert.ok(['http:', 'https:'].includes(endpoint.protocol) && !endpoint.username && !endpoint.password);

const messageId = (await readFile(join(proofDirectory, 'message-id.txt'), 'utf8')).trim();
assert.match(messageId, /^demo-[\da-f-]{36}@croledger\.invalid$/);
const receivedInvoice = await readFile(join(proofDirectory, 'received-invoice.xml'));
const receipt = await readFile(join(proofDirectory, 'receipt.xml'), 'utf8');
assert.ok(receipt.includes(messageId), 'The technical receipt must refer to the received message.');
const setupCode = (await readFile(setupCodeFile, 'utf8')).trim();

const requireWeb = createRequire(new URL('../../src/croledger-web/package.json', import.meta.url));
const { request } = requireWeb('@playwright/test');
const client = await request.newContext({ baseURL: endpoint.origin });
try {
  const session = await get('/api/session');
  assert.ok(session.isDemo && session.setupRequired, 'Use a fresh CompanyDemo installation.');
  await post('/api/session/setup', { setupCode, password: 'AS4-fixture-' + randomUUID() }, 204);
  const company = await get('/api/session');
  assert.equal(company.form, 'jdoo');
  assert.equal(company.isAdmin, true);

  const intake = {
    receivedOn: company.today,
    audience: 'business',
    receiptReference: messageId,
    document: { name: 'demo-as4-invoice.xml', content: receivedInvoice.toString('base64') },
  };
  const receive = '/api/company/fiscalisation/receive';
  const first = await post(receive, { ...intake, id: randomUUID() });
  const repeated = await post(receive, { ...intake, id: randomUUID() });
  assert.equal(repeated.id, first.id);

  const list = await get('/api/company/fiscalisation/invoices');
  assert.equal(list.items.length, 1);
  assert.equal(list.items[0].id, first.id);
  assert.equal(first.direction, 'payable');
  assert.equal(first.document.number, '1/AS4TEST/1');
  assert.equal(first.evidence.length, 1);
  assert.equal(first.evidence[0].action, 'exchange');
  assert.equal(first.evidence[0].reference, messageId);
  const storedXml = await client.get('/api/company/fiscalisation/invoices/' + first.id + '/xml');
  assert.equal(storedXml.status(), 200);
  assert.deepEqual(await storedXml.body(), receivedInvoice);

  const sha256 = createHash('sha256').update(receivedInvoice).digest('hex');
  assert.equal(first.sha256, sha256);
  await writeFile(join(proofDirectory, 'archive-verification.json'), JSON.stringify({
    demo: true, messageId, archiveId: first.id, sha256, archivedInvoices: list.items.length,
  }, null, 2) + '\n');
  console.log('DEMO CroLedger archived one invoice with matching XML and exchange reference after replay.');
} finally {
  await client.dispose();
}

async function get(path) {
  const response = await client.get(path);
  assert.equal(response.status(), 200, path);
  return response.json();
}

async function post(path, data, status = 200) {
  const session = await get('/api/session');
  const response = await client.post(path, { data, headers: { 'X-CroLedger-CSRF': session.csrf } });
  assert.equal(response.status(), status, path);
  return status === 204 ? undefined : response.json();
}
