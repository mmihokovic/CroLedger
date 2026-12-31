import { RouterLink } from '@angular/router';
import { JsonPipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { Api, ApiError, RequestState } from './api';
import { attachment } from './company-fields';
import { Locale, Message } from './locale';

interface Row {
  section: string; position: number; status: string;
  data: {
    number?: string; name?: string; id?: string; customer?: string; supplier?: string;
    date?: string; issueDate?: string; invoiceNumber?: string; transactionId?: string; account?: string;
    provider?: string; amount?: string; total?: string; currency?: string; eurPerUnit?: string;
    sourceFile: string; sourceLocation?: string; uncertainFields?: string[];
  };
}
interface Preview {
  business: { oib: string; form: string; name?: string; regime?: string } | null;
  review: string | null; digest: string; rows: Row[]; added: number; duplicates: number;
  totals: { section: string; currency: string; amount: string }[];
  errors: { path: string; code: string }[];
}
interface Result { added: number; duplicates: number; }
interface History extends Result { id: string; name: string; digest: string; savedAt: string; actor: string; hasCustomers: boolean; }

@Component({
  imports: [RouterLink, JsonPipe, FormsModule, MatButtonModule],
  templateUrl: './imports.html',
  styles: [`
    .guide { margin-block: 1rem; }
    .guide textarea { box-sizing: border-box; width: 100%; font: inherit; padding: .8rem; }
    .guide summary { cursor: pointer; font-weight: 600; }
    .panel, details { overflow-wrap: anywhere; min-width: 0; }
    .upload { display: flex; flex-wrap: wrap; gap: .75rem; align-items: end; margin: 1rem 0; }
    .upload label { flex: 1 1 18rem; min-width: 0; }
    .metrics, .check, .actions, .error { margin-block: .85rem; }
    .summary, .history { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: .6rem; }
    .history { border-top: 1px solid var(--line); padding-block: .75rem; }
    .history div { min-width: 0; }
    .history small, td small { display: block; }
    .summary select { max-width: 14rem; }
    details { margin-top: .35rem; }
    summary { cursor: pointer; color: var(--accent); }
    pre { white-space: pre-wrap; font-size: .83rem; max-width: 30rem; }
    .problems { max-height: 16rem; overflow: auto; }
    .money { font-variant-numeric: tabular-nums; white-space: nowrap; }
    .flag { color: #861d15; }
    td { max-width: 25rem; }
  `],
})
export class ImportsPage {
  private readonly api = inject(Api);
  readonly copyResult = signal<'clifCopied' | 'clifManual' | null>(null);

  async copyGuide(text: HTMLTextAreaElement) {
    try {
      await navigator.clipboard.writeText(text.value);
      this.copyResult.set('clifCopied');
    } catch {
      text.focus();
      text.select();
      this.copyResult.set('clifManual');
    }
  }

  readonly trade = this.api.session()?.form === 'obrt';
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly report = signal<Preview | null>(null);
  readonly history = signal<History[]>([]);
  readonly saved = signal<Result | null>(null);
  readonly filter = signal('');
  readonly page = signal(0);
  readonly pageSize = 25;
  readonly groups: Record<string, Message> = {
    invoices: 'invoices', customers: 'customers', suppliers: 'clifSuppliers', expenses: 'clifExpenses',
    transactions: 'clifTransactions', payments: 'clifPayments', exchangeRates: 'clifRates',
    taxRecords: 'clifTax', openingBalances: 'clifBalances',
  };
  readonly labels: Record<string, Message> = {
    new: 'clifNewRow', duplicate: 'clifDuplicate', recorded: 'clifRecorded', conflict: 'clifConflictRow', invalid: 'clifInvalidRow',
  };
  readonly statuses = computed(() => [...new Set(this.report()?.rows.map(r => r.status))]);
  readonly rows = computed(() => this.report()?.rows.filter(r => !this.filter() || r.status === this.filter()) ?? []);
  readonly visible = computed(() => this.rows().slice(this.page() * this.pageSize, (this.page() + 1) * this.pageSize));
  historyPage = 1;
  selected: File | null = null;
  private file: { name: string; content: string } | null = null;
  reviewed = false;

  constructor() { void this.load(1); }

  load(page: number) { return this.state.run(() => this.fetchHistory(page)); }

  private async fetchHistory(page: number) {
    this.history.set(await this.api.get<History[]>('/imports/history?page=' + page));
    this.historyPage = page;
  }

  choose(file: File | null) {
    this.selected = file;
    this.file = null;
    this.reviewed = false;
    this.report.set(null);
    this.saved.set(null);
    this.state.error.set(null);
    this.filter.set('');
    this.page.set(0);
  }

  preview() {
    return this.state.run(async () => {
      this.choose(this.selected);
      if (!this.selected?.name.toLowerCase().endsWith('.json')) throw new ApiError('clifFile', 400);
      this.file = await attachment(this.selected, 'clifFile');
      const report = await this.api.post<Preview>('/imports/preview', this.file);
      const invalid = new Set(report.errors.map(e => e.path.split('.')[1]));
      for (const row of report.rows) {
        if (row.status !== 'conflict' && invalid.has(row.section + '[' + row.position + ']')) row.status = 'invalid';
      }
      this.report.set(report);
    });
  }

  confirm() {
    return this.state.run(async () => {
      const review = this.report()?.review;
      if (!review || !this.file || !this.reviewed || this.saved()) return;
      this.saved.set(await this.api.post<Result>('/imports/confirm', { file: this.file, review, confirmed: true }));
      await this.fetchHistory(1);
    });
  }
}
