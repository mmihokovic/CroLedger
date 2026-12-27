import { LimitsPanel } from './limits';
import { afterNextRender, Component, ElementRef, inject, Injector, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Api, Currency, decimalInput, RequestState, Treatment } from './api';
import { Locale } from './locale';

type Channel = 'cash' | 'nonCash';

interface Reversal {
  id: string;
  reference: string;
  reason: string;
  recordedAt: string;
  recordedBy: string;
}

interface Entry {
  id: string;
  invoiceId: string | null;
  receivedOn: string;
  channel: Channel;
  documentNumber: string;
  description: string;
  reference: string;
  currency: Currency;
  amount: string;
  euroPerUnit: string;
  euroAmount: string;
  rateDate: string | null;
  rateEvidence: string | null;
  treatment: Treatment;
  exclusionReason: string | null;
  reversal: Reversal | null;
}

interface Day { date: string; cashEur: string; nonCashEur: string; totalEur: string }
interface Book {
  year: number; cashEur: string; nonCashEur: string; totalEur: string; thresholdEur: string | null;
  days: Day[]; entries: Entry[];
}

interface StandaloneForm {
  id: string;
  receivedOn: string;
  channel: Channel | '';
  currency: Currency;
  amount: string;
  euroPerUnit: string;
  rateDate: string;
  rateEvidence: string;
  documentNumber: string;
  description: string;
  reference: string;
  treatment: Treatment | '';
  exclusionReason: string;
}

interface CorrectionForm { entry: Entry; id: string; reference: string; reason: string }

@Component({
  imports: [LimitsPanel, FormsModule, MatButtonModule, RouterLink],
  templateUrl: './receipts.html',
})
export class ReceiptsPage {
  private readonly api = inject(Api);
  private readonly injector = inject(Injector);
  private readonly correctionReference = viewChild<ElementRef<HTMLInputElement>>('correctionReference');
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly data = signal<Book | null>(null);
  readonly receipt = signal<StandaloneForm | null>(null);
  readonly correction = signal<CorrectionForm | null>(null);
  readonly today = this.api.session()?.today ?? '';
  readonly canEdit = this.api.session()?.isAdmin ?? false;
  readonly versions = new Map<string,{id:string;savedAt:string}[]>();
  readonly focusId = inject(ActivatedRoute).snapshot.queryParamMap.get('receipt');
  private readonly requestedYear = Number(inject(ActivatedRoute).snapshot.queryParamMap.get('year'));
  year = Number.isInteger(this.requestedYear) && this.requestedYear >= 2000 && this.requestedYear <= 2099
    ? this.requestedYear : Number(this.today.slice(0, 4));
  threshold = '';

  constructor() { void this.load(); }

  load(): Promise<void> { return this.state.run(() => this.fetch(this.year)); }

  saveThreshold(year: number): Promise<void> {
    return this.state.run(async () => {
      await this.api.put<void>('/receipts/' + year + '/threshold', { thresholdEur: decimalInput(this.threshold) });
      await this.fetch(year);
    });
  }

  addReceipt(year: number): void {
    this.correction.set(null);
    this.state.error.set(null);
    this.receipt.set({
      id: crypto.randomUUID(), receivedOn: year === Number(this.today.slice(0, 4)) ? this.today : '',
      channel: '', currency: 'EUR', amount: '', euroPerUnit: '', rateDate: '', rateEvidence: '',
      documentNumber: '', description: '', reference: '', treatment: '', exclusionReason: '',
    });
  }

  record(): Promise<void> {
    return this.state.run(async () => {
      const row = this.receipt();
      if (!row) return;
      const foreign = row.currency !== 'EUR';
      await this.api.post<Entry>('/receipts/standalone', {
        ...row, amount: decimalInput(row.amount),
        euroPerUnit: foreign ? decimalInput(row.euroPerUnit) : null,
        rateDate: foreign ? row.rateDate : null,
        rateEvidence: foreign ? row.rateEvidence : null,
        exclusionReason: row.treatment === 'excluded' ? row.exclusionReason : null,
      });
      const year = Number(row.receivedOn.slice(0, 4));
      this.year = year;
      this.receipt.set(null);
      await this.fetch(year);
    });
  }

  startCorrection(entry: Entry): void {
    this.receipt.set(null);
    this.state.error.set(null);
    this.correction.set({ entry, id: crypto.randomUUID(), reference: '', reason: '' });
    afterNextRender({ write: () => this.correctionReference()?.nativeElement.focus() }, { injector: this.injector });
  }

  reverse(year: number): Promise<void> {
    return this.state.run(async () => {
      const correction = this.correction();
      if (!correction) return;
      const { entry, id, reference, reason } = correction;
      const path = entry.invoiceId ? '/invoices/' + entry.invoiceId + '/payments' : '/receipts/standalone';
      await this.api.post<void>(path + '/' + entry.id + '/reverse', { id, reference, reason });
      this.correction.set(null);
      await this.fetch(year);
    });
  }

  private async fetch(year: number): Promise<void> {
    const data = await this.api.get<Book>('/receipts/' + year + '/kpr');
    this.data.set(data);
    this.threshold = data.thresholdEur ?? '';
    this.versions.clear();
    if (data.entries.length && this.canEdit && [2025,2026].includes(year)) {
      const versions = await this.api.get<{reports:{id:string;savedAt:string;preview:{receiptIds:string[]}}[]}>('/tax/flat-rate/'+year);
      for (const report of versions.reports) {
        for (const id of report.preview.receiptIds)
          this.versions.set(id,[...(this.versions.get(id) ?? []),report]);
      }
    }
    this.data.set({...data});
    if (this.focusId) afterNextRender({ write: () => document.getElementById('kpr-'+this.focusId)?.scrollIntoView() }, {injector:this.injector});
  }
}
