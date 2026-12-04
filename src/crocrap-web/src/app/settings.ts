import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { Api, INVOICE_CURRENCIES, RequestState, Taxpayer } from './api';
import { Locale } from './locale';

@Component({
  imports: [FormsModule, MatButtonModule],
  template: `
    <div class="page-head"><h1>{{ locale.t('settings') }}</h1></div>
    @if (state.error(); as code) { <p class="error" role="alert">{{ locale.error(code) }}</p> }
    @if (saved()) { <p role="status" class="success">{{ locale.t('saved') }}</p> }
    @if (details(); as taxpayer) {
      <section class="panel">
        <h2>{{ locale.t('taxpayer') }}</h2>
        @if (api.session()?.isDemo) { <p class="notice">{{ locale.t('demoProfile') }}</p> }
        <form #profile="ngForm" (ngSubmit)="save(taxpayer)">
          <fieldset class="form-grid profile-fields" [disabled]="api.session()?.isDemo">
            <label>{{ locale.t('name') }}<input name="name" required maxlength="150" [(ngModel)]="taxpayer.name"></label>
            <label>{{ locale.t('oib') }}<input name="oib" required maxlength="11" pattern="[0-9]{11}" [(ngModel)]="taxpayer.oib"></label>
            <label>{{ locale.t('supplierVatIdentifier') }}
              <input name="vatIdentifier" maxlength="32" [(ngModel)]="taxpayer.vatIdentifier">
              <small>{{ locale.t('supplierVatHelp') }}</small>
            </label>
            <label class="wide">{{ locale.t('address') }}<textarea name="address" required maxlength="250" [(ngModel)]="taxpayer.address"></textarea></label>
            <label>{{ locale.t('vatStatus') }}
              <select name="vat" [(ngModel)]="taxpayer.vatStatus">
                <option value="unknown">{{ locale.t('unknown') }}</option>
                <option value="outsideRegister">{{ locale.t('outsideRegister') }}</option>
                <option value="registered">{{ locale.t('registered') }}</option>
              </select>
            </label>
            <label>{{ locale.t('email') }}<input type="email" name="email" required email maxlength="150" [(ngModel)]="taxpayer.email"></label>
            <label>{{ locale.t('iban') }}<input name="iban" required maxlength="26" [(ngModel)]="taxpayer.iban"></label>
            <label>{{ locale.t('bic') }}<input name="bic" required maxlength="13" [(ngModel)]="taxpayer.bic"></label>
            <label>{{ locale.t('series') }}<input name="series" required maxlength="12" pattern="[A-Za-z0-9]+" [(ngModel)]="taxpayer.series"></label>
            <label>{{ locale.t('firstNumber') }}<input type="number" name="firstNumber" required min="1" max="999999" step="1" [(ngModel)]="taxpayer.firstNumber"></label>
            <label>{{ locale.t('currency') }}
              <select name="currency" [(ngModel)]="taxpayer.currency">
                @for (currency of currencies; track currency) { <option [value]="currency">{{ currency }}</option> }
              </select>
            </label>
            <label>{{ locale.t('invoiceLanguage') }}
              <select name="language" [(ngModel)]="taxpayer.language"><option value="hr">Hrvatski</option><option value="en">English</option></select>
            </label>
            <label>{{ locale.t('paymentTerms') }}
              <input type="number" name="terms" required min="0" max="365" step="1" [(ngModel)]="taxpayer.paymentTermsDays">
            </label>
            @if (!api.session()?.isDemo) {
              <div class="actions wide"><button mat-flat-button type="submit" [disabled]="profile.invalid || state.busy()">{{ locale.t('save') }}</button></div>
            }
          </fieldset>
        </form>
      </section>
    } @else if (state.busy()) { <p role="status">{{ locale.t('loading') }}</p> }
  `,
  styles: ['.profile-fields { border: 0; padding: 0; margin: 0; min-width: 0; }'],
})
export class SettingsPage {
  readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly currencies = INVOICE_CURRENCIES;
  readonly state = new RequestState();
  readonly details = signal<Taxpayer | null>(null);
  readonly saved = signal(false);

  constructor() {
    void this.state.run(async () => {
      this.details.set(await this.api.get<Taxpayer | null>('/taxpayer') ?? {
        name: '', address: '', oib: '', vatIdentifier: null, vatStatus: 'unknown', email: '', iban: '', bic: '',
        series: 'INV', firstNumber: 1, currency: 'EUR', language: 'hr', paymentTermsDays: 30,
      });
    });
  }

  save(details: Taxpayer): Promise<void> {
    return this.state.run(async () => {
      this.saved.set(false);
      this.details.set(await this.api.put<Taxpayer>('/taxpayer', details));
      this.saved.set(true);
    });
  }
}
