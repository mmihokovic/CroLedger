import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  Api, BankChoice, Currency, CustomerView, decimalInput, Draft, INVOICE_CURRENCIES, invoiceExchangeRate, InvoiceExchangeRate,
  InvoiceView, Line, Page, RequestState, Taxpayer,
} from './api';
import { InvoiceExchangeRateFields } from './invoice-exchange-rate';
import { Locale } from './locale';

function emptyLine(): Line {
  return { description: '', unit: '', quantity: '1', unitPrice: '', discountPercent: '0' };
}

@Component({
  imports: [FormsModule, MatButtonModule, RouterLink, InvoiceExchangeRateFields],
  templateUrl: './invoice-editor.html',
})
export class InvoiceEditor {
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  readonly locale = inject(Locale);
  readonly currencies = INVOICE_CURRENCIES;
  readonly today = this.api.session()?.today ?? null;
  readonly state = new RequestState();
  readonly id = inject(ActivatedRoute).snapshot.paramMap.get('id');
  readonly editor = signal<Draft | null>(null);
  readonly customers = signal<CustomerView[]>([]);
  readonly profile = signal<Taxpayer | null>(null);
  readonly isCompany = computed(() => this.api.session()?.form === 'jdoo');
  private version: number | null = null;
  customerSearch = '';
  rate: InvoiceExchangeRate = { euroPerUnit: null, effectiveOn: null, evidence: null };
  accountingRate: InvoiceExchangeRate = { euroPerUnit: null, effectiveOn: null, evidence: null };

  readonly banks = signal<BankChoice[]>([]);
  private customDue = false;
  dateAfter(days:number) {
    const date=new Date(this.today+'T00:00:00Z');
    date.setUTCDate(date.getUTCDate()+days);
    return date.toISOString().slice(0,10);
  }
  setDue(draft:Draft,date:string) {
    this.customDue=true;
    draft.dueDate=date;
  }
  account(draft:Draft) {
    return this.banks().find(b=>b.currency===draft.currency && b.id===draft.paymentAccount);
  }
  pick(draft:Draft,id?:string|null) {
    const customer=this.customers().find(c=>c.id===draft.customerId)?.details;
    const preferred=draft.currency==='GBP'?customer?.gbpAccount:draft.currency==='EUR'?customer?.eurAccount:null;
    draft.paymentAccount=id ?? preferred ?? this.banks().find(b=>b.currency===draft.currency && b.primary)?.id ?? null;
    const bank=this.account(draft);
    draft.gbpPaymentRoute=bank?.local && !bank.swift?'local':bank?.swift && !bank.local?'swift':null;
  }
  constructor() {
    void this.state.run(async () => {
      const [profile, customerPage] = await Promise.all([
        this.api.get<Taxpayer | null>('/taxpayer'), this.api.get<Page<CustomerView>>('/customers'),
      ]);
      if (!this.isCompany() && !this.api.session()?.isDemo)
        this.banks.set(await this.api.get<BankChoice[]>('/payment-accounts'));
      this.profile.set(profile);
      this.customers.set(customerPage.items);
      if (this.id) {
        const invoice = await this.api.get<InvoiceView>('/invoices/' + this.id);
        if (invoice.summary.status !== 'draft') {
          await this.router.navigate(['/invoices', this.id]);
          return;
        }
        this.version = invoice.version;
        await this.keepSelected(invoice.draft.customerId, customerPage.items);
        if (invoice.draft.exchangeRate) this.rate = { ...invoice.draft.exchangeRate };
        if (invoice.draft.accountingRate) this.accountingRate = { ...invoice.draft.accountingRate };
        this.customDue=!!invoice.draft.dueDate;
        invoice.draft.dueDate ??= this.dateAfter(invoice.draft.paymentTermsDays);
        if (!invoice.draft.paymentAccount && this.banks().length) {
          const route=invoice.draft.gbpPaymentRoute;
          this.pick(invoice.draft);
          if (route) invoice.draft.gbpPaymentRoute=route;
        }
        this.editor.set({ ...invoice.draft, gbpPaymentRoute: invoice.draft.gbpPaymentRoute ?? null });
      } else {
        this.editor.set({
          dueDate:this.dateAfter(profile?.paymentTermsDays ?? 30), customerId: '', currency: profile?.currency ?? 'EUR', language: profile?.language ?? 'hr',
          serviceDate: this.api.session()?.today ?? '', paymentTermsDays: profile?.paymentTermsDays ?? 30,
          vatScope: 'unknown', serviceRecipientCountry: null, generalRuleServices: false,
          vatTreatment: 'unconfirmed', exchangeRate: null, legalNote: null, lines: [emptyLine()], gbpPaymentRoute: null,
        });
      }
    });
  }

