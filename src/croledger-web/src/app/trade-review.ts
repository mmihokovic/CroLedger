import { validOwner } from './owner-oib';

export interface Activity { code: string; name: string; primary: boolean }
export type TradeReview = ReturnType<typeof reviewTrade>;

function requireData(condition: unknown): asserts condition {
  if (!condition) throw new Error('Invalid registry details');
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

export function reviewTrade(oib:string, owner:string[][], seat:string[][], rows:string[][]) {
  for (const group of [owner,seat,rows]) {
    requireData(Array.isArray(group) && group.length <= 512 && group.every(row =>
      Array.isArray(row) && row.length === 2 && row.every(value =>
        typeof value === 'string' && value.length <= 512 && ![...value].some(c => c.charCodeAt(0)<32))));
  }
  function field(rows: string[][], key: string, optional=false) {
    const found = rows.filter(([label]) => label === key);
    requireData(found.length <= 1 && (optional || found[0]?.[1]));
    return found[0]?.[1] ?? '';
  }
  requireData(validOwner(oib) && field(owner,'OIB:') === oib);

  const mbo=field(seat,'MBO:'), name=field(seat,'Naziv obrta:'), status=field(seat,'Stanje obrta:');
  requireData(/^\d{8}$/.test(mbo) && name.length <= 150 && status.length <= 60);
  const activities: Activity[] = [];
  let current = false;
  for (const [label,value] of rows) {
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
  return {mbo, name, status, street:field(seat,'Ulica:'), town:field(seat,'Naselje:'),
    municipality:field(seat,'Općina / grad:',true), county:field(seat,'Županija:',true),
    start, end, activities};
}
