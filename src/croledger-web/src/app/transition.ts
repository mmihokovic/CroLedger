import { NgTemplateOutlet } from '@angular/common';
import { Component, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, Currency, RequestState } from './api';
import { Locale, Message } from './locale';

type Crossing = { date: string; beforeEur: string; changeEur: string; afterEur: string; excessEur: string; limitEur: string };
type Facts = {
  year: number; rules: string; flat: boolean; active: boolean; registration: string | null;
  registrationEvidence: string | null; receipts: Crossing | null; domestic: Crossing | null;
  schedule: { lostOn: string | null; vatFrom: string | null; booksFrom: string | null;
    advancesFrom: string | null; assessmentBy: string | null };
  payments: { id: string; invoiceId: string | null; number: string; reference: string; amount: string;
    currency: Currency; euroAmount: string; euroPerUnit: string; rateDate: string | null; rateEvidence: string | null }[];
  supplies: { source: string; number: string; amountEur: string; note: string }[];
  supplyEvidence: string | null;
};
type Task = {
  key: 'rpo' | 'ppdv'; dates: { trigger: string; eighthDay: string; proposedDue: string } | null;
  stage: string; timing: string; confirmedDue: string | null; lastOn: string | null; correction: boolean; changed: boolean;
};
export type Transition = {
  version: number; source: string; facts: Facts; acknowledged: boolean; tasks: Task[];
  history: { version: number; task: string; action: string; on: string; evidence: string; actor: string;
    savedAt: string; confirmedDue: string | null; facts: Facts; source: string }[];
};
type Edit = { id: string; expectedVersion: number; source: string; task: string; action: string; on: string;
  evidence: string; confirmedDue: string | null; earliest: string };

@Component({
  selector: 'app-transition',
  imports: [NgTemplateOutlet, FormsModule, RouterLink, MatButtonModule],
  templateUrl: './transition.html',
  styles: [`
    .case { margin: 1rem 0; border-top: 1px solid var(--line); padding-top: .75rem; overflow-wrap: anywhere; }
    .task { border-left: 4px solid #aa731b; padding: .6rem .9rem; margin-block: .8rem; background: #fffaed; }
    .late { border-color: #b43329; background: #fff3f1; }
    .done { border-color: #147962; background: #edf8f5; }
    p { margin-block: .45rem; }
    summary { cursor: pointer; font-weight: 650; }
    details, .actions, form { margin-block: .8rem; }
    dl { display:grid; grid-template-columns: repeat(auto-fit,minmax(min(13rem,100%),1fr)); gap: .75rem; }
    dd { margin: 0; font-weight: 600; }
    .actions { display: flex; flex-wrap: wrap; gap: .6rem; }
    .audit { border-top: 1px solid var(--line); padding: .5rem 0; }
    .form-grid label { min-width: 0; }
  `],
})
export class TransitionPanel {
  private readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly view = input.required<Transition>();
  readonly today = input.required<string>();
  readonly locked = input.required<boolean>();
  readonly complete = input.required<boolean>();
  readonly compact = input(false);
  readonly updated = output<void>();
  readonly editing = signal<Edit | null>(null);
  readonly saved = signal(false);
  readonly state = new RequestState();
  readonly labels: Record<string, Message> = {
    amend: 'caseAmended', rpo: 'caseRpo', ppdv: 'casePpdv', open: 'caseOpen', review: 'caseReview', file: 'caseFiled',
    receive: 'caseReceived', decide: 'caseDecided', resolve: 'caseResolution', register: 'caseRegistered',
    remove: 'caseRemoved', acknowledge: 'caseSeen', detected: 'caseDetected', recalculated: 'caseRecalculated',
    late: 'caseLate', today: 'caseDue', upcoming: 'caseSoon', filed: 'caseSent', verify: 'caseCheck',
  };
  readonly actions: Record<string, Message> = {
    amend: 'caseAmend', review: 'caseReviewDo', file: 'caseFileDo', receive: 'caseReceiveDo', decide: 'caseDecideDo',
    register: 'caseRecord', remove: 'caseRemove', resolve: 'caseResolve', acknowledge: 'caseAck',
  };
  readonly next: Record<string, string> = { open: 'review', review: 'file', file: 'receive', receive: 'decide' };
  money(amount: string) { return this.locale.money(amount, 'EUR'); }
  lateFiling(task: Task) {
    if (!task.confirmedDue) return false;
    const filed = this.view().history.find(h => h.task === task.key && h.action === 'file');
    return task.timing === 'filed' && !!filed && filed.on > task.confirmedDue;
  }
  begin(action: string, task?: Task) {
    const v = this.view();
    this.state.error.set(null);
    this.saved.set(false);
    this.editing.set({
      id: crypto.randomUUID(), expectedVersion: v.version, source: v.source, action, task: task?.key ?? 'case',
      on: action === 'register' ? '' : this.today(), evidence: '',
      earliest: task?.lastOn ?? task?.dates?.trigger ?? v.facts.year + '-01-01',
      confirmedDue: action === 'amend' ? null : task?.confirmedDue ?? task?.dates?.proposedDue ?? null,
    });
    if (action === 'acknowledge') void this.save();
  }
  save() {
    return this.state.run(async () => {
      const row = this.editing();
      if (!row) return;
      const { id, expectedVersion, source, task, action, on, evidence, confirmedDue } = row;
      await this.api.post('/tax/limits/' + this.view().facts.year + '/transition',
        { id, expectedVersion, source, task, action, on, evidence: evidence.trim(), confirmedDue });
      this.editing.set(null);
      this.saved.set(true);
      this.updated.emit();
    });
  }
}
