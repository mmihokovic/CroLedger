import { afterNextRender, Component, computed, ElementRef, inject, Injector, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Api, decimalInput, FlatRateTaxPayment, RequestState } from './api';
import { Locale, Message } from './locale';

interface Assessment {
  id: string;
  version: number;
  dueOn: string;
  amountEur: string;
  evidence: string;
}

interface Quarter {
  number: number;
  quarterEnd: string;
  assessments: Assessment[];
  payments: FlatRateTaxPayment[];
  paidEur: string;
  balanceEur: string | null;
  overdue: boolean;
}

interface AdvanceYear { year: number; quarters: Quarter[]; paidEur: string }

type Editor =
  | { kind: 'assessment'; quarter: number; id: string; expectedVersion: number; dueOn: string; amountEur: string; evidence: string }
  | { kind: 'payment'; quarter: number; id: string; paidOn: string; amountEur: string; pkkReference: string; bankReference: string }
  | { kind: 'correction'; quarter: number; id: string; payment: FlatRateTaxPayment; reason: string };

@Component({
  imports: [FormsModule, MatButtonModule, RouterLink],
  templateUrl: './flat-rate-advances.html',
  styles: [`
    .advance-edit { margin-block: 1rem; }
    td small { overflow-wrap: anywhere; }
    details { margin-top: .35rem; }
    details summary { cursor: pointer; }
    details ul { padding-inline-start: 1rem; }
  `],
})
export class FlatRateAdvancesPage {
  private readonly api = inject(Api);
  private readonly requestedYear = Number(inject(ActivatedRoute).snapshot.queryParamMap.get('year'));
  private readonly injector = inject(Injector);
  private readonly editorHeading = viewChild<ElementRef<HTMLElement>>('editorHeading');
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly data = signal<AdvanceYear | null>(null);
  readonly editor = signal<Editor | null>(null);
  readonly hasPayments = computed(() => this.data()?.quarters.some(quarter => quarter.payments.length) ?? false);
  readonly years = [2027, 2026, 2025];
  readonly today = this.api.session()?.today ?? '';
  year = this.years.includes(this.requestedYear)
    ? this.requestedYear : (this.years.find(year => year <= Number(this.today.slice(0, 4))) ?? this.years[0]);

  constructor() { void this.load(); }

  load(): Promise<void> { return this.state.run(() => this.fetch(this.year)); }

  editAssessment(quarter: Quarter): void {
    const current = quarter.assessments[0];
    this.begin({
      kind: 'assessment', quarter: quarter.number, id: crypto.randomUUID(), expectedVersion: current?.version ?? 0,
      dueOn: current?.dueOn ?? quarter.quarterEnd, amountEur: current?.amountEur ?? '', evidence: current?.evidence ?? '',
    });
  }

  addPayment(quarter: Quarter): void {
    this.begin({
      kind: 'payment', quarter: quarter.number, id: crypto.randomUUID(), paidOn: this.today,
      amountEur: '', pkkReference: '', bankReference: '',
    });
  }

  correctPayment(quarter: Quarter, payment: FlatRateTaxPayment): void {
    this.begin({ kind: 'correction', quarter: quarter.number, id: crypto.randomUUID(), payment, reason: '' });
  }

  cancel(): void {
    this.editor.set(null);
    this.state.error.set(null);
  }

  save(year: number, entry: Editor): Promise<void> {
    return this.state.run(async () => {
      const prefix = this.path(year) + '/' + entry.quarter;
      switch (entry.kind) {
        case 'assessment':
          await this.api.post(prefix + '/assessment', {
            id: entry.id, expectedVersion: entry.expectedVersion, dueOn: entry.dueOn,
            amountEur: decimalInput(entry.amountEur), evidence: entry.evidence,
          });
          break;
        case 'payment':
          await this.api.post(prefix + '/payments', {
            id: entry.id, paidOn: entry.paidOn, amountEur: decimalInput(entry.amountEur),
            pkkReference: entry.pkkReference, bankReference: entry.bankReference || null,
          });
          break;
        case 'correction':
          await this.api.post(prefix + '/payments/' + entry.payment.id + '/correct', { id: entry.id, reason: entry.reason });
          break;
      }
      await this.fetch(year);
      this.editor.set(null);
    });
  }

  status(quarter: Quarter): Message {
    if (quarter.balanceEur === null) return 'advanceUnconfirmed';
    const balance = Number(quarter.balanceEur);
    if (balance < 0) return 'advanceCredit';
    if (balance === 0) return 'advanceSettled';
    return quarter.overdue ? 'advanceOverdue' : 'advanceOpen';
  }

  private begin(entry: Editor): void {
    this.state.error.set(null);
    this.editor.set(entry);
    afterNextRender({ write: () => this.editorHeading()?.nativeElement.focus() }, { injector: this.injector });
  }

  private async fetch(year: number): Promise<void> {
    this.data.set(await this.api.get<AdvanceYear>(this.path(year)));
    this.year = year;
  }

  private path(year: number): string { return '/tax/flat-rate/' + year + '/advances'; }
}
