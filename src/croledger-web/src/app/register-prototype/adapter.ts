import { validOwner } from '../owner-oib';

export interface Match {
  id: number;
  mbo: string;
  name: string;
  status: string;
}
export interface Activity { code: string; name: string; primary: boolean }
export interface Details extends Match {
  street: string; town: string; municipality: string; county: string;
  start: string; end: string; activities: Activity[];
}
export type RegisterRequest = {
  method: 'GET' | 'POST';
  path: string;
  form?: URLSearchParams;
};
export type Transport = (request: RegisterRequest) => Promise<string>;

function requireData(condition: unknown): asserts condition {
  if (!condition) throw new Error('Invalid registry response');
}

// Never insert response nodes into the page. Only the offline fixture supplies HTML.
function fragment(source: string) {
  requireData(source.length > 0 && source.length <= 200_000);
  const template = document.createElement('template');
  template.innerHTML = source;
  return template.content;
}
function text(element?: Element) {
  return element?.textContent?.replace(/\s+/g,' ').trim() ?? '';
}

function matches(raw: string): Match[] {
  requireData(raw.length <= 200_000);
  const {aaData, iTotalRecords, iTotalDisplayRecords} = JSON.parse(raw);
  // A truncated page must never appear to be a single match.
  requireData(Array.isArray(aaData) && aaData.length === iTotalDisplayRecords &&
    Number.isSafeInteger(iTotalRecords) && iTotalRecords >= aaData.length);
  const ids = new Set<number>();
  const numbers = new Set<string>();
  return aaData.map((row: unknown) => {
    requireData(Array.isArray(row) && row.length === 6);
    const [id,,,number,name,status] = row;
    requireData(Number.isSafeInteger(id) && id > 0 && !ids.has(id) &&
      (Number.isSafeInteger(number) || typeof number === 'string') &&
      /^\d{8}$/.test(String(number)) && !numbers.has(String(number)) &&
      typeof name === 'string' && name.trim() && typeof status === 'string' && status.trim());
    ids.add(id);
    numbers.add(String(number));
    return {id, mbo:String(number), name:name.trim(), status:status.trim()} as Match;
  }).sort((a,b) => Number(b.status === 'U radu') - Number(a.status === 'U radu'));
}

function date(value: string) {
  if (!value || value === '-') return '';
  const parts = /^(\d{1,2})\.(\d{1,2})\.(\d{4})\.?$/.exec(value);
  requireData(parts);
  const [,day,month,year] = parts;
  const iso = [year, month.padStart(2,'0'), day.padStart(2,'0')].join('-');
  requireData(new Date(iso).toISOString().slice(0,10) === iso);
  return iso;
}

export function parseDetails(raw: string, match: Match, oib: string): Details {
  const page = fragment(raw);
  function section(title: string) {
    const sections = Array.from(page.querySelectorAll('.detaljiParagraph')).filter(node =>
      Array.from(node.children).some(child => text(child) === title));
    requireData(sections.length === 1);
    return Array.from(sections[0].querySelectorAll('tr')).map(row =>
      [text(row.cells[0]), text(row.cells[1])]);
  }
  function field(rows: string[][], key: string, optional=false) {
    const found = rows.filter(([label]) => label === key);
    requireData(found.length <= 1 && (optional || found[0]?.[1]));
    return found[0]?.[1] ?? '';
  }
  requireData(validOwner(oib) && field(section('Vlasnik'),'OIB:') === oib);
  const seat = section('Obrt - sjedište');
  requireData(field(seat,'MBO:') === match.mbo && field(seat,'Naziv obrta:') === match.name &&
    field(seat,'Stanje obrta:') === match.status);
  const activities: Activity[] = [];
  let current = false;
  for (const [label,value] of section('Djelatnosti sjedišta')) {
    if (label.startsWith('Prema NKD')) current = label === 'Prema NKD 2025:';
    if (!current || label !== 'Djelatnost:') continue;
    const parts = /^(\d{2}(?:\.\d+)+)\s*[-–]\s*(.+)$/.exec(value);
    requireData(parts && !activities.some(a => a.code === parts[1]));
    const marker = /\s*\(pretežita djelatnost\)$/i;
    activities.push({code:parts[1], name:parts[2].replace(marker,''), primary:marker.test(parts[2])});
  }
  requireData(activities.length && activities.filter(a => a.primary).length <= 1);
  const start = date(field(seat,'Početak obrta:',true));
  const end = date(field(seat,'Prestanak obrta:',true));
  requireData(!end || !start || end >= start);
  return {...match, street:field(seat,'Ulica:'), town:field(seat,'Naselje:'),
    municipality:field(seat,'Općina / grad:',true), county:field(seat,'Županija:',true),
    start, end, activities};
}

// Model the observed steps, not a complete or authorised live query contract.
export class RegisterAdapter {
  constructor(private readonly request: Transport) {}

  async search(oib: string) {
    requireData(validOwner(oib));
    const page = fragment(await this.request({method:'GET',path:'/pretraga.htm'}));
    requireData(page.querySelector('form [name="vlasnikOib"]'));
    const form = new URLSearchParams({napredna:'1',vlasnikOib:oib});
    const result = fragment(await this.request({method:'POST',path:'/pretraga',form}));
    const tokens = result.querySelectorAll<HTMLInputElement>('input[type="hidden"][name="searchParam"]');
    requireData(tokens.length === 1 && tokens[0].value.trim());
    return matches(await this.request({method:'POST',path:'/pretraga?izvrsiDohvat',
      form:new URLSearchParams({searchParam:tokens[0].value,iDisplayStart:'0',iDisplayLength:'10',sEcho:'1'})}));
  }

  async details(oib: string, match: Match) {
    requireData(validOwner(oib) && Number.isSafeInteger(match.id) && match.id > 0);
    const page = await this.request({method:'GET',path:`/detalji.htm?id=${match.id}`});
    return parseDetails(page,match,oib);
  }
}
