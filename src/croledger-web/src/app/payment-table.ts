import { Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import type { Payment } from './api';
import { Locale } from './locale';

@Component({
  selector: 'app-payment-table',
  imports: [RouterLink],
  template: `
    @if (rows().length === 0) {
      <p class="muted">{{ locale.t('noPayments') }}</p>
    } @else {
      <div class="table-wrap">
        <table>
          <thead><tr>
            @if (showInvoice()) { <th scope="col">{{ locale.t('invoice') }}</th> }
            <th scope="col">{{ locale.t('receivedOn') }}</th>
            <th scope="col" class="numeric">{{ locale.t('amount') }}</th>
            <th scope="col" class="numeric">{{ locale.t('euroAmount') }}</th>
            @if (showEvidence()) {
              @if (showTreatment()) { <th scope="col">{{ locale.t('classification') }}</th> }
              <th scope="col">{{ locale.t('bankReference') }}</th>
              <th scope="col">{{ locale.t('rateEvidence') }}</th>
            }
          </tr></thead>
          <tbody>
            @for (row of rows(); track row.id) {
              <tr>
                @if (showInvoice()) {
                  <td><a [routerLink]="['/invoices', row.invoiceId]">{{ row.invoiceNumber }}</a><br><small>{{ row.customerName }}</small></td>
                }
                <td>{{ locale.date(row.receivedOn) }}</td>
                <td class="numeric">{{ locale.money(row.amount, row.currency) }}</td>
                <td class="numeric">{{ locale.money(row.euroAmount, 'EUR') }}</td>
                @if (showEvidence()) {
                  @if (showTreatment()) {
                    <td>
                      @if (row.reversal; as reversal) {
                        <strong>{{ locale.t('kprCorrected') }}</strong><br><small>{{ reversal.reference }} · {{ reversal.reason }}</small>
                      } @else {
                        {{ locale.t(row.treatment) }}
                        @if (row.exclusionReason) { <br><small>{{ row.exclusionReason }}</small> }
                      }
                    </td>
                  }
                  <td>{{ row.bankReference }}</td>
                  <td>
                    @if (row.rateEvidence) { {{ row.euroPerUnit }} · {{ locale.date(row.rateDate) }}<br><small>{{ row.rateEvidence }}</small> }
                    @else { — }
                  </td>
                }
              </tr>
            }
          </tbody>
        </table>
      </div>
    }
  `,
})
export class PaymentTable {
  readonly locale = inject(Locale);
  readonly rows = input.required<readonly Payment[]>();
  readonly showInvoice = input(false);
  readonly showEvidence = input(false);
  readonly showTreatment = input(true);
}
