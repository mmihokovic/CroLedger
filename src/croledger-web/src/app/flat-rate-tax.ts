import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Api, decimalInput, RequestState } from './api';
import { attachment } from './company-fields';
import { Locale, Message } from './locale';

import { regimes, TradePeriod, TradeYear } from './trade-profile';

type Relief = '' | 'none' | 'vukovar' | 'assistedArea' | 'firstGroupIsland';

interface Facts {
  holderIncomeEur?: string | null;
  decisionEvidence?: string | null;
  from: string;
  to: string;
  cashEur: string;
  nonCashEur: string;
  paidTaxEur: string;
  advancePaymentsVersion: string | null;
  relief: Relief;
  reliefEvidence: string;
  kprEvidence: string;
  paymentEvidence: string;
  confirmed: boolean;
}

export interface Filer {
  firstName: string;
  lastName: string;
  town: string;
  street: string;
  houseNumber: string;
  activityName: string;
  activityCode: string;
  activityAddress: string;
}

interface Preview {
  facts: Omit<Facts, 'reliefEvidence'> & { reliefEvidence: string | null };
  rules: string;
  canSave: boolean;
  amounts: {
    activeMonths: number; bracket: number; annualisedReceiptsEur: string; taxBaseEur: string;
    grossTaxEur: string; reliefEur: string; taxEur: string; monthlyTaxEur: string; toPayEur: string; overpaidEur: string;
  };
}

interface Report {
  correctsId: string | null;
  id: string;
  year: number;
  savedAt: string;
  preview: Preview;
  filer: Filer;
  filing: { filedOn: string; reference: string; fileName: string } | null;
  kprChanged: boolean;
  advancePaymentsChanged: boolean;
}

interface TaxYear {
  profile: TradeYear;
  annualPeriod: TradePeriod | null;
  year: number;
  recordedCashEur: string;
  recordedNonCashEur: string;
  reports: Report[];
  advancePayments: { amountEur: string; version: string } | null;
}

@Component({
  imports: [FormsModule, MatButtonModule, RouterLink],
  templateUrl: './flat-rate-tax.html',
  styles: [`
    fieldset { display: grid; gap: .85rem; min-width: 0; border: 1px solid var(--line); border-radius: .6rem; padding: 1rem; }
    fieldset button { justify-self: start; }
    legend { font-weight: 650; }
    .summary-grid { margin-block: 1rem; }
    .archive-form { margin-top: 1rem; }
  `],
})
export class FlatRateTaxPage {
  private readonly api = inject(Api);
  private readonly requestedYear = Number(inject(ActivatedRoute).snapshot.queryParamMap.get('year'));
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly data = signal<TaxYear | null>(null);
  readonly preview = signal<Preview | null>(null);
  readonly saved = signal<Report | null>(null);
  readonly filingTarget = signal<Report | null>(null);
  readonly regimes = regimes;
  readonly years = [2027, 2026, 2025];
  readonly today = this.api.session()?.today ?? '';
  readonly demo = this.api.session()?.isDemo ?? false;
  readonly filerFields: { key: keyof Filer; label: Message; min: number; max: number }[] = [
    { key: 'firstName', label: 'posdFirstName', min: 2, max: 128 },
    { key: 'lastName', label: 'posdLastName', min: 2, max: 128 },
    { key: 'town', label: 'posdTown', min: 2, max: 128 },
    { key: 'street', label: 'posdStreet', min: 2, max: 128 },
    { key: 'houseNumber', label: 'posdHouseNumber', min: 1, max: 10 },
    { key: 'activityName', label: 'posdActivityName', min: 1, max: 160 },
    { key: 'activityCode', label: 'posdActivityCode', min: 1, max: 16 },
    { key: 'activityAddress', label: 'posdActivityAddress', min: 1, max: 250 },
  ];

  year = this.years.includes(this.requestedYear)
    ? this.requestedYear : (this.years.find(year => year <= Number(this.today.slice(0, 4))) ?? this.years[0]);
  facts = this.newFacts(this.year);
  filer: Filer = {
    firstName: '', lastName: '', town: '', street: '', houseNumber: '', activityName: '', activityCode: '', activityAddress: '',
  };
  filedOn = this.today;
  reference = '';
  file: File | null = null;
  correctsId: string | null = null;
  private reportId: string | null = null;

