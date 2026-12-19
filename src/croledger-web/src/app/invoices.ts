import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, InvoiceStatus, InvoiceSummary, Page, RequestState } from './api';
import { Locale } from './locale';

@Component({
  imports: [FormsModule, RouterLink, MatButtonModule],
  template: `
    <div class="page-head">
      <h1>{{ locale.t('invoices') }}</h1>
      <div class="actions">
        @if (trade) { <a mat-stroked-button routerLink="/domestic">{{ locale.t('domesticTitle') }}</a> }
        <a mat-stroked-button [href]="exportUrl()">{{ locale.t('csv') }}</a>
        <a mat-flat-button routerLink="/invoices/new">{{ locale.t('newInvoice') }}</a>
      </div>
    </div>
    <section class="panel">
      <form class="filters" (ngSubmit)="load(1)">
        <label class="query">{{ locale.t('searchInvoices') }}
          <input name="search" type="search" maxlength="150" [(ngModel)]="search">
        </label>
        <label>{{ locale.t('status') }}
          <select name="status" [(ngModel)]="status">
            <option value="">{{ locale.t('allStatuses') }}</option>
            @for (option of statuses; track option) { <option [value]="option">{{ locale.t(option) }}</option> }
          </select>
        </label>
        <button mat-stroked-button type="submit" [disabled]="state.busy()">{{ locale.t('search') }}</button>
      </form>
      @if (state.error(); as code) { <p class="error" role="alert">{{ locale.error(code) }}</p> }
      @if (data(); as result) {
        @if (result.items.length) {
          <div class="table-wrap">
            <table>
              <thead><tr>
                <th scope="col">{{ locale.t('number') }}</th><th scope="col">{{ locale.t('customer') }}</th>
                <th scope="col">{{ locale.t('status') }}</th><th scope="col">{{ locale.t('due') }}</th>
                <th scope="col" class="numeric">{{ locale.t('total') }}</th>
              </tr></thead>
              <tbody>
              @for (row of result.items; track row.id) {
                <tr>
                  <td><a [routerLink]="['/invoices', row.id]">{{ row.number ?? locale.t('draft') }}</a></td>
                  <td>{{ row.customerName }}</td>
                  <td><span class="status" [attr.data-status]="row.paymentStatus ?? row.status">{{ locale.t(row.paymentStatus ?? row.status) }}</span></td>
                  <td>{{ locale.date(row.dueDate) }}</td>
                  <td class="numeric">{{ locale.money(row.total, row.currency) }}</td>
                </tr>
              }
              </tbody>
            </table>
          </div>
        } @else { <p class="muted">{{ locale.t('noInvoices') }}</p> }
        @if (result.total > result.pageSize) {
          <div class="pagination">
            <button mat-stroked-button type="button" [disabled]="state.busy() || result.pageNumber <= 1" (click)="load(result.pageNumber - 1)">{{ locale.t('previous') }}</button>
            <span>{{ result.pageNumber }} / {{ pageCount(result) }}</span>
            <button mat-stroked-button type="button" [disabled]="state.busy() || result.pageNumber >= pageCount(result)" (click)="load(result.pageNumber + 1)">{{ locale.t('next') }}</button>
          </div>
        }
      } @else if (state.busy()) { <p role="status">{{ locale.t('loading') }}</p> }
    </section>
  `,
})
export class InvoicesPage {
  private readonly api = inject(Api);
  readonly trade = this.api.session()?.form === 'obrt' && this.api.session()?.isAdmin;
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly data = signal<Page<InvoiceSummary> | null>(null);
  readonly statuses: readonly InvoiceStatus[] = ['draft', 'issued', 'credited', 'creditNote'];
  search = '';
  status: InvoiceStatus | '' = '';
  private readonly query = signal('');

  constructor() { void this.load(1); }

  load(page: number): Promise<void> {
    return this.state.run(async () => {
      const search = page === 1 ? new URLSearchParams({ search: this.search }) : new URLSearchParams(this.query());
      if (page === 1 && this.status) search.set('status', this.status);
      const result = await this.api.get<Page<InvoiceSummary>>('/invoices?' + search.toString() + '&page=' + page);
      this.query.set(search.toString());
      this.data.set(result);
    });
  }

  exportUrl(): string { return '/api/invoices/export?' + this.query(); }
  pageCount(result: Page<InvoiceSummary>): number { return Math.ceil(result.total / result.pageSize); }
}
