import { LimitsPanel } from './limits';
import { Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Api, decimalInput, invoiceExchangeRate, InvoiceExchangeRate, InvoiceRoute, InvoiceView, PaymentInput, RequestState } from './api';
import { InvoiceExchangeRateFields } from './invoice-exchange-rate';
import { Locale, Message } from './locale';
import { PaymentTable } from './payment-table';

interface SourceChoice { source:string; date:string; amount:string; description:string }
interface DocumentLink {
  id:string; kind:'credit'|'advance'|'refund'; document:string; evidence:string; date:string;
  amount:string; correction:string|null; creditId:string|null;
}
interface DocumentLinks {
  customerBalance:string; rows:DocumentLink[]; advances:SourceChoice[]; debits:SourceChoice[];
}

@Component({
  imports: [LimitsPanel, FormsModule, MatButtonModule, RouterLink, PaymentTable, InvoiceExchangeRateFields],
  templateUrl: './invoice-detail.html',
})
export class InvoiceDetail {
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly data = signal<InvoiceView | null>(null);
  readonly postedYear = signal<number | null>(null);
  readonly receipt = signal<PaymentInput | null>(null);
  readonly showCredit = signal(false);
  readonly today = this.api.session()?.today ?? '';
  readonly isCompany = computed(() => this.api.session()?.form === 'jdoo');
  reason = '';
  creditRate: InvoiceExchangeRate = { euroPerUnit: null, effectiveOn: null, evidence: null };

  readonly links = signal<DocumentLinks|null>(null);
  link = this.blankLink();

  blankLink(kind = 'credit') {
    return { id:crypto.randomUUID(), kind, source:'', amount:'', date:this.today,
      evidence:'', creditId:'', confirmed:false };
  }

  selectLink(kind:string) { this.link = this.blankLink(kind); }

  loadLinks(invoice:InvoiceView) {
    return this.state.run(async () => {
      const links = await this.api.get<DocumentLinks>('/invoices/'+invoice.summary.id+'/adjustments');
      if (this.data() === invoice) {
        this.selectLink('credit');
        this.links.set(links);
      }
    });
  }

  saveLink(invoice:InvoiceView, links:DocumentLinks) {
    return this.state.run(async () => {
      const path = '/invoices/'+invoice.summary.id+'/adjustments';
      const form = this.link;
      if (!form.confirmed) return;
      const chosen = (form.kind === 'refund' ? links.debits : links.advances).find(i => i.source === form.source);
      const next = form.kind === 'correct'
        ? await this.api.post<InvoiceView>(path+'/'+form.source+'/correct', { reason:form.evidence })
        : await this.api.post<InvoiceView>(path, { ...form, version:invoice.version, creditId:form.creditId || null,
            amount:form.kind === 'credit' ? decimalInput(form.amount) : chosen?.amount,
            date:form.kind === 'credit' ? form.date : chosen?.date });
      this.data.set(next);
      this.links.set(null);
      this.selectLink('credit');
      this.links.set(await this.api.get<DocumentLinks>(path));
    });
  }

  constructor() {
    inject(ActivatedRoute).paramMap.pipe(takeUntilDestroyed()).subscribe(params => {
      const id = params.get('id');
      if (id && id !== this.data()?.summary.id) {
        this.data.set(null);
        this.links.set(null);
        this.postedYear.set(null);
        this.receipt.set(null);
        this.showCredit.set(false);
        void this.state.run(async () => this.data.set(await this.api.get<InvoiceView>('/invoices/' + id)));
      }
    });
  }

  routeMessage(route: InvoiceRoute): Message { return route === 'unsupported' ? 'unsupportedInvoice' : route; }

  issue(invoice: InvoiceView): Promise<void> {
    return this.state.run(async () => this.data.set(
      await this.api.post<InvoiceView>('/invoices/' + invoice.summary.id + '/issue', { version: invoice.version, expectedNumber: invoice.proposedNumber })));
  }

  duplicate(invoice: InvoiceView, nextMonth: boolean): Promise<void> {
    return this.state.run(async () => {
      const draft = await this.api.post<InvoiceView>('/invoices/' + invoice.summary.id + '/duplicate?nextMonth=' + nextMonth);
      await this.router.navigate(['/invoices', draft.summary.id, 'edit']);
    });
  }

  startCredit(): void {
    this.reason = '';
    this.creditRate = { euroPerUnit: null, effectiveOn: null, evidence: null };
    this.showCredit.set(true);
  }

  credit(invoice: InvoiceView): Promise<void> {
    return this.state.run(async () => {
      const credit = await this.api.post<InvoiceView>('/invoices/' + invoice.summary.id + '/credit', {
        reason: this.reason, exchangeRate: invoiceExchangeRate(this.creditRate),
      });
      this.showCredit.set(false);
      this.reason = '';
      this.postedYear.set(null);
      this.data.set(credit);
      await this.router.navigate(['/invoices', credit.summary.id]);
    });
  }

  startReceipt(): void {
    this.state.error.set(null);
    this.receipt.set({
      id: crypto.randomUUID(), receivedOn: this.today, amount: '', euroPerUnit: null, rateDate: null,
      rateEvidence: null, bankReference: '', treatment: '', exclusionReason: null,
    });
  }

  record(invoice: InvoiceView, input: PaymentInput): Promise<void> {
    return this.state.run(async () => {
      const path = '/invoices/' + invoice.summary.id;
      await this.api.post(path + '/payments', {
        ...input, amount: decimalInput(input.amount),
        euroPerUnit: input.euroPerUnit ? decimalInput(input.euroPerUnit) : null,
      });
      this.links.set(null);
      this.postedYear.set(Number(input.receivedOn.slice(0, 4)));
      this.data.set(await this.api.get<InvoiceView>(path));
      this.receipt.set(null);
    });
  }
}
