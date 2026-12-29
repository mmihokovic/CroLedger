const portal = 'https://pretrazivac-obrta.gov.hr';
const store = chrome.storage.session;
const key = tab => 'trade-' + tab;
const lifetime = 5 * 60 * 1000;

async function exchange(message, sender) {
  if (!sender.tab || sender.frameId !== 0 || sender.id !== chrome.runtime.id) return;
  const url = new URL(sender.url);
  if (message.type === 'start') {
    if (url.origin !== 'https://localhost:8089' || url.pathname !== '/settings' ||
        !/^[a-f0-9-]{36}$/.test(message.id)) return;
    const tab = await chrome.tabs.create({url:'about:blank'});
    // Only routing information. No OIB, search parameters, HTML or trade data in storage.
    await store.set({[key(tab.id)]:{id:message.id, source:sender.tab.id,
      documentId:sender.documentId, expires:Date.now()+lifetime}});
    await chrome.tabs.update(tab.id,{url:portal+'/pretraga.htm'});
    return true;
  }
  if (url.origin !== portal) return;
  const search = url.pathname === '/pretraga.htm';
  const details = url.pathname === '/detalji.htm' && /^\d+$/.test(url.searchParams.get('id'));
  if (!search && !details) return;
  // The official results table can open details in its own tab.
  const routes = await store.get(null);
  const route = key(routes[key(sender.tab.id)] ? sender.tab.id : details ? sender.tab.openerTabId : undefined);
  const link = routes[route];
  if (!link || Date.now() >= link.expires) return;
  const send = (type,data) => chrome.tabs.sendMessage(link.source,{id:link.id,type,data},
    {documentId:link.documentId});
  if (search && message.type === 'owner' && !link.filled) {
    await store.set({[route]:{...link,filled:true}});
    return send('owner');
  }
  if (details && message.type === 'check') return send('reviewing');
  if (message.type === 'failed' || (details && message.type === 'result')) {
    if (JSON.stringify(message).length > 100000) return;
    await store.remove(route);
    const delivered = await send(message.type,message.data);
    if (delivered) await chrome.tabs.update(link.source,{active:true});
    return delivered;
  }
}

chrome.runtime.onMessage.addListener((message,sender,respond) => {
  exchange(message,sender).then(value => respond(value ?? null), () => respond(null));
  return true;
});

chrome.tabs.onRemoved.addListener(async tab => {
  const routes = await store.get(null);
  await store.remove(Object.keys(routes).filter(k => k === key(tab) ||
    routes[k].source === tab || routes[k].expires <= Date.now()));
});
