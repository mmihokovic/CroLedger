import { Component, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { Api, Currency, decimalInput, RequestState } from './api';
import { Locale } from './locale';
import { regimes, TradePeriod } from './trade-profile';

interface Entry { id:string; on:string; side:string; reference:string; currency:Currency; amount:string;
  euroAmount:string; item:string|null; automatic:boolean; evidence:string; reversed:boolean }
interface Balance { document:{key:string; number:string; partner:string; currency:Currency; open:string; side:string};
  settled:string; remaining:string }
interface View { applied:boolean; source:string; profileVersion:number; packageVersion:number;
  booksFrom:string|null; vatFrom:string|null; advancesFrom:string|null; before:TradePeriod[]; after:TradePeriod[];
  blockers:string[]; balances:Balance[]; movements:Entry[]; flatEur:string; incomeEur:string; expenseEur:string;
  changed:boolean; evidence:string|null; actor:string|null }

@Component({
  imports:[RouterLink,FormsModule,MatButtonModule],
  templateUrl:'./conversion.html',
  styles:[`
    section { overflow-wrap:anywhere; margin-bottom:1rem }
    article { border-top:1px solid var(--line); padding-block:.8rem }
    article small { display:block }
    .form-grid,.check { margin-block:1rem }
    label,input,select { min-width:0 }
  `],
})
export class ConversionPage {
  private readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly year = Number(inject(ActivatedRoute).snapshot.paramMap.get('year'));
  readonly path = '/tax/limits/' + this.year + '/conversion';
  readonly view = signal<View|null>(null);
  readonly state = new RequestState();
  readonly regimes = regimes;
  private id = crypto.randomUUID();
  decision = '';
  confirmed = false;
  item = '';
  receipt = '';
  on = '';
  amount = '';
  currency:Currency = 'EUR';
  rate = '1';
  reference = '';
  evidence = '';
  undo:Entry|null = null;
  constructor() { this.load(); }
  load() { return this.state.run(() => this.fetch()); }
  private async fetch() {
    const v = await this.api.get<View>(this.path);
    this.id = crypto.randomUUID();
    this.confirmed = false;
    this.decision = this.item = this.reference = this.evidence = this.amount = this.on = '';
    this.choose(v);
    this.view.set(v);
  }
  selected(v:View) { return v.balances.find(b => b.document.key === this.item)?.document; }
  choose(v:View) {
    this.undo = null;
    this.receipt = '';
    this.currency = this.selected(v)?.currency ?? 'EUR';
    this.rate = this.currency === 'EUR' ? '1' : '';
  }
  save(v:View) {
    const entry = this.undo ?? v.movements.find(m => m.id === this.receipt);
    return this.state.run(async () => {
      await this.api.post(this.path + '/movements', { id:this.id, source:v.source, reference:this.reference,
        item:this.undo ? this.undo.item : this.item || null, receiptId:this.undo ? null : this.receipt || null,
        reverses:this.undo?.id ?? null, evidence:this.evidence, currency:entry?.currency ?? this.currency,
        amount:entry?.amount ?? decimalInput(this.amount), on:entry?.on ?? this.on,
        euroPerUnit:entry || this.currency === 'EUR' ? '1' : decimalInput(this.rate) });
      await this.fetch();
    });
  }
  apply(v:View) {
    return this.state.run(async () => {
      await this.api.post(this.path,{ id:this.id, profileVersion:v.profileVersion, packageVersion:v.packageVersion,
        source:v.source, booksFrom:v.booksFrom, vatFrom:v.vatFrom, confirmed:this.confirmed, evidence:this.decision });
      await this.fetch();
    });
  }
}
