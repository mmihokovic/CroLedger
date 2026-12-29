// Read the page the owner chose in their browser. No fetch, form submission or cookie access.
const send = (type,data) => chrome.runtime.sendMessage({type,data});
const clean = node => node?.textContent?.replace(/\s+/g,' ').trim() ?? '';

async function prepare() {
  const form=document.querySelector('form#naprednaPretraga');
  const input=form?.querySelector('input[name="vlasnikOib"]');
  if (!input || form.method !== 'post' || form.action !== location.origin+'/pretraga' ||
      input.value || input.disabled || input.readOnly) {
    await send('failed');
    return;
  }
  const owner=await send('owner');
  if (!owner || input.value) return;
  if (!input.getClientRects().length) document.querySelector('a.naprednaLink')?.click();
  input.value=owner.oib;
  input.dispatchEvent(new Event('input',{bubbles:true}));
  input.dispatchEvent(new Event('change',{bubbles:true}));
  const guidance=document.createElement('p');
  guidance.textContent=owner.english ? 'CroLedger · Verify the owner OIB, search and open a trade.' :
    'CroLedger · Provjeri OIB vlasnika, pokreni pretragu i otvori željeni obrt.';
  form.prepend(guidance);
  input.focus();
}

function fields(title,allowed) {
  const groups=Array.from(document.querySelectorAll('.detaljiParagraph')).filter(node =>
    Array.from(node.children).some(child => clean(child) === title));
  if (groups.length !== 1) return [];
  const result=[];
  for (const row of groups[0].querySelectorAll('tr')) {
    for(let i=0;i<row.cells.length;i+=2) {
      const label=clean(row.cells[i]);
      if (allowed.includes(label)) result.push([label,clean(row.cells[i+1])]);
    }
  }
  return result;
}

async function offer() {
  if (!document.querySelector('.detaljiParagraph') || !await send('check')) return;
  const data={
    owner:fields('Vlasnik',['OIB:']),
    seat:fields('Obrt - sjedište',['MBO:','Naziv obrta:','Stanje obrta:','Početak obrta:',
      'Prestanak obrta:','Ulica:','Naselje:','Općina / grad:','Županija:']),
    activities:fields('Djelatnosti sjedišta',['Prema NKD 2025:','Prema NKD 2007:','Djelatnost:'])
  };
  const button=document.createElement('button');
  button.type='button';
  button.textContent='Prenesi u CroLedger na pregled / Review in CroLedger';
  button.style.cssText='display:block;margin:12px auto;padding:12px 20px;border:0;border-radius:8px;background:#006358;color:white;font:600 16px system-ui;cursor:pointer';
  button.addEventListener('click', async event => {
    if (!event.isTrusted) return;
    button.disabled=true;
    const ok=await send('result',data);
    button.textContent=ok ? 'Poslano na pregled / Sent for review' : 'Ponovi iz CroLedgera / Restart in CroLedger';
  });
  document.body.prepend(button);
}
if (location.origin === 'https://pretrazivac-obrta.gov.hr') {
  if (location.pathname === '/pretraga.htm') void prepare();
  if (location.pathname === '/detalji.htm') void offer();
}
