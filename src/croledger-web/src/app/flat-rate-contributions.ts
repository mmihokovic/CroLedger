import { NgTemplateOutlet } from '@angular/common';
import { afterNextRender, Component, computed, ElementRef, inject, Injector, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Api, decimalInput, RequestState } from './api';
import type { TradeYear } from './trade-profile';
import { Locale, Message } from './locale';

type Pension = 'firstOnly' | 'firstAndSecond';
interface Amounts { pensionFirst: string; pensionSecond: string; health: string }
interface Totals extends Amounts { total: string }
interface Calculation {
  insurance: 'mainActivity' | 'otherActivity';
  month: number | null;
  pension: Pension | '';
  basisEur: string;
}
interface Settlement { asOf: string; reference: string; paid: Amounts }
interface Facts {
  calculation: Calculation;
  dueOn: string;
  evidence: string;
  assessed: Amounts;
  settlement: Settlement | null;
}
interface Estimate { rules: string; amounts: Totals }
interface Period {
  id: string;
  version: number;
  facts: Facts & { assessed: Totals; settlement: (Settlement & { paid: Totals }) | null };
  estimate: Estimate;
  balance: Amounts | null;
  recordedAt: string;
}
interface Year {
  year: number; fullMonthBasisEur: string | null; periods: Period[]; profile: TradeYear;
  basis: { source: string; receiptsEur: string | null; evidence: string | null; averageEur: string | null; coefficient: string | null };
  expected: { month: number | null; days: number | null; basisEur: string | null; recorded: boolean }[];
}
interface Editor { id: string; expectedVersion: number; facts: Facts }

const blankAmounts = (): Amounts => ({ pensionFirst: '', pensionSecond: '0', health: '' });

@Component({
  imports: [FormsModule, MatButtonModule, RouterLink, NgTemplateOutlet],
  templateUrl: './flat-rate-contributions.html',
  styles: [`
    .contribution-form { margin-block: 1rem; }
    fieldset { border: 1px solid var(--line); border-radius: .6rem; padding: 1rem; margin-block: 1rem; min-width: 0; }
    legend { font-weight: 650; }
    .amounts { margin: 0; }
    .amounts div { display: flex; gap: .75rem; justify-content: space-between; white-space: nowrap; }
    .amounts dd { margin: 0; font-variant-numeric: tabular-nums; }
    td small { overflow-wrap: anywhere; }
  `],
})
export class FlatRateContributionsPage {
  private readonly api = inject(Api);
  private readonly requestedYear = Number(inject(ActivatedRoute).snapshot.queryParamMap.get('year'));
  private readonly injector = inject(Injector);
  private readonly editorHeading = viewChild<ElementRef<HTMLElement>>('editorHeading');
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly data = signal<Year | null>(null);
  readonly editor = signal<Editor | null>(null);
  readonly estimate = signal<Estimate | null>(null);
  readonly years = [2027, 2026, 2025];
  readonly sources: Record<string, Message> = {
    archive: 'tradeArchive', unknown: 'tradeMissing', external: 'tradeExternal',
    assessment: 'tradeAssessment', review: 'tradeReviewFilings', notRetrieved: 'tradeNotRetrieved',
  };
  readonly months = Array.from({ length: 12 }, (_, index) => index + 1);
  readonly today = this.api.session()?.today ?? '';
  readonly components: { key: keyof Amounts; label: Message }[] = [
    { key: 'pensionFirst', label: 'contributionPensionFirst' },
    { key: 'pensionSecond', label: 'contributionPensionSecond' },
    { key: 'health', label: 'contributionHealth' },
  ];
  readonly versions = computed(() => {
    const groups = new Map<number | null, Period[]>();
    for (const period of this.data()?.periods ?? []) {
      const month = period.facts.calculation.month;
      const records = groups.get(month) ?? [];
      records.push(period);
      groups.set(month, records);
    }
    return [...groups.values()];
  });

  year = this.years.includes(this.requestedYear)
    ? this.requestedYear : (this.years.find(year => year <= Number(this.today.slice(0, 4))) ?? this.years[0]);
  period = Number(this.today.slice(5, 7)) || 1;

  constructor() { void this.load(); }

  load(): Promise<void> { return this.state.run(() => this.fetch(this.year)); }

  begin(view: Year, month: number | null): void {
    this.state.error.set(null);
    this.estimate.set(null);
    const current = view.periods.find(row => row.facts.calculation.month === month);
    const facts: Facts = current ? structuredClone(current.facts) : {
      calculation: {
        month, insurance: month === null ? 'otherActivity' : 'mainActivity',
        pension: '', basisEur: view.expected.find(row => row.month === month)?.basisEur ??
          (month !== null && view.profile.demoDefault ? view.fullMonthBasisEur ?? '' : ''),
      },
      dueOn: '', evidence: '', assessed: blankAmounts(), settlement: null,
    };
    this.editor.set({ id: crypto.randomUUID(), expectedVersion: current?.version ?? 0, facts });
    afterNextRender({ write: () => this.editorHeading()?.nativeElement.focus() }, { injector: this.injector });
  }

  cancel(): void {
    this.editor.set(null);
    this.estimate.set(null);
    this.state.error.set(null);
  }

  setPension(facts: Facts, pension: Pension | ''): void {
    facts.calculation.pension = pension;
    this.estimate.set(null);
    if (pension === 'firstOnly') {
      facts.assessed.pensionSecond = '0';
      if (facts.settlement) facts.settlement.paid.pensionSecond = '0';
    }
  }

  includeSettlement(facts: Facts, include: boolean): void {
    facts.settlement = include ? facts.settlement ?? { asOf: this.today, reference: '', paid: blankAmounts() } : null;
  }

  calculate(year: number, calculation: Calculation): Promise<void> {
    return this.state.run(async () => this.estimate.set(await this.api.post<Estimate>(this.path(year) + '/preview', {
      ...calculation, basisEur: decimalInput(calculation.basisEur),
    })));
  }

  copyEstimate(facts: Facts, estimate: Estimate): void {
    const { pensionFirst, pensionSecond, health } = estimate.amounts;
    facts.assessed = { pensionFirst, pensionSecond, health };
  }

  save(year: number, entry: Editor): Promise<void> {
    return this.state.run(async () => {
      const facts = entry.facts;
      const settlement = facts.settlement;
      await this.api.post(this.path(year) + '/periods', {
        ...entry,
        facts: {
          ...facts,
          calculation: { ...facts.calculation, basisEur: decimalInput(facts.calculation.basisEur) },
          assessed: this.moneyInput(facts.assessed),
          settlement: settlement && { ...settlement, paid: this.moneyInput(settlement.paid) },
        },
      });
      await this.fetch(year);
      this.editor.set(null);
      this.estimate.set(null);
    });
  }

  periodName(month: number | null, year: number): string {
    return month === null ? this.locale.t('contributionAnnual') : String(month).padStart(2, '0') + '/' + year;
  }

  private moneyInput(values: Amounts): Amounts {
    return { pensionFirst: decimalInput(values.pensionFirst), pensionSecond: decimalInput(values.pensionSecond),
      health: decimalInput(values.health) };
  }

  private async fetch(year: number): Promise<void> {
    this.data.set(await this.api.get<Year>(this.path(year)));
    this.year = year;
  }

  private path(year: number): string { return '/tax/contributions/' + year; }
}
