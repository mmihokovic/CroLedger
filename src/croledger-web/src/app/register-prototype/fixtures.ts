import type { Transport } from './adapter';

export const examples = {
  multiple:'00000000010', single:'00000000028', empty:'00000000036',
  blocked:'00000000044', mismatch:'00000000052', partial:'00000000069',
};

const active = [71,501,'1.',12345678,'Potez, obrt za dizajn','U radu'];
const closed = [83,502,'2.',12345679,'Potez, obrt za tisak','Odjava'];
const token = 'sample-search';
const unavailable = '<html><body>Request rejected</body></html>';

function details(oib:string, previous:boolean) {
  const [,,,number,name,status] = previous ? closed : active;
  const owner = oib === examples.mismatch ? examples.multiple : oib;
  const activities = previous ? ['18.12.0 - Ostalo tiskanje (pretežita djelatnost)'] : [
    '74.20.0 - Fotografske djelatnosti',
    '74.12.0 - Djelatnosti grafičkog dizajna (pretežita djelatnost)',
    '62.10.9 - Ostalo računalno programiranje',
    '95.10.0.01 - Popravak računala',
  ];
  return `<div class="detaljiParagraph"><div class="detaljiParagraphTitle">Vlasnik</div>
    <table><tr><td>OIB:</td><td>${owner}</td></tr></table></div>
    <div class="detaljiParagraph"><div class="detaljiParagraphTitle">Obrt - sjedište</div>
    <table>
      <tr><td>Naziv obrta:</td><td>${name}</td></tr>
      <tr><td>Stanje obrta:</td><td>${status}</td></tr>
      <tr><td>Broj reg. uloška:</td><td>45678</td></tr>
      <tr><td>MBO:</td><td>${number}</td></tr>
      <tr><td>Početak obrta:</td><td>${previous ? '08.04.2019' : '03.03.2025'}</td></tr>
      <tr><td>Prestanak obrta:</td><td>${previous ? '31.12.2024' : ''}</td></tr>
      <tr><td>Ulica:</td><td>Primjerna ulica ${previous ? '9' : '12'}</td></tr>
      <tr><td>Naselje:</td><td>Zagreb</td></tr>
      <tr><td>Općina / grad:</td><td>Grad Zagreb</td></tr>
      <tr><td>Županija:</td><td>Grad Zagreb</td></tr>
    </table></div>
    <div class="detaljiParagraph"><span>Djelatnosti sjedišta</span>
      <div><table>
        <tr><td>Prema NKD 2025:</td></tr>
        ${activities.map(a => `<tr><td>Djelatnost:</td><td>${a}</td></tr>`).join('')}
        <tr><td>OIB:</td><td>00000000036</td></tr>
        <tr><td>Prema NKD 2007:</td></tr>
        <tr><td>Djelatnost:</td><td>74.10 - Specijalizirane dizajnerske djelatnosti</td></tr>
      </table></div></div>`;
}

// Per-search simulation. No HTTP client, persistent state or external identifiers.
export function simulation(): Transport {
  let owner = '';
  return async ({method,path,form}) => {
    await new Promise(resolve => setTimeout(resolve,100));
    if (method === 'GET' && path === '/pretraga.htm')
      return '<form method="post"><input name="vlasnikOib"></form>';
    if (method === 'POST' && path === '/pretraga' && form?.get('napredna') === '1') {
      owner = form.get('vlasnikOib') ?? '';
      if (!Object.values(examples).includes(owner)) throw new Error('Sample identifiers only');
      return `<input type="hidden" name="searchParam" value="${token}">`;
    }
    if (method === 'POST' && path === '/pretraga?izvrsiDohvat' && owner && form?.get('searchParam') === token) {
      const rows = owner === examples.multiple ? [closed,active] : owner === examples.empty ? [] : [active];
      const count = owner === examples.partial ? 2 : rows.length;
      return JSON.stringify({sEcho:1,iTotalDisplayRecords:count,iTotalRecords:count,aaData:rows});
    }
    if (method === 'GET' && owner && path === `/detalji.htm?id=${active[0]}`)
      return owner === examples.blocked ? unavailable : details(owner,false);
    if (method === 'GET' && owner === examples.multiple && path === `/detalji.htm?id=${closed[0]}`)
      return details(owner,true);
    throw new Error('Unexpected simulated request');
  };
}
