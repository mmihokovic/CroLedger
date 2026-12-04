import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, decimalInput, RequestState } from './api';
import type { CompanyBooks } from './company-api';
import { CompanyField, CompanyFields, FormValues, optionalDecimal } from './company-fields';
import { Locale, Message } from './locale';

type Basis = 'employee' | 'employedDirector' | 'directorInsuredElsewhere' | 'directorWithoutInsurance' | 'foreignInsuredDirector';
interface Person { id: string; name: string; oib: string; address: string; municipalityCode: string; iban: string;
  basis: Basis; from: string; to: string | null; secondPillar: boolean; insuranceEvidence: string; }
interface Slip { person: Person; amounts: { gross: string; contributionBase: string; pensionOne: string; pensionTwo: string;
  incomeTax: string; health: string; net: string; cost: string; }; }
interface PayrollDocument { year: number; month: number; bookedOn: string; latestPayday: string; reference: string; payslips: Slip[]; }
interface Run { id: string; document: PayrollDocument; journalId: string; reversalId: string | null;
  filedOn: string | null; filingReference: string | null; }

@Component({
  imports: [FormsModule, MatButtonModule, CompanyFields, RouterLink, NgTemplateOutlet],
  templateUrl: './company-payroll.html',
})
export class CompanyPayrollPage {
  readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly today = this.api.session()?.today ?? '';
  readonly people = signal<Person[]>([]);
  readonly runs = signal<Run[]>([]);
  readonly books = signal<CompanyBooks | null>(null);
  readonly selected = signal<Run | null>(null);
  readonly preview = signal<PayrollDocument | null>(null);
  readonly editPerson = signal<FormValues | null>(null);
  readonly editRun = signal(false);
  overview: FormValues = {};
  accounts: FormValues = {};
  lines: FormValues[] = [];
  filing: FormValues = {};
  reverse: FormValues = {};
  private previewInput = '';
  readonly options = computed(() => this.books()?.accounts.filter(row => row.purpose === 'general')
    .map(row => ({ value: row.code, text: row.code + ' · ' + row.name })) ?? []);
  readonly personFields: CompanyField[] = [
    { key: 'name', label: 'employee' }, { key: 'oib', label: 'oib' }, { key: 'address', label: 'address' },
    { key: 'municipalityCode', label: 'municipalityCode' }, { key: 'iban', label: 'iban', optional: true },
    { key: 'basis', label: 'insuranceBasis', choices: (['employee', 'employedDirector', 'directorInsuredElsewhere',
      'directorWithoutInsurance', 'foreignInsuredDirector'] as Basis[]).map(basis => ({ value: basis, label: basis })) },
    { key: 'from', label: 'fromDate', type: 'date' }, { key: 'to', label: 'toDate', type: 'date', optional: true },
    { key: 'insuranceEvidence', label: 'insuranceEvidence' }, { key: 'secondPillar', label: 'secondPillar', type: 'checkbox' },
  ];
  readonly headerFields: CompanyField[] = [{ key: 'month', label: 'month', type: 'month' },
    { key: 'bookedOn', label: 'bookDate', type: 'date' }, { key: 'reference', label: 'bookReference' }];
  readonly accountFields = computed<CompanyField[]>(() => [
    ['wages', 'wagesAccount'], ['employerCost', 'healthExpense'], ['netPayable', 'netPayable'], ['incomeTax', 'taxPayable'],
    ['pensionOne', 'pensionOne'], ['pensionTwo', 'pensionTwo'], ['health', 'healthContribution'],
  ].map(([key, label]) => ({ key, label: label as Message, choices: this.options() })));
  readonly lineFields = computed<CompanyField[]>(() => [
    { key: 'personId', label: 'employee', choices: this.people().filter(row => row.basis === 'employee' || row.basis === 'employedDirector')
      .map(row => ({ value: row.id, text: row.name })) },
    { key: 'gross', label: 'grossPay', type: 'decimal' }, { key: 'workFraction', label: 'workFraction', type: 'decimal' },
    { key: 'hours', label: 'workedHours', type: 'decimal' }, { key: 'totalMonthlyGross', label: 'monthlyGross', type: 'decimal' },
    { key: 'allowance', label: 'allowance', type: 'decimal' }, { key: 'lowerRate', label: 'lowerRate', type: 'decimal' },
    { key: 'upperRate', label: 'upperRate', type: 'decimal' }, { key: 'taxEvidence', label: 'taxEvidence' },
    { key: 'recipientCode', label: 'recipientCode' }, { key: 'incomeCode', label: 'incomeCode' },
    { key: 'reviewedDirectorBase', label: 'reviewedDirectorBase', type: 'decimal', optional: true },
    { key: 'directorBaseEvidence', label: 'directorBaseEvidence', optional: true },
  ]);
  readonly filingFields: CompanyField[] = [{ key: 'filedOn', label: 'filedOn', type: 'date' }, { key: 'reference', label: 'filingReference' }];
  readonly reversalFields: CompanyField[] = [{ key: 'date', label: 'bookDate', type: 'date' }, { key: 'reason', label: 'reversalReason' }];

