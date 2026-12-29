// Restrict the companion to the local UAT origin, including its non-default port.
if (location.origin === 'https://localhost:8089') {
  const button = () => document.querySelector('app-owner-register button[data-register-id]');
  const notify = (id, status, data) =>
    window.postMessage({type:'croledger-trade',id,status,data}, location.origin);

  document.addEventListener('click', async event => {
    const target = button();
    if (!event.isTrusted || !target?.contains(event.target) || location.pathname !== '/settings') return;
    const id = target.dataset.registerId;
    try {
      if (!await chrome.runtime.sendMessage({type:'start', id})) throw new Error();
    } catch { notify(id,'failed'); }
  });

  chrome.runtime.onMessage.addListener((message, sender, respond) => {
    if (sender.id !== chrome.runtime.id || location.pathname !== '/settings' ||
        button()?.dataset.registerId !== message.id) return;
    if (message.type === 'owner') {
      const oib = document.querySelector('input[name=oib]')?.value;
      if (!/^\d{11}$/.test(oib)) return;
      notify(message.id,'ready');
      respond({oib, english:document.documentElement.lang === 'en'});
    } else {
      notify(message.id,message.type,message.data);
      respond(true);
    }
  });
  document.documentElement.dataset.croledgerTrade='1';
}
