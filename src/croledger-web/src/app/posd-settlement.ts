import { afterNextRender, Component, ElementRef, inject, Injector, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Api, decimalInput, FlatRateTaxPayment, RequestState } from './api';
import { Locale, Message } from './locale';

type MovementKind = 'refund' | 'reallocation';
type Posting = Pick<FlatRateTaxPayment, 'id' | 'amountEur' | 'pkkReference' | 'bankReference' | 'correction'>;
type Movement = Posting & { kind: MovementKind; bookedOn: string; destination: string | null };
interface Confirmation { id: string; version: number; asOf: string; amountEur: string; evidence: string }
interface CreditBalance { confirmations: Confirmation[]; movements: Movement[]; remainingEur: string }

interface Filing {
  reportId: string;
  filedOn: string;
  filingReference: string;
  amountDueEur: string;
  paidEur: string;
  outstandingEur: string | null;
  payments: FlatRateTaxPayment[];
  overpaidEur: string;
  credit: CreditBalance | null;
}

interface FilingReview {
  id: string;
  version: number;
  reportId: string;
  confirmedOn: string;
  dueOn: string | null;
  evidence: string;
}

interface SettlementYear {
  year: number;
  filings: Filing[];
  applicableReportId: string | null;
  activeReview: FilingReview | null;
  filingReviews: FilingReview[];
}

type Editor =
  | { kind: 'payment'; reportId: string; id: string; paidOn: string; amountEur: string; pkkReference: string; bankReference: string }
  | { kind: 'creditConfirmation'; reportId: string; id: string; expectedVersion: number; asOf: string; amountEur: string; evidence: string }
  | { kind: 'creditMovement'; reportId: string; id: string; movement: MovementKind; bookedOn: string; earliest: string;
      amountEur: string; pkkReference: string; bankReference: string; destination: string }
  | { kind: 'filingReview'; reportId: string; id: string; expectedVersion: number; reviewedReportIds: string[];
      confirmedOn: string; dueOn: string; evidence: string }
  | { kind: 'correction'; reportId: string; id: string; posting: Posting; creditMovement: boolean; reason: string };

@Component({
  imports: [FormsModule, MatButtonModule, RouterLink],
  templateUrl: './posd-settlement.html',
  styles: [`
    .filing-ref, td small { overflow-wrap: anywhere; }
    .settlement-summary { display: flex; flex-wrap: wrap; column-gap: 2rem; row-gap: .6rem; }
    .settlement-summary dt { color: var(--muted); font-size: .9rem; }
    .settlement-summary dd { margin: .15rem 0 0; font-weight: 600; }
    .credit-movements, details { margin-top: 1rem; }
    details summary { cursor: pointer; }
  `],
})
export class PosdSettlementPage {
  private readonly api = inject(Api);
  private readonly requestedYear = Number(inject(ActivatedRoute).snapshot.queryParamMap.get('year'));
  private readonly injector = inject(Injector);
  private readonly editorHeading = viewChild<ElementRef<HTMLElement>>('editorHeading');
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly data = signal<SettlementYear | null>(null);
  readonly editor = signal<Editor | null>(null);
  readonly years = [2026, 2025];
  readonly today = this.api.session()?.today ?? '';
  year = this.years.includes(this.requestedYear) ? this.requestedYear :
    (this.years.find(year => year <= Number(this.today.slice(0, 4))) ?? this.years[0]);

  constructor() { void this.load(); }

  load(): Promise<void> { return this.state.run(() => this.fetch(this.year)); }

  reviewFilings(view: SettlementYear): void {
    const current = view.activeReview;
    this.begin({
      kind: 'filingReview', reportId: current?.reportId ?? '', id: crypto.randomUUID(),
      expectedVersion: view.filingReviews[0]?.version ?? 0, reviewedReportIds: view.filings.map(filing => filing.reportId),
      confirmedOn: current?.confirmedOn ?? this.today, dueOn: current?.dueOn ?? '', evidence: current?.evidence ?? '',
    });
  }

  addPayment(filing: Filing): void {
    this.begin({
      kind: 'payment', reportId: filing.reportId, id: crypto.randomUUID(), paidOn: this.today,
      amountEur: '', pkkReference: '', bankReference: '',
    });
  }

