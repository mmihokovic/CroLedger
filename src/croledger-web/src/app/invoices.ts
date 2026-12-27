import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, InvoiceStatus, InvoiceSummary, Page, RequestState } from './api';
import { Locale } from './locale';

interface Historical {
  id:string; batchId:string; paid:string; open:string;
  data:{number:string; issueDate:string; dueDate?:string; customer:string; country:string; total:string;
    currency:string; sourceFile:string; discountPercent?:string; discountAmount?:string;
    lines:{description:string; quantity:string; unitPrice:string; discountPercent?:string; discountAmount?:string; lineTotal?:string; total?:string}[]};
}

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
                  <td><span class="status" [attr.data-status]="row.paymentStatus ?? row.status">{{ +row.adjusted ? locale.t('linkedAmount') : locale.t(row.paymentStatus ?? row.status) }}</span></td>
                  <td>{{ locale.date(row.dueDate) }}</td>
                  <td class="numeric">{{ locale.money(row.total, row.currency) }}
                    @if (+row.adjusted) { <br><small>{{ locale.t('linkOpen') }} {{ locale.money(row.open,row.currency) }}</small> }</td>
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
      @if (history().length || historyPage > 1) {
        <h2>{{ locale.t('hiTitle') }}</h2>
        @for (row of history(); track row.id) {
          @let d = row.data;
          <details>
            <summary>{{ d.number }} · {{ locale.date(d.issueDate) }} · {{ d.customer }} · {{ d.total }} {{ d.currency }}
              · {{ locale.t(+row.open === 0 ? 'paid' : +row.paid > 0 ? 'partiallyPaid' : 'unpaid') }}
              · {{ locale.t('hiOpen') }} {{ row.open }} {{ d.currency }}</summary>
            <p>{{ locale.t('hiRead') }} · {{ d.country }} · {{ locale.t('due') }} {{ locale.date(d.dueDate ?? null) }}</p>
            @for (line of d.lines; track $index) {
              <p>{{ line.description }} · {{ line.quantity }} × {{ line.unitPrice }} {{ d.currency }}
                @if (line.discountPercent || line.discountAmount) {
                  · {{ locale.t('clifDiscount') }}
                  @if (line.discountPercent) { {{ line.discountPercent }}% }
                  @if (line.discountAmount) { {{ line.discountAmount }} {{ d.currency }} }
                }
                @if (line.lineTotal || line.total) { = {{ line.lineTotal ?? line.total }} {{ d.currency }} }
              </p>
            }
            @if (d.discountPercent || d.discountAmount) {
              <p>{{ locale.t('clifDiscount') }}
                @if (d.discountPercent) { {{ d.discountPercent }}% }
                @if (d.discountAmount) { {{ d.discountAmount }} {{ d.currency }} }
              </p>
            }
            <a [routerLink]="['/imports',row.batchId,'transfer']">{{ locale.t('hiEvidence') }}</a> ·
            <a [href]="'/api/imports/'+row.batchId+'/original'">{{ locale.t('clifOriginal') }} · JSON</a>
          </details>
        }
        <button mat-button [disabled]="historyPage === 1 || state.busy()" (click)="more(-1)">{{ locale.t('previous') }}</button>
        <button mat-button [disabled]="history().length < 20 || state.busy()" (click)="more(1)">{{ locale.t('next') }}</button>
      }
    </section>
  `,
})
export class InvoicesPage {
  private readonly api = inject(Api);
  readonly trade = this.api.session()?.form === 'obrt' && this.api.session()?.isAdmin;
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly data = signal<Page<InvoiceSummary> | null>(null);
  readonly history = signal<Historical[]>([]);
  historyPage = 1;
  more(delta:number) {
    return this.state.run(() => this.historical(this.query(), this.historyPage + delta));
  }
  private async historical(query:string, page:number) {
    const filter = new URLSearchParams(query);
    const status = filter.get('status');
    this.history.set(this.trade && (!status || status === 'issued')
      ? await this.api.get<Historical[]>('/imports/invoices?' + query + '&page=' + page) : []);
    this.historyPage = page;
  }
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
      if (page === 1) await this.historical(search.toString(), 1);
      this.query.set(search.toString());
      this.data.set(result);
    });
  }

  exportUrl(): string { return '/api/invoices/export?' + this.query(); }
  pageCount(result: Page<InvoiceSummary>): number { return Math.ceil(result.total / result.pageSize); }
}
