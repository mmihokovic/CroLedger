import { Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Api, Currency, RequestState } from './api';
import { Locale } from './locale';

interface Entry {
  id:string; invoiceId:string|null; documentNumber:string; reference:string; description:string;
  receivedOn:string; currency:Currency; amount:string; euroPerUnit:string; euroAmount:string;
  included:boolean; rateDate:string|null; rateEvidence:string|null; exclusionReason:string|null;
  reversal:{reason:string;reference:string;recordedAt:string}|null;
}
interface Bank {
  archiveId:string|null; classification:string|null;
  line:{transactionId:string; statementSha256:string; receiptId:string|null; date:string; amountGbp:string;
    remainingGbp?:string; shares?:{receiptId:string;amountGbp:string;document:string}[]};
}
interface Trace {
  id:string; year:number; savedAt:string; receiptIds:string[]; cashEur:string; nonCashEur:string;
  cashDelta:string; nonCashDelta:string; book:{entries:Entry[];totalEur:string}|null;
  current:Entry[]; bank:Bank[]; history:{receipt:string;batch:string}[];
}

@Component({
  imports:[RouterLink],
  templateUrl:'./posd-trace.html',
  styles:['article {overflow-wrap:anywhere; margin-block:1rem} .selected {outline:2px solid currentColor}']
})
export class PosdTracePage {
  private readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly data = signal<Trace|null>(null);
  readonly focus = inject(ActivatedRoute).snapshot.queryParamMap.get('receipt');
  readonly groups = computed(() => {
    const d = this.data();
    if (!d) return [];
    const current = new Map(d.current.map(r=>[r.id,r]));
    const history = new Map(d.history.map(r=>[r.receipt,r.batch]));
    const banks = new Map<string,Bank>();
    for (const b of d.bank) {
      if (b.line.receiptId) banks.set(b.line.receiptId,b);
      for (const s of b.line.shares ?? []) banks.set(s.receiptId,b);
    }
    const ids = new Set(d.receiptIds);
    const entries = d.book?.entries ?? [];
    const groups = [{key:'traceIncluded',rows:entries.filter(e=>ids.has(e.id))},
      {key:'traceExcluded',rows:entries.filter(e=>!ids.has(e.id))}] as const;
    return groups.map(g=>({key:g.key,rows:g.rows.map(e=>({e,bank:banks.get(e.id),batch:history.get(e.id),
      reversal:current.get(e.id)?.reversal})).sort((a,b)=>Number(b.e.id===this.focus)-Number(a.e.id===this.focus))}));
  });
  readonly unmatched = computed(()=>this.data()?.bank.filter(b=>+(b.line.remainingGbp ?? (b.line.receiptId ? 0 : b.line.amountGbp))>0) ?? []);
  readonly later = computed(()=>{
    const d=this.data();
    const ids=new Set(d?.receiptIds);
    return d?.current.filter(e=>e.included && !ids.has(e.id)) ?? [];
  });
  constructor() {
    const params = inject(ActivatedRoute).snapshot.paramMap;
    const year = Number(params.get('year'));
    const id = encodeURIComponent(params.get('id') ?? '');
    void this.state.run(async()=>this.data.set(await this.api.get<Trace>('/tax/flat-rate/'+year+'/reports/'+id+'/trace')));
  }
}
