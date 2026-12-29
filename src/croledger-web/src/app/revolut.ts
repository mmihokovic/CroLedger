import { PriorPlan } from './prior-activity';
import { LimitsPanel } from './limits';
import { afterNextRender, Component, ElementRef, inject, Injector, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, decimalInput, RequestState } from './api';
import { attachment } from './company-fields';
import { Locale } from './locale';

interface Transaction {
  id: string;
  transactionId: string;
  receivedOn: string;
  type: string;
  description: string | null;
  reference: string | null;
  amountGbp: string;
  feeGbp: string;
  totalGbp: string | null;
  eligibleForMatch: boolean;
  remainingGbp: string|null;
  invoiceId: string | null;
  historicalInvoiceId: string | null;
}

interface PdfCredit {
  identity:string; account:string; day:string; amount:string; balance:string; description:string;
  page:number; overlap:boolean; confirmed?:boolean; receivedOn:string;
}
interface Invoice { historical:boolean; id: string; number: string; customer: string; issueDate: string; outstandingGbp: string; matchesReference: boolean }
interface StatementArchive { id:string; account:string; name:string; digest:string; actor:string; savedAt:string }
export interface Coverage {
  account:string; currency:string; openingCount:number; pending:number; unlinked:number; disputed:number;
  windows:{from:string|null; to:string|null; source:string; opening:string|null; closing:string|null}[];
  check:{opening:string|null; movement:string|null; expected:string|null; closing:string|null; difference:string|null;
    issues:{code:string; from:string|null; to:string|null}[]};
}
interface StatementPreview {
  from?:string; to?:string;
  digest:string; account:string; format:string; review:string; skipped:number; duplicates:number; linked:number; added:number;
  balances:{currency:string; opening:string|null; closing:string|null; in:string; out:string}[];
  rows:{status:string; line:{page:number; date:string; type:string; description:string; currency:string; net:string;
    amount:string|null; fee:string|null; bankId:string|null; reference:string|null; balance:string|null}}[];
}

interface BankItem {
  identity:string; account:string; refundInvoiceId:string|null; version:string|null; pair:string|null; kind:'review'|'customer'|'own'|'exchange'|null;
  evidence:string|null;
  line:{bankId:string; type:string; currency:string; date:string; description:string; amount:string; fee:string; net:string};
}
interface Quote { date:string; gbpPerEuro:string; euroPerGbp:string; evidence:string }

interface Share {
  receiptId:string; document:string; reference:string; amountGbp:string; euroAmount:string;
  rate:string; rateDate:string; evidence:string; selected?:boolean;
}
interface Allocation {
  applied:Share[]; remaining:string; manual:Share[]; invoices:(Invoice & {portion?:string})[];
}
interface AllocationForm extends Allocation {
  row:Transaction; id:string; rate:string; date:string; evidence:string; confirmed:boolean;
}

interface Match {
  transaction: Transaction;
  invoices: Invoice[];
  invoiceId: string;
  euroPerUnit: string;
  rateDate: string;
  rateEvidence: string;
  confirmedCustomerPayment: boolean;
}

@Component({
  imports: [LimitsPanel, FormsModule, MatButtonModule, RouterLink],
  templateUrl: './revolut.html',
  styles: [`
    article { border-top: 1px solid var(--line); padding-block: .7rem; }
    section,article,small { overflow-wrap: anywhere; min-width: 0; }
    small { display:block; margin-block:.3rem; }
    .check { margin-block:1rem; }
    label,input { min-width:0; max-width:100%; }
  `],
})
export class RevolutPage {
  private readonly api = inject(Api);
  private readonly injector = inject(Injector);
  private readonly matchHeading = viewChild<ElementRef<HTMLElement>>('matchHeading');
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly credits = signal<PdfCredit[]>([]);
  readonly rows = signal<Transaction[]>([]);
  readonly loadedYear = signal<number | null>(null);
  readonly match = signal<Match | null>(null);
  year = Number(this.api.session()?.today.slice(0, 4));
  file: File | null = null;
  account = 'Main';
  reviewed = false;
  readonly root = '/receipts/revolut';
  readonly report = signal<StatementPreview|null>(null);
  readonly archives = signal<StatementArchive[]>([]);
  from = '';
  to = '';
  coverageAccount = 'MAIN';
  coverageCurrency = 'GBP';
  readonly coverage = signal<Coverage|null>(null);
  reconcile() {
    return this.state.run(async () => {
      this.coverage.set(null);
      const query = new URLSearchParams({account:this.coverageAccount.trim(), currency:this.coverageCurrency});
      this.coverage.set(await this.api.get<Coverage>(this.root+'/coverage?'+query));
    });
  }
  private input?:{from:string|null; to:string|null; account:string; file:{name:string; content:string}};
  archived = false;
  archivePage = 1;
  offset = 0;
  filter = '';

