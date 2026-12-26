import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, decimalInput, RequestState } from './api';
import { Locale, Message } from './locale';
import type { Filer } from './flat-rate-tax';
import type { TradeYear } from './trade-profile';

interface Entry {
  id: string; documentNumber: string; receivedOn: string; description: string; reference: string;
  amount: string; currency: string; euroAmount: string; rateDate: string | null; euroPerUnit: string;
  rateEvidence: string | null; exclusionReason: string | null; treatment: string; invoiceId: string | null;
  reversal: { reference: string; reason: string } | null;
}
interface Prior {
  id:string; on:string; amount:string; evidence:string; candidates:string[];
}
interface Review {
  priorReceipts: Record<string,string>;
  filer: Filer; units: { name: string; address: string }[];
  assignments: Record<string, number>; bankNotes: Record<string, string>;
  bankEur: string | null; cashEur: string | null; pkkEur: string | null; domesticEur: string | null;
  vatChangeOn: string | null; bankEvidence: string; pkkEvidence: string; vatEvidence: string;
  reportId: string | null; importResult: string; checkResult: string; portalEvidence: string;
  joint: { registration: string; email: string; partners: { name: string; oib: string; share: string }[] } | null;
}
interface View {
  reconciliation: { linkedEur:string; otherNonCashEur:string; reports:{
    id:string; cashDelta:string; nonCashDelta:string; advancesDelta:string; onlyBook:string[]; onlyReport:string[];
  }[] };
  data: {
    imported?: { id:string; number:string; issued:string; customer:string; currency:'EUR'|'GBP'|'USD'; total:string;
      openingPaid:string; open:string; receipts:string[]; prior:Prior[] }[];
    electronic: { id: string; document: { number: string } }[];
    sales: { sale: { id: string }; number: string }[];
    oib: string; book: { totalEur: string; cashEur: string; nonCashEur: string; entries: Entry[] };
    tax: { profile: TradeYear; reports: { id: string; filer: Filer; savedAt: string;
      preview: { facts: { cashEur: string; nonCashEur: string; paidTaxEur: string }; receiptIds: string[] } }[] };
    advances: { paidEur: string; quarters: { number: number; payments: {
      id: string; amountEur: string; pkkReference: string; correction: { reason: string } | null }[] }[] };
    bank: { id: string; date: string; transactionId: string; description: string; reference: string;
      amountGbp: string; receiptId: string | null; shares?: { receiptId:string; amountGbp:string }[]; remainingGbp?:string }[];
    invoices: { id: string; number: string; issuedOn: string; customer: string; currency: string;
      total: string; paid: string; originalId: string | null;
      adjustments?: {id:string; kind:string; document:string; date:string; amount:string}[] }[];
  };
  source: string; review: Review | null; issues: { code: string; difference: string | null; item: string | null }[];
  history: { version: number; action: string; savedAt: string; actor: string; reason: string; sha256: string | null }[];
  limitExceededOn: string | null; booksFrom: string | null; reviewed: boolean; locked: boolean; demo: boolean;
}

@Component({
  imports: [FormsModule, MatButtonModule, RouterLink],
  templateUrl: './year-close.html',
  styles: [`
    fieldset { border: 0; min-width: 0; padding: 0; margin: 0; }
    section, details, fieldset { overflow-wrap: anywhere; }
    .line { display: flex; flex-wrap: wrap; align-items: center; gap: .75rem; border-top: 1px solid var(--line); padding-block: .65rem; }
    .line > * { min-width: 0; max-width: 100%; }
    .line label { flex: 1 1 10rem; }
    .line small { display: block; }
    .line:target, p:target { background: #fdf2d4; color: #172f39; }
    .actions { margin-block: 1rem; }
    h3 { margin-top: 1.4rem; }
    .sum { font-size: 1.12rem; font-weight: 650; }
    .warning { color: #964012; }
  `],
})
export class YearClosePage {
  private readonly api = inject(Api);
  readonly path = '/tax/close/2026';
  fiscalLink(data: View['data'], id: string | null) {
    const sale = data.sales.find(s => s.sale.id === id);
    if (sale) return { url: '/domestic/sales', params: { sale: id }, number: sale.number };
    return { url: '/domestic', params: { invoice: id }, number: data.electronic.find(e => e.id === id)?.document.number };
  }
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly view = signal<View | null>(null);
  readonly fields: [keyof Filer, Message][] = [
    ['firstName','posdFirstName'], ['lastName','posdLastName'], ['town','posdTown'], ['street','posdStreet'],
    ['houseNumber','posdHouseNumber'], ['activityName','posdActivityName'], ['activityCode','posdActivityCode'],
    ['activityAddress','posdActivityAddress'],
  ];
  readonly totals = [['bankEur','closeBank'], ['cashEur','closeTill'], ['pkkEur','closePaid'], ['domesticEur','closeVat']] as const;
  readonly outcomes = [['importResult','Uvezi'], ['checkResult','Provjeri']] as const;
  readonly targets: Record<string, string> = { bankDelta: 'bankEur', cashDelta: 'cashEur', pkkDelta: 'pkkEur',
    reportNeeded: 'reports', vatDateNeeded: 'vatChangeOn', vatRegime: 'vatChangeOn', portalFailed: 'portal',
    reviewEvidence: 'bankEvidence' };
  readonly actions: Record<string, Message> = { review: 'closeReview', close: 'closeLock', reopen: 'closeReopen' };
  review!: Review;
  entries = new Map<string,Entry>();
  invoiceReceipts = new Map<string,Entry[]>();
  readonly differences = [['kprCash','cashDelta'],['kprNonCash','nonCashDelta'],['advances','advancesDelta']] as const;
  comparison(v:View) { return v.reconciliation.reports.find(r => r.id === this.review.reportId); }
  reason = '';
  dirty = false;
  constructor() { void this.state.run(() => this.reload()); }

