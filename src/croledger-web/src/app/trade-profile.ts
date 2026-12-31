import { SetupHelp } from './setup-help';
import { Entries } from './entries';
import { Component, inject, signal, output, input } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, DashboardData, decimalInput, RequestState, Taxpayer } from './api';
import { Locale, Message } from './locale';

export interface TradePeriod {
  from: string; to: string; regime: 'flatRate' | 'income' | 'profit';
  state: string; insurance: string; joint: boolean; vatStatus: string; vatIdentifier: string | null;
  relief: 'none' | 'vukovar' | 'assistedArea' | 'firstGroupIsland';
  activities: string; units: string; residence: string; evidence: string;
}
export interface TradeYear { version: number; periods: TradePeriod[]; demoDefault: boolean; hasFlatRate: boolean }
interface Prior { source: string; receiptsEur: string | null; evidence: string | null }
interface Revision {
  version: number; timeline: { periods: TradePeriod[]; prior2026: Prior | null }; actor: string; savedAt: string;
}
export const regimes: Record<TradePeriod['regime'], Message> = {
  flatRate: 'tradeFlat', income: 'tradeIncome', profit: 'tradeProfit',
};

@Component({
  selector:'app-trade-profile',
  imports: [SetupHelp,Entries, FormsModule, RouterLink, MatButtonModule],
  templateUrl: './trade-profile.html',
  styles: [`
    label:has([required]) {position:relative} label:has([required])::before {content:"*";color:#805000;position:absolute;left:-.55rem}
    fieldset { border: 0; min-width: 0; padding: 0; margin: 0; }
    [hidden]{display:none!important}
    .panel { margin-bottom: 1rem; }
    summary { cursor: pointer; font-weight: 600; }
    .history { overflow-wrap: anywhere; }
    .check { margin-block: 1rem; }
    input, select { min-width: 0; }
  `],
})
export class TradeProfilePage {
  private readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly history = signal<Revision[]>([]);
  readonly dashboard = signal<DashboardData | null>(null);
  readonly ready = signal(false);
  readonly saved = signal(false);
  readonly regimes = regimes;
  readonly updated=output<number>();
  readonly embedded=input(false);
  readonly showHistory=output<void>();
  selected=0;
  private request = crypto.randomUUID();
  periods: TradePeriod[] = [];
  prior: Prior = { source: 'archive', receiptsEur: null, evidence: null };
  reviewed = false;

  constructor() {
    void this.state.run(async () => {
      const [history, taxpayer, dashboard] = await Promise.all([
        this.api.get<Revision[]>('/tax/profile'), this.api.get<Taxpayer>('/taxpayer'), this.api.get<DashboardData>('/dashboard'),
      ]);
      this.dashboard.set(dashboard);
      this.history.set(history);
      const current = history[0]?.timeline;
      if (current) {
        this.periods = structuredClone(current.periods);
        this.prior = structuredClone(current.prior2026 ?? this.prior);
      } else {
        const year = this.api.session()!.today.slice(0, 4);
        this.periods = [{ from: year + '-01-01', to: '9999-12-31', regime: 'flatRate',
          state: 'active', insurance: '', joint: false, vatStatus: taxpayer.vatStatus === 'unknown' ? 'outsideRegister' : taxpayer.vatStatus,
          vatIdentifier: taxpayer.vatIdentifier, relief: 'none', activities: '', units: '', residence: '', evidence: '' }];
      }
      this.ready.set(true);
    });
  }

  change(): void {
    this.reviewed = false;
    this.saved.set(false);
    this.request = crypto.randomUUID();
  }

  defaultVat(p:TradePeriod) {
    if (p.regime==='flatRate' && !p.vatStatus) p.vatStatus='outsideRegister';
  }

  insuranceLabel(value:string) {
    return this.locale.t(value==='mainActivity'?'insuranceMain':value==='otherActivity'?'insuranceOther':
      value==='none'?'tradeNone':'unknown');
  }

  periodSummary(p:TradePeriod) {
    const end=p.to==='9999-12-31'?this.locale.t('ongoing'):p.to||this.locale.t('endMissing');
    return (p.from||'—')+' – '+end+' · '+this.locale.t(regimes[p.regime])+' · '+this.insuranceLabel(p.insurance);
  }

  changeState(p:TradePeriod,state:string) {
    p.state=state;
    if(state==='closed' && p.to==='9999-12-31')p.to='';
  }

  add(): void {
    this.change();
    const last = this.periods.at(-1)!;
    const day = new Date(last.to + 'T00:00:00Z');
    day.setUTCDate(day.getUTCDate() + 1);
    const from = day.toISOString().slice(0, 10);
    this.selected=this.periods.length;
    this.periods.push({ ...last, from, to: last.state==='closed'?'':'9999-12-31', evidence: '' });
  }

  save(): Promise<void> {
    return this.state.run(async () => {
      if (!this.reviewed) return;
      const periods = this.periods.map(p => ({ ...p, evidence:p.evidence.trim() || 'Ručna potvrda / Manual confirmation', vatIdentifier: p.vatIdentifier?.trim().toUpperCase() || null }))
        .sort((a, b) => a.from.localeCompare(b.from));
      const prior2026 = this.prior.source === 'archive' ? null : { ...this.prior,
        receiptsEur: this.prior.source === 'external' ? decimalInput(this.prior.receiptsEur ?? '') : null };
      await this.api.post('/tax/profile', { id: this.request, expectedVersion: this.history()[0]?.version ?? 0,
        timeline: { periods, prior2026 }, reviewed: true });
      const revisions = await this.api.get<Revision[]>('/tax/profile');
      this.history.set(revisions);
      this.periods = structuredClone(revisions[0].timeline.periods);
      this.change();
      this.saved.set(true);
      this.updated.emit(this.periods.length);
    });
  }
}
