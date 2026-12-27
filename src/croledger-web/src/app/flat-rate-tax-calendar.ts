import { LimitsPanel } from './limits';
import { afterNextRender, Component, computed, ElementRef, inject, Injector, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Api, RequestState } from './api';
import { Locale, Message } from './locale';

import type { Coverage } from './revolut';

type Kind = 'advance' | 'monthlyContribution' | 'annualContribution' | 'posdFiling' | 'posdDifference' | 'posdCredit';
type Status = 'planned' | 'open' | 'dueToday' | 'overdue' | 'settled' | 'filed' | 'toConfirm' | 'toReconcile'
  | 'reviewFilings' | 'creditAvailable' | 'creditCleared';
type DateBasis = 'quarterEnd' | 'regulation' | 'law' | 'confirmed' | 'dateOfFiling';

interface CalendarEntry {
  kind: Kind;
  period: number | null;
  dueOn: string | null;
  dateBasis: DateBasis | null;
  status: Status;
  paidEur: string | null;
  assessedEur: string | null;
  outstandingEur: string | null;
  creditRemainingEur: string | null;
  evidence: string | null;
  outstandingContributions: { pensionFirst: string; pensionSecond: string; health: string } | null;
  reconciledOn: string | null;
  filedOn: string | null;
  filingReference: string | null;
}

interface Deadline { id: string; version: number; dueOn: string; evidence: string }
interface CalendarYear { year: number; hasPosdWorkflow: boolean; entries: CalendarEntry[]; confirmedDeadlines: Deadline[] }

@Component({
  imports: [LimitsPanel, FormsModule, MatButtonModule, RouterLink],
  templateUrl: './flat-rate-tax-calendar.html',
  styles: [`
    .deadline-editor { margin-block: 1rem; }
    td small { overflow-wrap: anywhere; }
    details { margin-top: 1rem; }
    details summary { cursor: pointer; }
    .calendar-complete { white-space: normal; }
    .balance span { white-space: nowrap; }
  `],
})
export class FlatRateTaxCalendarPage {
  private readonly api = inject(Api);
  private readonly requestedYear = Number(inject(ActivatedRoute).snapshot.queryParamMap.get('year'));
  private readonly injector = inject(Injector);
  private readonly deadlineHeading = viewChild<ElementRef<HTMLElement>>('deadlineHeading');
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly data = signal<CalendarYear | null>(null);
  readonly editor = signal<{ id: string; expectedVersion: number; dueOn: string; evidence: string } | null>(null);
  readonly months = Array.from({length:12},(_,i)=>i+1);
  private readonly requestedMonth = Number(inject(ActivatedRoute).snapshot.queryParamMap.get('month'));
  readonly month = signal(this.months.includes(this.requestedMonth) ? this.requestedMonth : 0);
  readonly bankState = new RequestState();
  readonly coverage = signal<Coverage|null>(null);
  account = 'MAIN';
  currency = 'GBP';
  readonly covered = computed(() => {
    const year = this.data()?.year;
    const month = this.month();
    if (!year || !month) return false;
    const days = new Date(Date.UTC(year,month,0)).getUTCDate();
    const prefix = year+'-'+String(month).padStart(2,'0')+'-';
    const windows = this.coverage()?.windows ?? [];
    for (let i=1;i<=days;i++) {
      const date=prefix+String(i).padStart(2,'0');
      if (!windows.some(w=>w.from && w.to && w.from<=date && date<=w.to)) return false;
    }
    return true;
  });
  checkBank() {
    this.coverage.set(null);
    const query=new URLSearchParams({account:this.account.trim(),currency:this.currency});
    return this.bankState.run(async()=>this.coverage.set(await this.api.get<Coverage>('/receipts/revolut/coverage?'+query)));
  }
  readonly onlyOpen = signal(false);
  readonly years = [2027, 2026, 2025];
  readonly entries = computed(() => {
    const month = this.month();
    const view = this.data();
    const rows = view?.entries.filter(e=>!month || !e.dueOn ||
      (Number(e.dueOn.slice(0,4))===view.year && Number(e.dueOn.slice(5,7))===month) ||
      (e.kind==='monthlyContribution' && e.period===month) ||
      (e.kind==='advance' && e.period!==null && e.period*3===month) ||
      (month===12 && e.kind.startsWith('posd'))) ?? [];
    return this.onlyOpen() ? rows.filter(row => row.status !== 'settled' && row.status !== 'filed' && row.status !== 'creditCleared') : rows;
  });
  readonly kinds: Record<Kind, Message> = {
    advance: 'calendarQuarterly',
    monthlyContribution: 'calendarMonthlyContribution',
    annualContribution: 'calendarAnnualContribution',
    posdFiling: 'calendarPosdFiling',
    posdDifference: 'calendarPosdDifference',
    posdCredit: 'calendarPosdCredit',
  };
  readonly statuses: Record<Status, Message> = {
    planned: 'calendarPlanned', open: 'calendarOpen', dueToday: 'calendarToday', overdue: 'calendarOverdue',
    settled: 'advanceSettled', filed: 'calendarFiled', toConfirm: 'calendarToConfirm',
    toReconcile: 'calendarReconcile', reviewFilings: 'calendarReviewFilings',
    creditAvailable: 'calendarCreditAvailable', creditCleared: 'calendarCreditCleared',
  };
  readonly sources: Record<DateBasis, Message> = {
    quarterEnd: 'advanceNominal', regulation: 'calendarLegalDate', law: 'calendarLegalDate',
    confirmed: 'calendarConfirmedDate', dateOfFiling: 'calendarFilingDate',
  };

  year = this.initialYear();

  constructor() { void this.load(); }

  load(): Promise<void> { return this.state.run(() => this.fetch(this.year)); }

  beginDeadline(entry: CalendarEntry, view: CalendarYear): void {
    this.state.error.set(null);
    const previous = view.confirmedDeadlines[0];
    this.editor.set({ id: crypto.randomUUID(), expectedVersion: previous?.version ?? 0,
      dueOn: entry.dueOn ?? '', evidence: previous?.evidence ?? '' });
    afterNextRender({ write: () => this.deadlineHeading()?.nativeElement.focus() }, { injector: this.injector });
  }

  cancel(): void {
    this.editor.set(null);
    this.state.error.set(null);
  }

  save(year: number): Promise<void> {
    return this.state.run(async () => {
      const current = this.editor();
      if (!current) return;
      await this.api.post(this.path(year) + '/posd-deadline', current);
      await this.fetch(year);
      this.editor.set(null);
    });
  }

  target(kind: Kind): string {
    if (kind === 'advance') return '/taxes/advances';
    if (kind === 'monthlyContribution' || kind === 'annualContribution') return '/taxes/contributions';
    if (kind === 'posdDifference' || kind === 'posdCredit') return '/taxes/settlement';
    return '/taxes';
  }

  private initialYear(): number {
    if (this.years.includes(this.requestedYear)) return this.requestedYear;
    const today = this.api.session()?.today ?? '';
    const calendarYear = Number(today.slice(0, 4));
    const requestedYear = today.slice(5, 7) === '01' ? calendarYear - 1 : calendarYear;
    return this.years.find(year => year <= requestedYear) ?? this.years.at(-1)!;
  }

  private async fetch(year: number): Promise<void> {
    this.data.set(await this.api.get<CalendarYear>(this.path(year)));
    this.year = year;
  }

  private path(year: number): string { return '/tax/calendar/' + year; }
}