  constructor() {
    const plan=inject(PriorPlan).current();
    if(plan.choice==='import'&&plan.statements&&plan.account.trim()){
      this.account=this.coverageAccount=plan.account.trim();
      this.coverageCurrency=plan.currency;
      // Use the actual statement dates, never the requested coverage range.
    }
    void this.state.run(async () => { await this.fetch(this.year); await this.history(1); });
  }

  load(): Promise<void> { return this.state.run(() => this.fetch(this.year)); }

  reset() {
    this.report.set(null);
    this.input = undefined;
    this.archived = this.reviewed = false;
    this.offset = 0;
    this.filter = '';
    this.state.error.set(null);
  }

  private async history(page:number) {
    this.archives.set(await this.api.get<StatementArchive[]>(this.root+'/archive?page='+page));
    this.archivePage = page;
  }
  more(page:number) { return this.state.run(() => this.history(page)); }

  show(id:string) {
    this.reset();
    return this.state.run(async () => {
      this.report.set(await this.api.get<StatementPreview>(this.root+'/archive/'+id));
      this.archived = true;
    });
  }

  preview() {
    this.reset();
    return this.state.run(async () => {
      this.input = {from:this.from || null, to:this.to || null, account:this.account.trim(), file:await attachment(this.file,'statementFile')};
      this.report.set(await this.api.post<StatementPreview>(this.root+'/preview',this.input));
    });
  }

  filtered(v:StatementPreview) { return v.rows.filter(r => !this.filter || r.status === this.filter); }

  importStatement() {
    return this.state.run(async () => {
      const v = this.report();
      if (!this.input || !this.reviewed || !v || this.archived) return;
      await this.api.post(this.root+'/confirm',{input:this.input, review:v.review, confirmed:true});
      this.coverage.set(null);
      this.coverageAccount = v.account;
      this.archived = true;
      this.input = undefined;
      const last = v.rows.filter(r => r.line.currency === 'GBP')
        .map(r => r.line.date).sort().at(-1);
      await this.fetch(last ? Number(last.slice(0,4)) : this.year);
      await this.history(1);
    });
  }

  promote(credit:PdfCredit) {
    return this.state.run(async () => {
      await this.api.post(this.root+'/pdf', {
        identity:credit.identity, receivedOn:credit.receivedOn, confirmed:credit.confirmed,
      });
      await this.fetch(Number(credit.receivedOn.slice(0,4)));
    });
  }

  difference(entry:Match) {
    const invoice = entry.invoices.find(i => i.id === entry.invoiceId);
    return invoice ? ((Math.round(Number(invoice.outstandingGbp)*100) -
      Math.round(Number(entry.transaction.amountGbp)*100))/100).toFixed(2) : '';
  }

  readonly items = signal<BankItem[]>([]);
  readonly quote = signal<Quote|null>(null);
  readonly kindLabels = {review:'bankInspect', customer:'bankClient', own:'bankOwn', exchange:'bankExchange'} as const;
  selected = '';
  kind: NonNullable<BankItem['kind']> = 'review';
  pair = '';
  proof = '';
  verified = false;

  item() { return this.items().find(i => i.identity === this.selected); }

  selectItem(id:string) {
    this.selected = id;
    this.state.error.set(null);
    const item = this.item();
    this.kind = item?.pair ? 'review' : item?.kind ?? 'review';
    this.proof = this.pair = '';
    this.verified = false;
  }

  candidates(current:BankItem) {
    return this.items().filter(i => !i.refundInvoiceId && !i.pair && (!i.kind || i.kind === 'review' || i.kind === this.kind) && i.identity !== current.identity &&
      (this.kind === 'exchange' ? current.line.bankId === i.line.bankId && i.line.type === 'EXCHANGE' :
        i.account !== current.account && i.line.currency === current.line.currency &&
        ['TRANSFER','TOPUP'].includes(i.line.type) && Number(i.line.amount) === -Number(current.line.amount)));
  }

  saveReview(item:BankItem) {
    return this.state.run(async () => {
      if (!this.verified || !this.proof.trim()) return;
      await this.api.post(this.root+'/review', {identity:item.identity, kind:this.kind, pair:this.pair || null,
        version:item.version, pairVersion:this.items().find(i => i.identity === this.pair)?.version ?? null,
        confirmed:true, evidence:this.proof});
      await this.fetch(this.loadedYear()!);
    });
  }

  suggest(entry:Match) {
    return this.state.run(async () => {
      this.quote.set(null);
      const q = await this.api.get<Quote>(this.root+'/hnb?date='+entry.rateDate);
      if (entry === this.match() && entry.rateDate === q.date) this.quote.set(q);
    });
  }

