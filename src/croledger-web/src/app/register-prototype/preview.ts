import { Component, inject, OnDestroy, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Locale } from '../locale';
import { validOwner } from '../owner-oib';
import { Details, Match, RegisterAdapter } from './adapter';
import { examples, simulation } from './fixtures';

type State = 'idle'|'invalid'|'unknown'|'searching'|'empty'|'matches'|'loading'|'failed'|'review'|'draft';

@Component({
  selector:'app-register-preview',
  imports:[FormsModule],
  templateUrl:'./preview.html',
  styleUrl:'./preview.scss',
})
export class RegisterPreview implements OnDestroy {
  readonly locale = inject(Locale);
  readonly scenarios = [
    [examples.multiple,'Dva obrta','Two trades'], [examples.single,'Jedan obrt','One trade'],
    [examples.empty,'Bez rezultata','No matches'], [examples.blocked,'Nedostupni detalji','Details unavailable'],
    [examples.mismatch,'Pogrešan vlasnik','Wrong owner'], [examples.partial,'Nepotpun popis','Partial list'],
  ];
  readonly state = signal<State>('idle');
  readonly rows = signal<Match[]>([]);
  readonly selected = signal<Details|null>(null);
  readonly steps = signal<string[]>([]);
  oib = '';
  draft = {name:'', street:'', town:'', postal:''};
  private version = 0;
  private search?: RegisterAdapter;
  private timer?: ReturnType<typeof setTimeout>;

  tr(hr:string,en:string) { return this.locale.language() === 'hr' ? hr : en; }

  ngOnDestroy() {
    clearTimeout(this.timer);
    this.version++;
  }

  change(value:string, retry=false) {
    if (value === this.oib && !retry) return;
    clearTimeout(this.timer);
    const version = ++this.version;
    this.oib = value;
    this.steps.set([]);
    this.rows.set([]);
    this.selected.set(null);
    this.draft = {name:'', street:'', town:'', postal:''};
    this.search = undefined;
    if (value.length < 11) return this.state.set('idle');
    if (!validOwner(value)) return this.state.set('invalid');
    if (!Object.values(examples).includes(value)) return this.state.set('unknown');
    this.state.set('searching');
    this.timer = setTimeout(async () => {
      const fixture = simulation();
      const adapter = new RegisterAdapter(req => {
        if (version !== this.version) throw new Error('Superseded');
        this.steps.update(steps => [...steps.slice(-15),req.method+' '+req.path.split('?id=')[0]]);
        return fixture(req);
      });
      try {
        const matches = await adapter.search(value);
        if (version !== this.version) return;
        this.search = adapter;
        this.rows.set(matches);
        this.state.set(matches.length ? 'matches' : 'empty');
        if (matches.length === 1) await this.choose(matches[0]);
      } catch {
        if (version === this.version) this.state.set('failed');
      }
    },300);
  }

  async choose(row:Match) {
    if (!this.search || !this.rows().includes(row) || this.state() === 'loading') return;
    const version = this.version;
    this.selected.set(null);
    this.state.set('loading');
    try {
      const record = await this.search.details(this.oib,row);
      if (version !== this.version) return;
      this.selected.set(record);
      this.state.set('review');
    } catch {
      if (version === this.version) this.state.set('failed');
    }
  }

  apply() {
    const record = this.selected();
    if (!record || record.status !== 'U radu' || record.end || this.state() !== 'review') return;
    this.draft = {name:record.name,street:record.street,town:record.town,postal:''};
    this.state.set('draft');
  }
}
