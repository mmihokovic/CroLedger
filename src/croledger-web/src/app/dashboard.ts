import { LimitsPanel } from './limits';
import { Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { Api, DashboardData, InvoiceView, RequestState } from './api';
import { Locale } from './locale';
import { PaymentTable } from './payment-table';

@Component({
  imports: [LimitsPanel, RouterLink, MatButtonModule, PaymentTable],
  template: `
    <div class="page-head">
      <h1>{{ locale.t('dashboard') }}</h1>
      <div class="actions">
        @if (api.session()?.isDemo) {
          <button mat-stroked-button type="button" [disabled]="state.busy()" (click)="demo(true)">{{ locale.t('demoEu') }}</button>
          <button mat-stroked-button type="button" [disabled]="state.busy()" (click)="demo(false)">{{ locale.t('demoNonEu') }}</button>
        }
        <a mat-flat-button routerLink="/invoices/new">{{ locale.t('newInvoice') }}</a>
      </div>
    </div>
    @if (state.error(); as code) { <p class="error" role="alert">{{ locale.error(code) }}</p> }
    @if (data(); as view) {
      <app-limits [year]="year - 1" [revision]="view" [carryOver]="true" />
      <app-limits [year]="year" [revision]="view" />
      <section class="panel">
        <h2>{{ locale.t('outstanding') }}</h2>
        <div class="metrics">
          @for (balance of view.balances; track balance.currency) {
            <div class="metric"><span class="muted">{{ balance.currency }}</span><strong>{{ locale.money(balance.outstanding, balance.currency) }}</strong></div>
          } @empty { <p class="muted">{{ locale.t('noOutstanding') }}</p> }
        </div>
      </section>
      <section class="panel">
        <div class="items-head">
          <h2>{{ locale.t('recentPayments') }}</h2>
          @if (api.session()?.form === 'jdoo') { <a routerLink="/company/bank">{{ locale.t('bankStatements') }}</a> }
          @else { <a routerLink="/receipts">{{ locale.t('receipts') }}</a> }
        </div>
        <app-payment-table [rows]="view.recentPayments" [showInvoice]="true" />
      </section>
    } @else if (state.busy()) { <p role="status">{{ locale.t('loading') }}</p> }
  `,
})
export class DashboardPage {
  readonly api = inject(Api);
  readonly year = Number(this.api.session()?.today.slice(0, 4));
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly data = signal<DashboardData | null>(null);
  private readonly router = inject(Router);

  constructor() {
    void this.state.run(async () => this.data.set(await this.api.get<DashboardData>('/dashboard')));
  }

  demo(eu: boolean): Promise<void> {
    return this.state.run(async () => {
      const draft = await this.api.post<InvoiceView>('/invoices/demo?eu=' + eu);
      await this.router.navigate(['/invoices', draft.summary.id]);
    });
  }
}