  useQuote(entry:Match, quote:Quote) {
    entry.euroPerUnit = quote.euroPerGbp;
    entry.rateEvidence = quote.evidence;
    entry.confirmedCustomerPayment = false;
    this.quote.set(null);
  }

  clearQuote(entry:Match) {
    this.quote.set(null);
    if (entry.rateEvidence.startsWith('HNB https://api.hnb.hr/')) entry.rateEvidence = '';
    entry.confirmedCustomerPayment = false;
  }

  readonly allocation = signal<AllocationForm|null>(null);

  openAllocation(row:Transaction) {
    return this.state.run(async () => {
      this.match.set(null);
      const data = await this.api.get<Allocation>(this.transactionPath(row)+'/allocations');
      const prior = data.applied[0];
      this.allocation.set({...data, row, id:crypto.randomUUID(), rate:prior?.rate ?? '',
        date:prior?.rateDate ?? row.receivedOn, evidence:prior?.evidence ?? '', confirmed:false});
    });
  }

  selectManual(form:AllocationForm, item:Share) {
    form.confirmed = false;
    if (item.selected && !form.applied.length && !form.manual.some(m => m !== item && m.selected)) {
      form.rate = item.rate;
      form.date = item.rateDate;
      form.evidence = item.evidence;
    }
  }

  parts(form:AllocationForm) {
    return [
      ...form.manual.filter(m => m.selected).map(m => ({target:m.receiptId, amount:m.amountGbp, existing:true})),
      ...form.invoices.filter(i => i.portion?.trim()).map(i => ({target:i.id, amount:i.portion!.trim().replace(',', '.'), existing:false})),
    ];
  }

  remaining(form:AllocationForm): string {
    function pennies(value:string) {
      const [whole, fraction=''] = value.split('.');
      return BigInt(whole)*100n + BigInt(fraction.padEnd(2,'0'));
    }
    let rest = pennies(form.remaining);
    for (const p of this.parts(form)) {
      if (!/^[0-9]{1,15}([.][0-9]{1,2})?$/.test(p.amount) || pennies(p.amount) <= 0n) return '—';
      rest -= pennies(p.amount);
    }
    if (rest < 0n) return '—';
    return String(rest/100n)+'.'+String(rest%100n).padStart(2,'0');
  }

  saveAllocation(form:AllocationForm) {
    return this.state.run(async () => {
      if (!form.confirmed || this.remaining(form) === '—' || !this.parts(form).length) return;
      await this.api.post(this.transactionPath(form.row)+'/allocations',{
        id:form.id, remaining:form.remaining, parts:this.parts(form), euroPerUnit:decimalInput(form.rate),
        rateDate:form.date, rateEvidence:form.evidence, confirmed:true,
      });
      this.allocation.set(null);
      await this.fetch(this.loadedYear()!);
    });
  }

  startMatch(transaction: Transaction): Promise<void> {
    return this.state.run(async () => {
      const invoices = await this.api.get<Invoice[]>(this.transactionPath(transaction) + '/invoices');
      this.quote.set(null);
      this.match.set({ transaction, invoices, invoiceId: '', euroPerUnit: '',
        rateDate: transaction.receivedOn, rateEvidence: '', confirmedCustomerPayment: false });
      afterNextRender({ write: () => this.matchHeading()?.nativeElement.focus() }, { injector: this.injector });
    });
  }

  saveMatch(match: Match): Promise<void> {
    return this.state.run(async () => {
      await this.api.post(this.transactionPath(match.transaction) + '/match', {
        invoiceId: match.invoiceId,
        euroPerUnit: decimalInput(match.euroPerUnit),
        rateDate: match.rateDate,
        rateEvidence: match.rateEvidence,
        confirmedCustomerPayment: match.confirmedCustomerPayment,
      });
      const year = this.loadedYear() ?? this.year;
      this.match.set(null);
      await this.fetch(year);
    });
  }

  private async fetch(year: number): Promise<void> {
    this.allocation.set(null);
    this.coverage.set(null);
    this.selectItem('');
    const [items, rows, credits] = await Promise.all([this.api.get<BankItem[]>(this.root+'/review/'+year),this.api.get<Transaction[]>(this.root+'/'+year),
      this.api.get<PdfCredit[]>(this.root+'/pdf/'+year)]);
    this.items.set(items);
    this.rows.set(rows);
    this.credits.set(credits.map(c => ({...c, receivedOn:c.day})));
    this.loadedYear.set(year);
    this.year = year;
  }

  private transactionPath(transaction: Transaction): string { return '/receipts/revolut/' + transaction.id; }
}
