import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { Api, BankChoice, Customer, CustomerView, INVOICE_CURRENCIES, Page, RequestState } from './api';
import { Locale } from './locale';
import { RegistryLookup } from './registry-lookup';
import { RouterLink } from '@angular/router';

@Component({
  imports: [RegistryLookup, FormsModule, MatButtonModule, RouterLink],
  templateUrl: './customers.html',
})
export class CustomersPage {
  private readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly canImport = this.api.session()?.isAdmin;
  readonly currencies = INVOICE_CURRENCIES;
  readonly state = new RequestState();
  readonly data = signal<Page<CustomerView> | null>(null);
  readonly editor = signal<Customer | null>(null);
  readonly saved = signal(false);
  editingId: string | null = null;
  search = '';
  private appliedSearch = '';

  readonly banks = signal<BankChoice[]>([]);
  constructor() {
    void this.load(1, true);
    if (this.api.session()?.form==='obrt' && !this.api.session()?.isDemo)
      void this.api.get<BankChoice[]>('/payment-accounts').then(rows=>this.banks.set(rows)).catch(()=>this.state.error.set('bankChanged'));
  }

  load(page: number, apply = false): Promise<void> {
    return this.state.run(() => {
      if (apply) this.appliedSearch = this.search;
      return this.fetch(page);
    });
  }

  create(): void {
    this.editingId = null;
    this.saved.set(false);
    this.state.error.set(null);
    this.editor.set({
      name: '', address: '', billingCountry: 'HR', taxEstablishment: null, kind: 'unknown',
      businessIdentifier: null, vatIdentifier: null, currency: 'EUR', language: 'hr', paymentTermsDays: 30,
    });
  }

  edit(row: CustomerView): void {
    this.editingId = row.id;
    this.saved.set(false);
    this.state.error.set(null);
    this.editor.set({ ...row.details });
  }

  save(details: Customer): Promise<void> {
    return this.state.run(async () => {
      if (this.editingId) await this.api.put<CustomerView>('/customers/' + this.editingId, details);
      else await this.api.post<CustomerView>('/customers', details);
      this.editor.set(null);
      this.saved.set(true);
      await this.fetch(1);
    });
  }

  private async fetch(page: number): Promise<void> {
    this.data.set(await this.api.get<Page<CustomerView>>('/customers?' +
      new URLSearchParams({ page: page.toString(), search: this.appliedSearch })));
  }

  pageCount(result: Page<CustomerView>): number { return Math.ceil(result.total / result.pageSize); }
}