  private async reload(): Promise<void> {
    const v = await this.api.get<View>(this.path);
    const report = v.data.tax.reports[0];
    const filer = report?.filer ?? { firstName: '', lastName: '', town: '', street: '', houseNumber: '',
      activityName: '', activityCode: '', activityAddress: '' };
    this.review = v.review ? structuredClone(v.review) : {
      filer: { ...filer }, units: [{ name: filer.activityName, address: filer.activityAddress }],
      priorReceipts: {}, assignments: {}, bankNotes: {}, bankEur: null, cashEur: null, pkkEur: null, domesticEur: null,
      vatChangeOn: null, bankEvidence: '', pkkEvidence: '', vatEvidence: '', reportId: report?.id ?? null,
      importResult: 'pending', checkResult: 'pending', portalEvidence: '', joint: null,
    };
    this.entries = new Map(v.data.book.entries.map(e => [e.id, e]));
    this.invoiceReceipts.clear();
    for (const e of this.entries.values()) {
      if (!e.invoiceId) continue;
      const rows = this.invoiceReceipts.get(e.invoiceId) ?? [];
      rows.push(e);
      this.invoiceReceipts.set(e.invoiceId, rows);
    }
    const saved = this.review.priorReceipts ?? {};
    this.review.priorReceipts = {};
    for (const h of v.data.imported ?? []) {
      for (const p of h.prior) {
        if (p.candidates.includes(saved[p.id])) this.review.priorReceipts[p.id] = saved[p.id];
      }
    }
    if (v.data.tax.profile.periods.some(p => p.joint && (p.state === 'active' || p.state === 'seasonal'))) {
      this.review.joint ??= { registration: '', email: '', partners: [
        { name: '', oib: v.data.oib, share: '' }, { name: '', oib: '', share: '' }] };
    } else this.review.joint = null;
    this.reason = '';
    this.dirty = false;
    this.view.set(v);
  }

  canSplit(v: View): boolean { return !v.issues.some(i => i.code === 'missingUnit'); }
  amount(s: string | null): number { return Number(decimalInput(s ?? '')); }
  resetChecks(): void {
    Object.assign(this.review, { importResult: 'pending', checkResult: 'pending', portalEvidence: '' });
    this.dirty = true;
  }
  removeUnit(index: number): void {
    this.review.units.splice(index, 1);
    this.review.assignments = {};
    this.dirty = true;
  }
  submit(v: View, action: string): Promise<void> {
    return this.state.run(async () => {
      const review = structuredClone(this.review);
      for (const [k] of this.totals) review[k] = decimalInput(review[k] ?? '') || null;
      review.vatChangeOn ||= null;
      for (const p of review.joint?.partners ?? []) p.share = decimalInput(p.share);
      for (const key of Object.keys(review.priorReceipts)) {
        if (!review.priorReceipts[key]) delete review.priorReceipts[key];
      }
      for (const key of Object.keys(review.bankNotes)) {
        if (!review.bankNotes[key].trim() || !v.data.bank.some(b => key === b.id && !b.receiptId)) delete review.bankNotes[key];
      }
      await this.api.post(this.path, { id: crypto.randomUUID(), version: v.history[0]?.version ?? 0,
        source: v.source, action, review: action === 'review' ? review : null, reason: this.reason || null });
      await this.reload();
      window.scrollTo(0, 0);
    });
  }
}