  confirmCredit(filing: Filing): void {
    const current = filing.credit?.confirmations[0];
    this.begin({
      kind: 'creditConfirmation', reportId: filing.reportId, id: crypto.randomUUID(), expectedVersion: current?.version ?? 0,
      asOf: current?.asOf ?? this.today, amountEur: current?.amountEur ?? '', evidence: current?.evidence ?? '',
    });
  }

  addMovement(filing: Filing, movement: MovementKind, earliest: string): void {
    this.begin({
      kind: 'creditMovement', reportId: filing.reportId, id: crypto.randomUUID(), movement, bookedOn: this.today, earliest,
      amountEur: '', pkkReference: '', bankReference: '', destination: '',
    });
  }

  correctEntry(filing: Filing, posting: Posting, creditMovement = false): void {
    this.begin({ kind: 'correction', reportId: filing.reportId, id: crypto.randomUUID(), posting, creditMovement, reason: '' });
  }

  cancel(): void {
    this.editor.set(null);
    this.state.error.set(null);
  }

  save(year: number, entry: Editor): Promise<void> {
    return this.state.run(async () => {
      const path = this.path(year) + '/' + entry.reportId;
      switch (entry.kind) {
        case 'payment':
          await this.api.post(path + '/payments', {
            id: entry.id, paidOn: entry.paidOn, amountEur: decimalInput(entry.amountEur),
            pkkReference: entry.pkkReference, bankReference: entry.bankReference || null,
          });
          break;
        case 'creditConfirmation':
          await this.api.post(path + '/credit', {
            id: entry.id, expectedVersion: entry.expectedVersion, asOf: entry.asOf,
            amountEur: decimalInput(entry.amountEur), evidence: entry.evidence,
          });
          break;
        case 'creditMovement':
          await this.api.post(path + '/credit/movements', {
            id: entry.id, kind: entry.movement, bookedOn: entry.bookedOn, amountEur: decimalInput(entry.amountEur),
            pkkReference: entry.pkkReference, destination: entry.destination || null, bankReference: entry.bankReference || null,
          });
          break;
        case 'filingReview':
          await this.api.post(this.path(year) + '/filing-review', {
            id: entry.id, reportId: entry.reportId, expectedVersion: entry.expectedVersion,
            reviewedReportIds: entry.reviewedReportIds, confirmedOn: entry.confirmedOn,
            dueOn: entry.dueOn || null, evidence: entry.evidence,
          });
          break;
        case 'correction': {
          const entries = entry.creditMovement ? '/credit/movements' : '/payments';
          await this.api.post(path + entries + '/' + entry.posting.id + '/correct', { id: entry.id, reason: entry.reason });
          break;
        }
      }
      await this.fetch(year);
      this.editor.set(null);
    });
  }

  amountDue(filing: Filing): boolean { return Number(filing.amountDueEur) > 0; }

  showsCredit(filing: Filing): boolean { return Number(filing.overpaidEur) > 0; }

  excess(filing: Filing): boolean { return Number(filing.paidEur) > Number(filing.amountDueEur); }

  hasAvailableCredit(credit: CreditBalance): boolean { return Number(credit.remainingEur) > 0; }

  filing(view: SettlementYear, reportId: string): Filing | undefined {
    return view.filings.find(filing => filing.reportId === reportId);
  }

  hasOtherPkkEntries(view: SettlementYear): boolean {
    return view.filings.some(filing => filing.reportId !== view.applicableReportId &&
      (filing.payments.some(entry => entry.correction === null) || filing.credit !== null));
  }

  editorTitle(entry: Editor): Message {
    switch (entry.kind) {
      case 'payment': return 'advanceAddPayment';
      case 'creditConfirmation': return entry.expectedVersion ? 'posdCreditRevise' : 'posdCreditConfirm';
      case 'creditMovement': return entry.movement === 'refund' ? 'posdCreditRecordRefund' : 'posdCreditRecordReallocation';
      case 'filingReview': return 'posdFilingReviewChoose';
      case 'correction': return entry.creditMovement ? 'posdCreditCorrectMovement' : 'advanceCorrect';
    }
  }

  private begin(entry: Editor): void {
    this.state.error.set(null);
    this.editor.set(entry);
    afterNextRender({ write: () => this.editorHeading()?.nativeElement.focus() }, { injector: this.injector });
  }

  private async fetch(year: number): Promise<void> {
    this.data.set(await this.api.get<SettlementYear>(this.path(year)));
    this.year = year;
  }

  private path(year: number): string { return '/tax/flat-rate/' + year + '/settlement'; }
}
