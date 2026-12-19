import { Component, HostListener, inject, input, OnChanges, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, ApiError, Currency, decimalInput, RequestState } from './api';
import { Locale, Message } from './locale';
import { Transition, TransitionPanel } from './transition';

type Reading = {
  status: 'below' | 'near' | 'reached' | 'exceeded';
  totalEur: string; limitEur: string; remainingEur: string; excessEur: string;
  exceededOn: string | null; beforeEur: string | null; dayEur: string | null;
};
type Supply = { source: string; number: string; date: string; treatment: string; amountEur: string; note: string };
type Monitor = {
  transition: Transition;
  year: number; asOf: string; checkedAt: string; scope: string; locked: boolean;
  receipts: Reading; receiptCount: number; lastReceipt: string | null;
  crossingDay: { id: string; invoiceId: string | null; number: string; reference: string; currency: Currency;
    amount: string; euroAmount: string; euroPerUnit: string; rateDate: string | null }[];
  outstanding: { currency: Currency; amount: string; estimateEur: string | null }[];
  projectedEur: string | null; vat: Reading; complete: boolean; annualEstimate: string | null;
  version: number; source: string; through: string | null; evidence: string | null; lines: Supply[];
  reviewedAt: string | null; provisionalEur: string;
};

@Component({
  selector: 'app-limits',
  imports: [TransitionPanel, FormsModule, MatButtonModule, RouterLink],
  templateUrl: './limits.html',
  styles: [`
    section { overflow-wrap: anywhere; }
    .columns { display: grid; grid-template-columns: repeat(auto-fit,minmax(min(100%,19rem),1fr)); gap: .75rem; }
    .reading { min-width: 0; border: 1px solid var(--line); border-radius: .65rem; padding: 1rem; }
    .near, .reached { border-color: #b88117; background: #fffaed; }
    .exceeded { border-color: #bc453a; background: #fff5f4; }
    .exceeded h3, .exceeded .amount { color: #861d15; }
    .amount { font-size: 1.27rem; font-variant-numeric: tabular-nums; }
    .amount small { font-weight: normal; }
    .heading { display: flex; justify-content: space-between; gap: .45rem; flex-wrap: wrap; }
    .label { font-weight: 650; }
    summary { cursor: pointer; font-weight: 600; }
    progress { width: 100%; accent-color: #006f60; display: block; margin: .55rem 0; }
    .near progress, .reached progress { accent-color: #a56a02; }
    .exceeded progress { accent-color: #b43029; }
    .form-grid { padding: .8rem 0; border-top: 1px solid var(--line); }
    .form-grid label { min-width: 0; }
    .actions, details, .check, .notice, .success { margin-block: .75rem; }
    .links { margin-top: .75rem; display:flex; flex-wrap:wrap; gap:.9rem; }
    .editor { padding-top: 1rem; }
  `],
})
export class LimitsPanel implements OnChanges {
  private readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly year = input.required<number>();
  // The host replaces its view after a write, even if the selected year stays unchanged.
  readonly revision = input<unknown>();
  readonly compact = input(false);
  readonly carryOver = input(false);
  readonly state = new RequestState();
  readonly data = signal<Monitor | null>(null);
  readonly error = signal<string | null>(null);
  readonly editing = signal(false);
  readonly saved = signal(false);
  readonly labels: Record<Reading['status'], Message> = {
    below: 'limitsBelow', near: 'limitsNear', reached: 'limitsReached', exceeded: 'limitsExceeded',
  };
  private sequence = 0;
  private request = '';
  lines: Supply[] = [];
  evidence = '';
  checked = false;

  ngOnChanges() {
    if (this.editing() && this.data()?.year === this.year()) return;
    this.editing.set(false);
    this.saved.set(false);
    void this.refresh();
  }

  @HostListener('window:focus')
  onFocus() {
    if (!this.editing() && !this.state.busy()) void this.refresh();
  }

  async refresh() {
    const seq = ++this.sequence;
    const session = this.api.session();
    const year = this.year();
    if (this.data()?.year !== year) this.data.set(null);
    this.error.set(null);
    if (!session?.isAdmin || session.form !== 'obrt' || year < 2025 || year > 2027 ||
        year > Number(session.today.slice(0, 4))) return;
    try {
      const current = await this.api.get<Monitor>('/tax/limits/' + year);
      if (seq === this.sequence) this.data.set(current);
    } catch (e) {
      if (seq !== this.sequence) return;
      this.data.set(null);
      this.error.set(e instanceof ApiError ? e.code : 'unexpectedError');
    }
  }

  classified() { return this.lines.every(l => l.treatment !== 'pending'); }
  pending(v: Monitor) { return v.lines.filter(l => l.treatment === 'pending').length; }
  amount(value: string) { return this.locale.money(value, 'EUR'); }
  above(value: string | null, limit: string) { return value !== null && Number(value) > Number(limit); }
  differs(a: string, b: string) { return Number(a) !== Number(b); }
  vatRisk(v: Monitor) {
    return (!v.complete && Number(v.provisionalEur) >= Number(v.vat.limitEur) * .9) ||
      Number(v.annualEstimate) >= Number(v.vat.limitEur) * .9;
  }
  unresolved(v: Monitor) {
    return v.transition.tasks.filter(t => t.stage !== 'decide');
  }
  show(v: Monitor) {
    return !this.compact() || v.transition.tasks.length > 0 || v.receipts.status !== 'below' || v.vat.status !== 'below' ||
      !!v.vat.exceededOn || this.vatRisk(v);
  }

  edit(v: Monitor) {
    ++this.sequence;
    this.request = crypto.randomUUID();
    this.evidence = v.evidence ?? '';
    this.checked = false;
    this.saved.set(false);
    this.state.error.set(null);
    this.lines = v.lines.map(l => ({ ...l }));
    this.editing.set(true);
  }

  add(v: Monitor) {
    this.lines.push({ source: '', number: '', date: v.asOf, treatment: 'pending', amountEur: '', note: '' });
    this.checked = false;
  }

  manual(line: Supply) { return !line.source || line.source.startsWith('manual-'); }

  save(v: Monitor) {
    return this.state.run(async () => {
      if (!this.checked || !this.editing()) return;
      await this.api.post('/tax/limits/' + v.year + '/supplies', {
        id: this.request, expectedVersion: v.version, source: v.source, through: v.asOf,
        evidence: this.evidence.trim(), reviewed: this.checked,
        lines: this.lines.map(l => ({ ...l, amountEur: decimalInput(l.amountEur),
          source: this.manual(l) ? 'manual-' + l.number.trim() : l.source, number: l.number.trim() })),
      });
      this.editing.set(false);
      this.saved.set(true);
      await this.refresh();
    });
  }
}
