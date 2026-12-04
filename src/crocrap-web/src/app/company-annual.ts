import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, decimalInput, RequestState } from './api';
import type { CompanyBooks } from './company-api';
import { attachment, CompanyField, CompanyFields, FormValues, optionalDecimal } from './company-fields';
import { Locale, Message } from './locale';

const groups: Record<string, Message> = { assets: 'financialAssets', liabilities: 'financialLiabilities', equity: 'financialEquity',
  income: 'financialIncome', expenses: 'financialExpenses', offBalance: 'financialOffBalance' };
const initialGroups: Record<string, string> = { '1000': 'assets', '1200': 'assets', '1400': 'assets', '2200': 'liabilities',
  '2400': 'liabilities', '7500': 'income', '7700': 'income', '4700': 'expenses', '4600': 'expenses',
  '4650': 'expenses', '9000': 'equity' };

interface Mapping { account: string; name: string; group: string; aop: string; }
interface AnnualPreview { year: number; asOf: string; missingMappings: string[]; missingStockCounts: string[];
  variances: { account: string; kind: string; register: string; ledger: string }[]; unpostedBankLines: number;
  profitTax: { tax: string; amountToSettle: string; taxableProfit: string } | null; profitAfterTax: string | null; legalReserve: string | null;
  statisticalDueOn: string; publicDueOn: string; financialLines: { account: string; group: string; name: string; balance: string; }[]; }
interface AnnualClose { year: number; report: AnnualPreview; closingJournalId: string | null; reserveJournalId: string | null;
  filings: { purpose: 'statistical' | 'publicDisclosure'; acceptedOn: string; reference: string; fileName: string; }[]; }

@Component({
  imports: [FormsModule, MatButtonModule, RouterLink, CompanyFields],
  templateUrl: './company-annual.html',
})
export class CompanyAnnualPage {
  readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly today = this.api.session()?.today ?? '';
  readonly books = signal<CompanyBooks | null>(null);
  readonly years = signal<number[]>([]);
  readonly preview = signal<AnnualPreview | null>(null);
  readonly saved = signal<AnnualClose | null>(null);
  readonly groups = Object.entries(groups);
  readonly accountChoices = computed(() => this.books()?.accounts.filter(row => row.purpose === 'general')
    .map(row => ({ value: row.code, text: row.code + ' · ' + row.name })) ?? []);
  readonly fields = computed<CompanyField[]>(() => [
    { key: 'year', label: 'year', type: 'decimal' }, { key: 'revenueForRate', label: 'corporateRevenue', type: 'decimal' },
    { key: 'advances', label: 'taxAdvances', type: 'decimal' }, { key: 'verifiedBoundaryRate', label: 'taxBoundaryRate', type: 'decimal', optional: true },
    { key: 'precedingLoss', label: 'previousLoss', type: 'decimal' }, { key: 'taxEvidence', label: 'annualTaxEvidence' },
    { key: 'inventoryEvidence', label: 'annualInventory', optional: true }, { key: 'approvalReference', label: 'annualApproval', optional: true },
    { key: 'taxExpenseAccount', label: 'taxExpenseAccount', choices: this.accountChoices() },
    { key: 'taxPayableAccount', label: 'taxLiabilityAccount', choices: this.accountChoices() },
    { key: 'retainedAccount', label: 'retainedAccount', choices: this.accountChoices() },
  ]);
  readonly adjustmentFields: CompanyField[] = [{ key: 'description', label: 'taxAdjustment' }, { key: 'amount', label: 'total', type: 'decimal' },
    { key: 'evidence', label: 'bookReference' }, { key: 'deduction', label: 'taxDeduction', type: 'checkbox' }];
  readonly filingFields: CompanyField[] = [{ key: 'purpose', label: 'kind', choices: [{ value: 'statistical', label: 'statistics' },
    { value: 'publicDisclosure', label: 'publicDisclosure' }] }, { key: 'acceptedOn', label: 'filedOn', type: 'date' },
    { key: 'reference', label: 'filingReference' }];
  readonly reserveFields = computed<CompanyField[]>(() => [{ key: 'date', label: 'bookDate', type: 'date' },
    { key: 'reserveAccount', label: 'postingAccount', choices: this.accountChoices() }, { key: 'decisionReference', label: 'annualApproval' }]);

