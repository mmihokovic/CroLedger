import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import {
  Api, Currency, CustomerView, decimalInput, Draft, INVOICE_CURRENCIES, invoiceExchangeRate, InvoiceExchangeRate,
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

  constructor() {
    void this.state.run(async () => {
      const [profile, customerPage] = await Promise.all([
        this.api.get<Taxpayer | null>('/taxpayer'), this.api.get<Page<CustomerView>>('/customers'),
      ]);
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
        this.editor.set({ ...invoice.draft, gbpPaymentRoute: invoice.draft.gbpPaymentRoute ?? null });
      } else {
        this.editor.set({
          customerId: '', currency: profile?.currency ?? 'EUR', language: profile?.language ?? 'hr',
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
  }

  selectCurrency(draft: Draft, currency: Currency): void {
    if (currency === draft.currency) return;
    this.rate = { euroPerUnit: null, effectiveOn: null, evidence: null };
    this.accountingRate = { euroPerUnit: null, effectiveOn: null, evidence: null };
    draft.currency = currency;
    draft.gbpPaymentRoute = null;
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