  constructor() {
    if (this.api.session()?.isAdmin) void this.state.run(async () => {
      const [people, runs, books] = await Promise.all([this.api.get<{profile: Person}[]>('/company/payroll/people'),
        this.api.get<Run[]>('/company/payroll/runs'), this.api.get<CompanyBooks>('/company/books')]);
      this.people.set(people.map(row => row.profile));
      this.runs.set(runs);
      this.books.set(books);
    });
  }

  person(profile?: Person): void {
    this.editPerson.set(profile ? { ...profile, to: profile.to ?? '', secondPillar: String(profile.secondPillar) } :
      { id: crypto.randomUUID(), basis: 'employee', from: this.today, secondPillar: 'true', iban: '' });
  }

  savePerson(input: FormValues): Promise<void> {
    return this.state.run(async () => {
      await this.api.put('/company/payroll/people', { ...input, iban: input['iban'] || '', to: input['to'] || null,
        secondPillar: input['secondPillar'] === 'true' });
      const people = await this.api.get<{profile: Person}[]>('/company/payroll/people');
      this.people.set(people.map(row => row.profile));
      this.editPerson.set(null);
    });
  }

  startRun(): void {
    const previous = new Date(this.today + 'T00:00:00Z');
    previous.setUTCDate(1);
    previous.setUTCMonth(previous.getUTCMonth() - 1);
    this.overview = { id: crypto.randomUUID(), month: previous.toISOString().slice(0, 7), bookedOn: this.today };
    this.accounts = {};
    this.lines = [];
    this.addLine();
    this.preview.set(null);
    this.editRun.set(true);
  }

  addLine(): void { this.lines = [...this.lines, { workFraction: '1', recipientCode: '0001', incomeCode: '0001', allowance: '600' }]; }
  removeLine(line: FormValues): void { this.lines = this.lines.filter(candidate => candidate !== line); }

  calculate(): Promise<void> {
    return this.state.run(async () => {
      const payload = this.payload();
      this.previewInput = JSON.stringify(payload);
      this.preview.set(await this.api.post<PayrollDocument>('/company/payroll/preview', payload));
    });
  }

  canPost(): boolean { return this.preview() !== null && JSON.stringify(this.payload()) === this.previewInput; }

  post(): Promise<void> {
    return this.state.run(async () => {
      const saved = await this.api.post<Run>('/company/payroll/runs', this.payload());
      await this.reload(saved);
      this.editRun.set(false);
      this.preview.set(null);
    });
  }

  select(run: Run): void {
    this.selected.set(run);
    this.filing = { filedOn: this.today };
    this.reverse = { date: this.today };
  }

  saveFiling(run: Run): Promise<void> {
    return this.state.run(async () => this.reload(await this.api.post<Run>(this.path(run) + '/filing', this.filing)));
  }

  reverseRun(run: Run): Promise<void> {
    return this.state.run(async () => this.reload(await this.api.post<Run>(this.path(run) + '/reverse', this.reverse)));
  }

  path(run: Run): string { return '/company/payroll/runs/' + run.id; }

  private async reload(run: Run): Promise<void> { this.runs.set(await this.api.get<Run[]>('/company/payroll/runs')); this.select(run); }
  private payload() {
    const [year, month] = (this.overview['month'] ?? '').split('-').map(Number);
    const keys = ['gross', 'workFraction', 'hours', 'allowance', 'lowerRate', 'upperRate', 'totalMonthlyGross'];
    return { ...this.overview, year, month, accounts: this.accounts, lines: this.lines.map(line => ({ ...line,
      ...Object.fromEntries(keys.map(key => [key, decimalInput(line[key] ?? '')])), reviewedDirectorBase: optionalDecimal(line['reviewedDirectorBase']),
    })) };
  }
}