  constructor() { void this.load(); }

  load(): Promise<void> {
    return this.state.run(async () => {
      const current = await this.api.get<TaxYear>(this.path(this.year));
      this.data.set(current);
      this.facts = this.newFacts(current.year);
      this.correctsId = null;
      if (current.annualPeriod) {
        const { from, to, relief } = current.annualPeriod;
        Object.assign(this.facts, { from, to, relief });
      }
      this.invalidate();
      this.filingTarget.set(null);
    });
  }

  copyKpr(view: TaxYear): void {
    this.facts.cashEur = view.recordedCashEur;
    this.facts.nonCashEur = view.recordedNonCashEur;
    this.facts.confirmed = false;
    this.invalidate();
  }

  copyAdvances(year: number): Promise<void> {
    return this.state.run(async () => {
      const current = await this.api.get<TaxYear>(this.path(year));
      this.data.set(current);
      this.facts.paidTaxEur = current.advancePayments?.amountEur ?? '';
      this.facts.advancePaymentsVersion = current.advancePayments?.version ?? null;
      this.facts.confirmed = false;
      this.invalidate();
    });
  }

  enterPaidAmount(): void {
    this.facts.advancePaymentsVersion = null;
    this.facts.confirmed = false;
    this.invalidate();
  }

  invalidate(): void {
    this.preview.set(null);
    this.saved.set(null);
    this.reportId = null;
  }

  calculate(year: number): Promise<void> {
    return this.state.run(async () => {
      this.preview.set(null);
      this.preview.set(await this.api.post<Preview>(this.path(year) + '/preview', {
        ...this.facts,
        holderIncomeEur: decimalInput(this.facts.holderIncomeEur ?? '') || null,
        cashEur: decimalInput(this.facts.cashEur),
        nonCashEur: decimalInput(this.facts.nonCashEur),
        paidTaxEur: decimalInput(this.facts.paidTaxEur),
      }));
      this.reportId ??= crypto.randomUUID();
    });
  }

  save(year: number): Promise<void> {
    return this.state.run(async () => {
      const preview = this.preview();
      if (!preview || !this.reportId) return;
      const report = await this.api.post<Report>(this.path(year) + '/reports', {
        id: this.reportId, correctsId: this.correctsId, facts: preview.facts, filer: this.filer,
      });
      this.updateReport(report);
      this.saved.set(report);
    });
  }

  correct(report: Report): void {
    this.filer = { ...report.filer };
    this.facts = { ...report.preview.facts, reliefEvidence: report.preview.facts.reliefEvidence ?? '', confirmed: false };
    this.correctsId = report.id;
    this.invalidate();
    window.scrollTo(0, 0);
  }

  beginFiling(report: Report): void {
    this.filedOn = this.today;
    this.reference = '';
    this.file = null;
    this.filingTarget.set(report);
  }

  recordFiling(): Promise<void> {
    return this.state.run(async () => {
      const report = this.filingTarget();
      if (!report) return;
      const saved = await this.api.post<Report>(this.reportPath(report) + '/filing', {
        filedOn: this.filedOn, reference: this.reference, acknowledgement: await attachment(this.file, 'posdAcknowledgement'),
      });
      this.updateReport(saved);
      this.filingTarget.set(null);
    });
  }

  selectFile(event: Event): void { this.file = (event.target as HTMLInputElement).files?.item(0) ?? null; }

  reportPath(report: Report): string { return this.path(report.year) + '/reports/' + report.id; }

  private path(year: number): string { return '/tax/flat-rate/' + year; }

  private updateReport(report: Report): void {
    this.data.update(current => {
      if (!current) return current;
      const previous = current.reports.find(item => item.id === report.id);
      const updated = previous ? {
        ...report, kprChanged: previous.kprChanged, advancePaymentsChanged: previous.advancePaymentsChanged,
      } : report;
      return { ...current, reports: [updated, ...current.reports.filter(item => item.id !== report.id)] };
    });
  }

  private newFacts(year: number): Facts {
    return { from: year + '-01-01', to: year + '-12-31', cashEur: '', nonCashEur: '', paidTaxEur: '',
      advancePaymentsVersion: null, relief: '', reliefEvidence: '', kprEvidence: '', paymentEvidence: '', confirmed: false };
  }
}
