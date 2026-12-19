import { LimitsPanel } from './limits';
import { afterNextRender, Component, ElementRef, inject, Injector, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, ApiError, decimalInput, RequestState } from './api';
import { Locale } from './locale';

interface Transaction {
  id: string;
  transactionId: string;
  receivedOn: string;
  type: string;
  description: string | null;
  reference: string | null;
  amountGbp: string;
  feeGbp: string;
  totalGbp: string | null;
  eligibleForMatch: boolean;
  invoiceId: string | null;
}

interface Invoice { id: string; number: string; customer: string; issueDate: string; outstandingGbp: string; matchesReference: boolean }
interface ImportResult { imported: number; duplicates: number; skipped: number; latestReceiptDate: string | null }

interface Match {
  transaction: Transaction;
  invoices: Invoice[];
  invoiceId: string;
  euroPerUnit: string;
  rateDate: string;
  rateEvidence: string;
  confirmedCustomerPayment: boolean;
}

@Component({
  imports: [LimitsPanel, FormsModule, MatButtonModule, RouterLink],
  templateUrl: './revolut.html',
})
export class RevolutPage {
  private readonly api = inject(Api);
  private readonly injector = inject(Injector);
  private readonly matchHeading = viewChild<ElementRef<HTMLElement>>('matchHeading');
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly rows = signal<Transaction[]>([]);
  readonly loadedYear = signal<number | null>(null);
  readonly result = signal<ImportResult | null>(null);
  readonly match = signal<Match | null>(null);
  year = Number(this.api.session()?.today.slice(0, 4));
  file: File | null = null;

  constructor() { void this.load(); }

  load(): Promise<void> { return this.state.run(() => this.fetch(this.year)); }

  chooseFile(event: Event): void {
    this.file = (event.target as HTMLInputElement).files?.item(0) ?? null;
    this.result.set(null);
  }

  importStatement(): Promise<void> {
    return this.state.run(async () => {
      if (!this.file || this.file.size > 250_000) throw new ApiError('revolutCsv', 400);
      this.result.set(null);
      const result = await this.api.post<ImportResult>('/receipts/revolut/import', { csv: await this.file.text() });
      this.result.set(result);
      if (result.latestReceiptDate) this.year = Number(result.latestReceiptDate.slice(0, 4));
      await this.fetch(this.year);
    });
  }

  startMatch(transaction: Transaction): Promise<void> {
    return this.state.run(async () => {
      const invoices = await this.api.get<Invoice[]>(this.transactionPath(transaction) + '/invoices');
      this.match.set({ transaction, invoices, invoiceId: '', euroPerUnit: '',
        rateDate: transaction.receivedOn, rateEvidence: '', confirmedCustomerPayment: false });
      afterNextRender({ write: () => this.matchHeading()?.nativeElement.focus() }, { injector: this.injector });
    });
  }

  saveMatch(match: Match): Promise<void> {
    return this.state.run(async () => {
      await this.api.post(this.transactionPath(match.transaction) + '/match', {
        invoiceId: match.invoiceId,
        euroPerUnit: decimalInput(match.euroPerUnit),
        rateDate: match.rateDate,
        rateEvidence: match.rateEvidence,
        confirmedCustomerPayment: match.confirmedCustomerPayment,
      });
      const year = this.loadedYear() ?? this.year;
      this.match.set(null);
      await this.fetch(year);
    });
  }

  private async fetch(year: number): Promise<void> {
    this.rows.set(await this.api.get<Transaction[]>('/receipts/revolut/' + year));
    this.loadedYear.set(year);
    this.year = year;
  }

  private transactionPath(transaction: Transaction): string { return '/receipts/revolut/' + transaction.id; }
}
