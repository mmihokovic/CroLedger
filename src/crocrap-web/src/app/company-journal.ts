import { NgTemplateOutlet } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Api, decimalInput, Page, RequestState } from './api';
import type { BookLine, CompanyBooks, LedgerEntry, TrialBalance } from './company-api';
import { Locale, Message } from './locale';

interface Adjustment { id: string; date: string; reference: string; description: string; lines: BookLine[]; }
const emptyLine = (): BookLine => ({ account: '', debit: '0', credit: '0' });

@Component({
  imports: [FormsModule, MatButtonModule, RouterLink, NgTemplateOutlet],
  templateUrl: './company-journal.html',
})
export class CompanyJournalPage {
  private readonly api = inject(Api);
  private readonly route = inject(ActivatedRoute);
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly today = this.api.session()?.today ?? '';
  readonly books = signal<CompanyBooks | null>(null);
  readonly entries = signal<Page<LedgerEntry> | null>(null);
  readonly selected = signal<LedgerEntry | null>(null);
  readonly balance = signal<TrialBalance | null>(null);
  readonly adjustment = signal<Adjustment | null>(null);
  readonly reversal = signal<{ id: string; date: string; reason: string } | null>(null);
  from = this.today.slice(0, 4) + '-01-01';
  to = this.today;
  account = '';

  constructor() {
    void this.state.run(async () => {
      const entryId = this.route.snapshot.queryParamMap.get('entry');
      const account = this.route.snapshot.queryParamMap.get('account');
      if (account) this.account = account;
      const [books, selected] = await Promise.all([
        this.api.get<CompanyBooks>('/company/books'),
        entryId ? this.api.get<LedgerEntry>('/company/journal/' + encodeURIComponent(entryId)) : Promise.resolve(null),
        this.loadEntries(1), this.loadBalance(),
      ]);
      this.books.set(books);
      this.selected.set(selected);
    });
  }

  filter(account: string, page = 1): Promise<void> {
    this.account = account;
    this.selected.set(null);
    return this.state.run(() => this.loadEntries(page));
  }

  refreshBalance(): Promise<void> { return this.state.run(() => this.loadBalance()); }

  balanceExport(from: string, to: string): string {
    return '/api/company/trial-balance/csv?' + new URLSearchParams({ from, to });
  }

  kindLabel(kind: LedgerEntry['kind']): Message {
    const labels: Partial<Record<LedgerEntry['kind'], Message>> = { credit: 'creditNote', payroll: 'payrollModule',
      depreciation: 'depreciationRun', stock: 'inventory', profitAllocation: 'legalReserve', closing: 'annualModule', disposal: 'disposeAsset' };
    return labels[kind] ?? kind as Message;
  }

  startAdjustment(): void {
    this.adjustment.set({ id: crypto.randomUUID(), date: this.today, reference: '', description: '', lines: [emptyLine(), emptyLine()] });
    this.reversal.set(null);
  }

  addLine(draft: Adjustment): void { draft.lines.push(emptyLine()); }

  removeLine(draft: Adjustment, line: BookLine): void { draft.lines = draft.lines.filter(row => row !== line); }

  post(draft: Adjustment): Promise<void> {
    return this.state.run(async () => {
      const lines = draft.lines.map(line => ({ ...line, debit: decimalInput(line.debit), credit: decimalInput(line.credit) }));
      this.selected.set(await this.api.post<LedgerEntry>('/company/journal', { ...draft, lines }));
      this.adjustment.set(null);
      await Promise.all([this.loadEntries(1), this.loadBalance()]);
    });
  }

  startReversal(entry: LedgerEntry): void {
    this.reversal.set({ id: entry.id, date: this.today, reason: '' });
    this.adjustment.set(null);
  }

  reverse(input: { id: string; date: string; reason: string }): Promise<void> {
    return this.state.run(async () => {
      this.selected.set(await this.api.post<LedgerEntry>('/company/journal/' + input.id + '/reverse', { date: input.date, reason: input.reason }));
      this.reversal.set(null);
      await Promise.all([this.loadEntries(1), this.loadBalance()]);
    });
  }

  private async loadEntries(page: number): Promise<void> {
    const query = new URLSearchParams({ account: this.account, page: String(page) });
    this.entries.set(await this.api.get<Page<LedgerEntry>>('/company/journal?' + query));
  }

  private async loadBalance(): Promise<void> {
    const query = new URLSearchParams({ from: this.from, to: this.to });
    this.balance.set(await this.api.get<TrialBalance>('/company/trial-balance?' + query));
  }
}
