import { Component, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { Api, decimalInput, RequestState } from './api';
import { attachment } from './company-fields';
import { Locale } from './locale';

interface Row { identity:string; section:string; data:{number?:string; issueDate?:string; date?:string; account?:string;
  customer?:string; currency:string; total?:string; amount?:string; sourceFile:string; sourceLocation?:string} }
interface Settlement { on:string; amount:string; evidence:string }
interface Adjustment { identity:string; missingReason:string; settlements:Settlement[] }
interface Receipt { id:string; cutover:string; actor:string; savedAt:string; adjustments:Adjustment[];
  next:string|null; reversedAt:string|null; reversedBy:string|null; reversalReason:string|null }
interface View { batchId:string; source:string; today:string; rows:Row[]; blockers:string[]; results:Receipt[];
  links:{identity:string; id:string; name:string; size:number; digest:string}[];
  numbering:{mapped:string|null; year:number; series:string; previous:number; choices:{suffix:string; last:number; next:string}[]} }

@Component({
  imports:[RouterLink,FormsModule,MatButtonModule],
  templateUrl:'./transfer.html',
  styles:[`
    section,article { overflow-wrap:anywhere; margin-block:1rem }
    article { border-top:1px solid var(--line); padding-top:1rem }
    small,article a { display:block }
    input,select,label { min-width:0; max-width:100% }
    .form-grid,.check { margin-block:.8rem }
    h3 { margin:.5rem 0 }
  `],
})
export class TransferPage {
  private readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly path = '/imports/' + inject(ActivatedRoute).snapshot.paramMap.get('id');
  readonly view = signal<View|null>(null);
  id = crypto.randomUUID();
  cutover = '';
  edits:Adjustment[] = [];
  selected:boolean[] = [];
  file:File|null = null;
  suffix:string|null = null;
  confirmSeries = false;
  confirmed = false;
  reviewing = false;
  active?:Receipt;
  reason = '';
  confirmReverse = false;
  reverse() {
    return this.state.run(async () => {
      await this.api.post(this.path + '/reverse',{id:this.id, applicationId:this.active?.id,
        reason:this.reason, confirmed:this.confirmReverse});
      await this.fetch();
    });
  }

  constructor() { this.load(); }
  load() { return this.state.run(() => this.fetch()); }
  private async fetch(preserve = false) {
    const v = await this.api.get<View>(this.path + '/transfer');
    this.active = v.results.find(r => !r.reversedAt);
    if (!preserve || this.active) {
      this.cutover = this.active?.cutover ?? v.rows.find(r => r.section === 'openingBalances')?.data.date ?? v.today;
      this.edits = v.rows.map(r => this.active?.adjustments.find(a => a.identity === r.identity)
        ?? {identity:r.identity,missingReason:'',settlements:[]});
      this.suffix = null;
    }
    this.selected = v.rows.map(() => false);
    this.file = null;
    this.reason = '';
    this.confirmReverse = false;
    this.id = crypto.randomUUID();
    this.edit();
    this.view.set(v);
  }
  edit() { this.reviewing = this.confirmed = this.confirmSeries = false; }
  links(v:View,row:Row) { return v.links.filter(l => l.identity === row.identity); }
  upload(v:View) {
    return this.state.run(async () => {
      const file = await attachment(this.file,'transferFile');
      await this.api.post(this.path + '/documents',{file,identities:v.rows.filter((_,i) => this.selected[i]).map(r => r.identity)});
      await this.fetch(true);
    });
  }
  cents(raw:string) {
    const amount = decimalInput(raw);
    if (!/^\d{1,13}(\.\d{1,2})?$/.test(amount)) return NaN;
    const [whole,fraction=''] = amount.split('.');
    return Number(whole)*100 + Number(fraction.padEnd(2,'0'));
  }
  remaining(row:Row,a:Adjustment) {
    return this.cents(row.data.total ?? '0') - a.settlements.reduce((n,s) => n + this.cents(s.amount),0);
  }
  needsSeries(v:View) {
    const n = v.numbering;
    return this.suffix === null && n.choices.some(c => c.suffix === (n.mapped ?? '') && c.last > n.previous);
  }
  ready(v:View) {
    return !v.blockers.length && !this.needsSeries(v) && this.cutover >= '2000-01-01' && this.cutover <= v.today &&
      v.rows.every((row,i) => {
        const a = this.edits[i];
        if (!this.links(v,row).length && !a.missingReason.trim()) return false;
        if (row.section === 'openingBalances') return row.data.date === this.cutover;
        return !!row.data.issueDate && row.data.issueDate < this.cutover && this.remaining(row,a) >= 0 &&
          a.settlements.every(s => s.on >= row.data.issueDate! && s.on < this.cutover && this.cents(s.amount)>0 && s.evidence.trim());
      });
  }
  apply(v:View) {
    return this.state.run(async () => {
      const adjustments = this.edits.map(a => ({...a,settlements:a.settlements.map(s => ({...s,amount:decimalInput(s.amount)}))}));
      await this.api.post(this.path+'/apply',{id:this.id, source:v.source, cutover:this.cutover, adjustments,
        suffix:this.suffix, confirmSeries:this.confirmSeries, confirmed:this.confirmed});
      await this.fetch();
    });
  }
}
