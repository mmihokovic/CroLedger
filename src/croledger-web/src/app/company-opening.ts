import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, decimalInput, INVOICE_CURRENCIES, RequestState } from './api';
import type { Account, CompanyBooks, OpeningLine } from './company-api';
import { CompanyUsers } from './company-users';
import { Locale } from './locale';
import { RegistryLookup } from './registry-lookup';

const emptyLine = (): OpeningLine => ({ account: '', debit: '0', credit: '0', openItem: null });

@Component({
  imports: [RegistryLookup, FormsModule, MatButtonModule, RouterLink, CompanyUsers],
  templateUrl: './company-opening.html',
})
export class CompanyOpeningPage {
  readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly books = signal<CompanyBooks | null>(null);
  readonly lines = signal<OpeningLine[]>([emptyLine(), emptyLine()]);
  readonly currencies = INVOICE_CURRENCIES;
  readonly today = this.api.session()?.today ?? '';
  date = this.today;
  reference = '';
  accountCode = '';
  accountName = '';

  constructor() { void this.state.run(() => this.reload()); }

  addLine(): void { this.lines.update(lines => [...lines, emptyLine()]); }

  removeLine(row: OpeningLine): void { this.lines.update(lines => lines.filter(line => line !== row)); }

  selectAccount(row: OpeningLine, account: string, accounts: Account[]): void {
    row.account = account;
    const purpose = accounts.find(candidate => candidate.code === account)?.purpose;
    row.openItem = purpose === 'receivables' || purpose === 'payables' ? {
      partner: '', partnerIdentifier: '', number: '', documentDate: this.date, dueDate: this.date, currency: 'EUR', amount: '',
    } : null;
  }

  useCapital(paid: string): void {
    this.lines.set([
      { ...emptyLine(), account: '1000', debit: paid },
      { ...emptyLine(), account: '9000', credit: paid },
    ]);
  }

  open(): Promise<void> {
    return this.state.run(async () => {
      const lines = this.lines().map(row => ({
        account: row.account, debit: decimalInput(row.debit), credit: decimalInput(row.credit),
        openItem: row.openItem && { ...row.openItem, amount: decimalInput(row.openItem.amount) },
      }));
      await this.api.post('/company/opening', { date: this.date, reference: this.reference, lines });
      await this.reload();
    });
  }

  saveAccount(): Promise<void> {
    return this.state.run(async () => {
      await this.api.put('/company/accounts', { code: this.accountCode, name: this.accountName });
      this.accountCode = this.accountName = '';
      await this.reload();
    });
  }

  private async reload(): Promise<void> { this.books.set(await this.api.get<CompanyBooks>('/company/books')); }
}