  searchCustomers(customerId: string): Promise<void> {
    return this.state.run(async () => {
      const page = await this.api.get<Page<CustomerView>>('/customers?' +
        new URLSearchParams({ search: this.customerSearch }));
      await this.keepSelected(customerId, page.items);
    });
  }

  private async keepSelected(customerId: string, rows: CustomerView[]): Promise<void> {
    if (customerId && !rows.some(row => row.id === customerId)) {
      rows = [await this.api.get<CustomerView>('/customers/' + customerId), ...rows];
    }
    this.customers.set(rows);
  }

  selectCustomer(draft: Draft, customerId: string): void {
    const customer = this.customers().find(row => row.id === customerId)?.details;
    this.rate = { euroPerUnit: null, effectiveOn: null, evidence: null };
    this.accountingRate = { euroPerUnit: null, effectiveOn: null, evidence: null };
    this.editor.set({
      ...draft, customerId, currency: customer?.currency ?? draft.currency, language: customer?.language ?? draft.language,
      paymentTermsDays: customer?.paymentTermsDays ?? draft.paymentTermsDays, serviceRecipientCountry: null,
      vatScope: 'unknown', generalRuleServices: false, vatTreatment: 'unconfirmed', exchangeRate: null, legalNote: null,
      accountingRate: null, vatVerification: null, gbpPaymentRoute: null,
    });
    const updated=this.editor()!;
    if (!this.customDue) updated.dueDate=this.dateAfter(updated.paymentTermsDays);
    this.pick(updated);
  }

  selectCurrency(draft: Draft, currency: Currency): void {
    if (currency === draft.currency) return;
    this.rate = { euroPerUnit: null, effectiveOn: null, evidence: null };
    this.accountingRate = { euroPerUnit: null, effectiveOn: null, evidence: null };
    draft.currency = currency;
    this.pick(draft);
  }

  selectRecipientCountry(draft: Draft, value: string | null): void {
    const country = value?.trim().toUpperCase() ?? '';
    if ((draft.serviceRecipientCountry ?? '') === country) return;
    draft.serviceRecipientCountry = country || null;
    draft.generalRuleServices = false;
    draft.vatTreatment = 'unconfirmed';
    draft.vatVerification = null;
  }

  addLine(draft: Draft): void {
    if (draft.lines.length < 100) this.editor.set({ ...draft, lines: [...draft.lines, emptyLine()] });
  }

  removeLine(draft: Draft, index: number): void {
    if (draft.lines.length > 1) this.editor.set({ ...draft, lines: draft.lines.filter((_, position) => position !== index) });
  }

  save(draft: Draft): Promise<void> {
    return this.state.run(async () => {
      if (draft.paymentAccount && !this.account(draft)) { this.state.error.set('bankChanged'); return; }
      if (!draft.dueDate || draft.dueDate <= (this.today ?? '')) { this.state.error.set('futureDue'); return; }
      const input: Draft = {
        ...draft,
        exchangeRate: draft.currency === 'EUR' ? null : invoiceExchangeRate(this.rate),
        accountingRate: this.isCompany() && draft.currency !== 'EUR' ? invoiceExchangeRate(this.accountingRate) : null,
        lines: draft.lines.map(line => ({
          ...line, quantity: decimalInput(line.quantity), unitPrice: decimalInput(line.unitPrice),
          discountPercent: decimalInput(line.discountPercent),
        })),
      };
      const invoice = this.id
        ? await this.api.put<InvoiceView>('/invoices/' + this.id, { version: this.version, draft: input })
        : await this.api.post<InvoiceView>('/invoices', input);
      await this.router.navigate(['/invoices', invoice.summary.id]);
    });
  }
}