  values: FormValues = { year: this.today.slice(0, 4), revenueForRate: '0', advances: '0', precedingLoss: '0' };
  adjustments: FormValues[] = [];
  mapping: Mapping[] = [];
  filing: FormValues = { purpose: 'statistical', acceptedOn: this.today };
  reserve: FormValues = { date: this.today };
  file: File | null = null;
  private checked = '';

  constructor() {
    void this.state.run(async () => {
      const [books, years] = await Promise.all([this.api.get<CompanyBooks>('/company/books'), this.api.get<number[]>('/company/annual')]);
      this.books.set(books);
      this.years.set(years);
      this.mapping = books.accounts.map(row => ({ account: row.code, name: row.name, group: initialGroups[row.code] ?? '', aop: '' }));
    });
  }

  addAdjustment(): void { this.adjustments = [...this.adjustments, {}]; }
  removeAdjustment(row: FormValues): void { this.adjustments = this.adjustments.filter(candidate => candidate !== row); }
  upload(event: Event): void { this.file = (event.target as HTMLInputElement).files?.item(0) ?? null; }
  group(value: string): Message { return groups[value] ?? 'account'; }

  check(): Promise<void> {
    return this.state.run(async () => {
      const payload = this.payload();
      this.preview.set(await this.api.post<AnnualPreview>('/company/annual/preview', payload));
      this.checked = JSON.stringify(payload);
      this.saved.set(null);
    });
  }

  ready(): boolean {
    const report = this.preview();
    return !!report && report.asOf === report.year + '-12-31' && report.missingMappings.length === 0 && report.variances.length === 0
      && report.missingStockCounts.length === 0 && report.unpostedBankLines === 0 && !!this.values['inventoryEvidence']
      && !!this.values['approvalReference'] && !this.saved() && JSON.stringify(this.payload()) === this.checked;
  }

  close(): Promise<void> {
    return this.state.run(async () => {
      this.select(await this.api.post<AnnualClose>('/company/annual/close', this.payload()));
      this.years.set(await this.api.get<number[]>('/company/annual'));
    });
  }

  load(year: number): Promise<void> { return this.state.run(async () => this.select(await this.api.get<AnnualClose>(this.path(year)))); }

  allocate(record: AnnualClose): Promise<void> {
    return this.state.run(async () => this.select(await this.api.post<AnnualClose>(this.path(record.year) + '/reserve', this.reserve)));
  }

  recordFiling(record: AnnualClose): Promise<void> {
    return this.state.run(async () => {
      const saved = await this.api.post<AnnualClose>(this.path(record.year) + '/filings', { ...this.filing, acknowledgement: await attachment(this.file) });
      this.select(saved);
      this.file = null;
    });
  }

  path(year: number): string { return '/company/annual/' + year; }
  private select(record: AnnualClose): void { this.saved.set(record); this.preview.set(record.report); }
  private payload() {
    return { ...this.values, year: Number(this.values['year']), revenueForRate: decimalInput(this.values['revenueForRate'] ?? ''),
      advances: decimalInput(this.values['advances'] ?? ''), precedingLoss: decimalInput(this.values['precedingLoss'] ?? ''),
      approvalReference: this.values['approvalReference'] ?? '', inventoryEvidence: this.values['inventoryEvidence'] ?? '',
      verifiedBoundaryRate: optionalDecimal(this.values['verifiedBoundaryRate']),
      accounts: this.mapping.filter(row => row.group).map(row => ({ account: row.account, group: row.group, aop: row.aop || null })),
      adjustments: this.adjustments.map(row => ({ ...row, amount: decimalInput(row['amount'] ?? ''), deduction: row['deduction'] === 'true' })),
    };
  }
}
