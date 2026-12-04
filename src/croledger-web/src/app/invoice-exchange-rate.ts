import { Component, inject, input } from '@angular/core';
import { ControlContainer, FormsModule, NgForm } from '@angular/forms';
import type { InvoiceExchangeRate } from './api';
import { Locale } from './locale';

@Component({
  selector: 'app-invoice-exchange-rate',
  imports: [FormsModule],
  viewProviders: [{ provide: ControlContainer, useExisting: NgForm }],
  template: `
    @let entry = rate();
    <div class="form-grid">
      <label>{{ locale.t('invoiceRate') }}
        <input [name]="namePrefix() + 'Rate'" inputmode="decimal" pattern="[0-9]+([.,][0-9]+)?" [required]="required()"
               [(ngModel)]="entry.euroPerUnit">
      </label>
      <label>{{ locale.t('rateDate') }}
        <input [name]="namePrefix() + 'RateDate'" type="date" [attr.max]="maxDate()" [required]="required()" [(ngModel)]="entry.effectiveOn">
      </label>
      <label>{{ locale.t('invoiceRateSource') }}
        <input [name]="namePrefix() + 'RateEvidence'" maxlength="250" [required]="required()" [(ngModel)]="entry.evidence">
      </label>
    </div>
  `,
})
export class InvoiceExchangeRateFields {
  readonly locale = inject(Locale);
  readonly rate = input.required<InvoiceExchangeRate>();
  readonly maxDate = input<string | null>(null);
  readonly required = input(false);
  readonly namePrefix = input('invoice');
}
