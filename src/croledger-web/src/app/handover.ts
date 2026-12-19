import { Component, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { Api, Currency, decimalInput, RequestState } from './api';
import { Locale } from './locale';

type Item = { key: string; side: string; number: string; partner: string; issued: string; receivedOn: string | null; due: string | null;
  currency: Currency; original: string; paid: string; credits: string; evidence: string };
type Notes = { office: string; bank: string; pkk: string; assets: string; annual: string; coverage: string;
  customers: boolean; suppliers: boolean; boundary: boolean; items: Item[] };
type View = { year: number; cutoff: string | null; locked: boolean; demo: boolean; source: string;
  items: Item[]; previous: Notes | null; warnings: string[]; collected: string; boundary: string;
  advances: string; vat: boolean; projected: boolean; blocked: boolean;
  versions: { version: number; source: string; reviewed: boolean; savedAt: string; digest: string }[] };

@Component({
  imports: [FormsModule, RouterLink, MatButtonModule],
  templateUrl: './handover.html',
  styles: [`
    section, details { overflow-wrap: anywhere; }
    details { border-top: 1px solid var(--line); padding-block: .8rem; }
    summary { cursor:pointer; font-weight:600; }
    .form-grid { margin-block: 1rem; }
    label { min-width:0; }
    .check { margin-block:.85rem; }
    .actions { display:flex; flex-wrap:wrap; gap:.7rem; }
    .version { border-top:1px solid var(--line); padding-block:.7rem; }
    small { display:block; margin-top:.4rem; }
  `],
})
export class HandoverPage {
  private readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly year = Number(inject(ActivatedRoute).snapshot.paramMap.get('year'));
  readonly path = '/tax/limits/' + this.year + '/handover';
  readonly view = signal<View | null>(null);
  readonly state = new RequestState();
  readonly fields = [['office','hoOffice'],['bank','hoBank'],['pkk','hoPkk'],['coverage','hoCoverage'],
    ['assets','hoAssets'],['annual','hoAnnual']] as const;
  notes!: Notes;
  private id = crypto.randomUUID();
  constructor() { this.load(); }
  load() { return this.state.run(() => this.fetch()); }
  private async fetch() {
    const v = await this.api.get<View>(this.path);
    const old = v.previous;
    const same = v.versions[0]?.source === v.source;
    const items = v.items.map(item => (same && old?.items.find(i => i.key === item.key)) || item);
    this.notes = { office:'', bank:'', pkk:'', assets:'', annual:'', coverage:'', ...old,
      customers:false, suppliers:false, boundary:false, items:[...items, ...old?.items.filter(i => this.manual(i)) ?? []] };
    this.id = crypto.randomUUID();
    this.view.set(v);
  }
  manual(i: Item) { return i.key.startsWith('manual-'); }
  add(side: string) {
    this.notes.items.push({key:'manual-' + crypto.randomUUID(),side,number:'',partner:'',issued:'',receivedOn:null,due:null,
      currency:'EUR', original:'',paid:'0',credits:'0',evidence:''});
    this.reset();
  }
  reset() { this.notes.customers = this.notes.suppliers = this.notes.boundary = false; }
  open(r: Item) {
    const amount = Number(decimalInput(r.original)) - Number(decimalInput(r.paid)) - Number(decimalInput(r.credits));
    return Number.isFinite(amount) ? this.locale.money(amount.toFixed(2),r.currency) : '—';
  }
  validReceipt(i: Item, v: View) {
    return i.side !== 'out' || !!(i.receivedOn && v.cutoff && i.receivedOn >= i.issued && i.receivedOn < v.cutoff);
  }
  ready(v: View) {
    return !v.blocked && this.notes.items.every(i => this.validReceipt(i, v)) && this.notes.customers && this.notes.suppliers && this.notes.boundary &&
      this.fields.every(([key]) => this.notes[key].trim());
  }
  save(v: View, reviewed: boolean) {
    return this.state.run(async () => {
      const items = this.notes.items.map(i => ({...i, receivedOn: i.receivedOn || null, due: i.due || null, original: decimalInput(i.original),
        paid: decimalInput(i.paid), credits: decimalInput(i.credits)}));
      await this.api.post(this.path,{id:this.id, source:v.source, expectedVersion:v.versions[0]?.version ?? 0,
        notes:{...this.notes,items}, reviewed});
      await this.fetch();
    });
  }
}
