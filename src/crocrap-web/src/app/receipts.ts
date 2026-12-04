import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { AnnualReceipts, Api, decimalInput, RequestState } from './api';
import { Locale } from './locale';
import { PaymentTable } from './payment-table';

@Component({
  imports: [FormsModule, MatButtonModule, PaymentTable],
  template: `
    <div class="page-head">
      <h1>{{ locale.t('receipts') }}</h1>
      @if (data(); as view) { <a mat-stroked-button [href]="'/api/receipts/' + view.year + '/export'">{{ locale.t('csv') }}</a> }
    </div>
    <section class="panel">
      <form class="filters" #yearForm="ngForm" (ngSubmit)="load()">
        <label>{{ locale.t('year') }}
          <input type="number" name="year" required min="2000" max="2099" step="1" [(ngModel)]="year">
        </label>
        <button mat-stroked-button type="submit" [disabled]="yearForm.invalid || state.busy()">{{ locale.t('apply') }}</button>
      </form>
      <p class="muted">{{ locale.t('receiptsNote') }}</p>
      @if (state.error(); as code) { <p class="error" role="alert">{{ locale.error(code) }}</p> }
      @if (data(); as view) {
        <div class="metrics">
          <div class="metric"><span class="muted">{{ locale.t('trackedTurnover') }} · {{ view.year }}</span>
            <strong>{{ locale.money(view.recordedTurnoverEur, 'EUR') }}</strong></div>
          <div class="metric"><span class="muted">{{ locale.t('threshold') }} · {{ view.year }}</span>
            @if (view.thresholdEur) { <strong>{{ locale.money(view.thresholdEur, 'EUR') }}</strong> }
            @else { <p>{{ locale.t('thresholdUnset') }}</p> }
          </div>
        </div>
        <form class="filters receipt-form" #thresholdForm="ngForm" (ngSubmit)="saveThreshold(view.year)">
          <label>{{ locale.t('threshold') }} · {{ view.year }}
            <input name="threshold" required type="text" inputmode="decimal" pattern="[0-9]+([.,][0-9]+)?" [(ngModel)]="threshold">
          </label>
          <button mat-stroked-button type="submit" [disabled]="thresholdForm.invalid || state.busy()">{{ locale.t('save') }}</button>
        </form>
      }
    </section>
    @if (data(); as view) {
      <section class="panel"><h2>{{ locale.t('paymentHistory') }}</h2>
        <app-payment-table [rows]="view.payments" [showInvoice]="true" [showEvidence]="true" />
      </section>
    } @else if (state.busy()) { <p role="status">{{ locale.t('loading') }}</p> }
  `,
})
export class ReceiptsPage {
  private readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly data = signal<AnnualReceipts | null>(null);
  year = Number(this.api.session()?.today.slice(0, 4));
  threshold = '';

  constructor() { void this.load(); }

  load(): Promise<void> { return this.state.run(() => this.fetch(this.year)); }

  saveThreshold(year: number): Promise<void> {
    return this.state.run(async () => {
      await this.api.put<void>('/receipts/' + year + '/threshold', { thresholdEur: decimalInput(this.threshold) });
      await this.fetch(year);
    });
  }

  private async fetch(year: number): Promise<void> {
    const data = await this.api.get<AnnualReceipts>('/receipts/' + year);
    this.data.set(data);
    this.threshold = data.thresholdEur ?? '';
  }
}
