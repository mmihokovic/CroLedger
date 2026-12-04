import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { Api, decimalInput, RequestState } from './api';
import type { CompanyBooks } from './company-api';
import { attachment, CompanyField, CompanyFields, FormValues } from './company-fields';
import { Locale, Message } from './locale';

interface VatPartner { vatId: string; services: string; }
interface VatReport {
  from: string; to: string; nominalDueOn: string; outputVat: string; deductibleVat: string; balance: string;
  zp: VatPartner[]; pdvS: VatPartner[];
  lines: { sourceId: string; number: string; date: string; flow: Message; rate: string; net: string; outputVat: string; deductibleVat: string; }[];
  review: { sourceId: string; number: string; reason: string; }[];
}

@Component({
  imports: [FormsModule, MatButtonModule, CompanyFields],
  templateUrl: './company-vat.html',
})
export class CompanyVatPage {
  private readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly today = this.api.session()?.today ?? '';
  readonly report = signal<VatReport | null>(null);
  readonly books = signal<CompanyBooks | null>(null);
  readonly purchasing = signal(false);
  readonly fields = computed<CompanyField[]>(() => [
    { key: 'name', label: 'partner' }, { key: 'vatId', label: 'vatIdentifier' }, { key: 'number', label: 'number' },
    { key: 'issueDate', label: 'issueDate', type: 'date' }, { key: 'receivedOn', label: 'supplierReceivedOn', type: 'date' },
    { key: 'taxDate', label: 'taxPoint', type: 'date' }, { key: 'dueDate', label: 'due', type: 'date' },
    { key: 'net', label: 'netAmount', type: 'decimal' }, { key: 'rate', label: 'taxRate', type: 'decimal' },
    { key: 'deductible', label: 'deductibleVat', type: 'decimal' }, { key: 'expenseAccount', label: 'expenseAccount',
      choices: this.books()?.accounts.filter(row => row.purpose === 'general').map(row => ({ value: row.code, text: row.code + ' · ' + row.name })) },
    { key: 'evidence', label: 'channelReference' },
  ]);
  purchase: FormValues = {};
  period = this.today.slice(0, 7);
  file: File | null = null;

  constructor() {
    void this.state.run(async () => {
      const [report, books] = await Promise.all([this.api.get<VatReport>(this.path(this.period)), this.api.get<CompanyBooks>('/company/books')]);
      this.report.set(report);
      this.books.set(books);
    });
  }

  refresh(): Promise<void> { return this.state.run(async () => this.report.set(await this.api.get<VatReport>(this.path(this.period)))); }
  upload(event: Event): void { this.file = (event.target as HTMLInputElement).files?.item(0) ?? null; }
  start(): void {
    this.file = null;
    this.purchase = { id: crypto.randomUUID(), issueDate: this.today, receivedOn: this.today, taxDate: this.today,
      dueDate: this.today, rate: '25', deductible: '0', expenseAccount: '4600' };
    this.purchasing.set(true);
  }

  post(): Promise<void> {
    return this.state.run(async () => {
      await this.api.post('/company/vat/eu-service', { ...this.purchase, net: decimalInput(this.purchase['net']),
        rate: decimalInput(this.purchase['rate']), deductible: decimalInput(this.purchase['deductible']), document: await attachment(this.file) });
      this.purchasing.set(false);
      this.report.set(await this.api.get<VatReport>(this.path(this.period)));
    });
  }

  download(report: VatReport): string { return '/api' + this.path(report.from.slice(0, 7)) + '/csv'; }
  private path(period: string): string { return '/company/vat/' + period.replace('-', '/'); }
}
