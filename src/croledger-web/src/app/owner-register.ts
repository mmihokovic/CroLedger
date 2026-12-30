import { Component, inject, input, OnChanges, OnDestroy, output, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Locale } from './locale';
import type { TradeReview } from './trade-review';
import { Api, ApiError } from './api';
import { validOwner } from './owner-oib';

type Match=Pick<TradeReview,'mbo'|'name'|'status'>;
interface Results { search:string|null; matches:Match[] }

@Component({
  selector:'app-owner-register',
  imports:[MatButtonModule],
  styles:[':host{display:block;overflow-wrap:anywhere} section{padding:1rem;border:1px solid var(--line);border-radius:.7rem} p{margin:.5rem 0}'],
  template:`
    <section>
      <strong>{{tr('Obrtni registar','Trade Register')}}</strong>
      <div aria-live="polite">
        @if (phase()==='waiting') {
          <p>{{tr('Pretražujem Obrtni registar…','Searching the Trade Register…')}}</p>
        }
        @if (phase()==='empty') {
          <p>{{tr('Za taj OIB nema rezultata u registru.','No register matches for this OIB.')}}</p>
        }
        @if (phase()==='failed') {
          <p role="alert">{{tr('Registar nije dostupan ili podatke nije moguće potvrditi. Učitaj izvadak ili nastavi ručno.',
            'The register is unavailable or the details could not be verified. Upload an extract or continue manually.')}}</p>
        }
        @if (phase()==='limited') {
          <p role="alert">{{tr('Previše upita. Pričekaj prije ponavljanja.','Too many requests. Wait before retrying.')}}</p>
        }
        @if (phase()==='expired') {
          <p role="alert">{{tr('Pretraga je istekla. Pokreni je ponovno.','Search expired. Please search again.')}}</p>
        }
        @if (['empty','expired','limited','failed'].includes(phase())) {
          <button type="button" mat-button (click)="start()">{{locale.t('ownerRetry')}}</button>
        }
        @if (matches().length) {
          <p>{{tr('Odaberi obrt za pregled.','Choose a trade to review.')}}</p>
          @for (item of matches(); track item.mbo) {
            <button type="button" mat-stroked-button [disabled]="phase()==='loading'" (click)="choose(item)">
              {{item.name}} · MBO {{item.mbo}} · {{item.status}}
            </button>
          }
        }
        @if (phase()==='loading') {
          <p>{{tr('Provjeravam podatke obrta…','Checking trade details…')}}</p>
        }
          @if (record(); as entry) {
            <h3>{{entry.name}}</h3>
            <p>MBO {{entry.mbo}} · {{entry.status}} · {{locale.date(entry.start)}} @if(entry.end){ – {{locale.date(entry.end)}} }</p>
            <p>{{entry.street}}, {{entry.town}}</p>
            <strong>NKD 2025</strong>
            <ul>@for(item of entry.activities; track item.code){
              <li>{{item.code}} · {{item.name}} @if(item.primary){ <b>{{tr('Pretežita','Primary')}}</b> }</li>
            }</ul>
            @if (entry.end || entry.status!=='U radu') {
              <p>{{tr('Samo pregled. Obrt nije u radu.','Read-only. This trade is inactive.')}}</p>
            } @else {
              <p>{{tr('Primjena zamjenjuje naziv i adresu. Dopuni poštanski broj i provjeri podatke prije spremanja.',
                'Applying replaces the name and address. Add the postal code and review before saving.')}}</p>
              <button type="button" mat-flat-button (click)="apply()">{{locale.t('regUse')}}</button>
            }
          }
      </div>
    </section>
  `
})
export class OwnerRegister implements OnChanges, OnDestroy {
  readonly locale=inject(Locale);
  private readonly api=inject(Api);
  readonly oib=input.required<string>();
  readonly reviewed=output<{name:string;address:string}>();
  readonly phase=signal<'idle'|'waiting'|'loading'|'empty'|'failed'|'limited'|'expired'>('idle');
  readonly record=signal<TradeReview|null>(null);
  readonly matches=signal<Match[]>([]);
  private search:string|null=null;
  private revision=0;
  private timer?: ReturnType<typeof setTimeout>;
  tr(hr:string,en:string) {return this.locale.language()==='hr'?hr:en;}

  ngOnChanges() { this.start(); }
  ngOnDestroy() { this.reset(); }

  private reset() {
    this.revision++;
    clearTimeout(this.timer);
    this.search=null;
    this.matches.set([]);
    this.record.set(null);
    this.phase.set('idle');
  }

  private failed(error:unknown) {
    this.reset();
    this.phase.set(error instanceof ApiError && error.status===429 ? 'limited' :
      error instanceof ApiError && error.code==='tradeSearchExpired' ? 'expired' : 'failed');
  }

  start() {
    this.reset();
    const oib=this.oib();
    if (!validOwner(oib)) return;
    this.phase.set('waiting');
    const version=this.revision;
    this.timer=setTimeout(async()=>{
      try {
        const result=await this.api.post<Results>('/registry/owner/search',{oib});
        if (version!==this.revision) return;
        this.search=result.search;
        this.matches.set(result.matches);
        this.phase.set(result.matches.length?'idle':'empty');
      } catch(error) { if (version===this.revision) this.failed(error); }
    },350);
  }

  async choose(item:Match) {
    if (!this.search || !this.matches().includes(item) || this.phase()==='loading') return;
    const version=this.revision;
    this.record.set(null);
    this.phase.set('loading');
    try {
      const result=await this.api.post<TradeReview>('/registry/owner/select',{
        oib:this.oib(),search:this.search,mbo:item.mbo});
      if (version!==this.revision) return;
      if (result.mbo!==item.mbo || result.name!==item.name || result.status!==item.status) throw new Error();
      this.record.set(result);
      this.phase.set('idle');
    } catch(error) { if (version===this.revision) this.failed(error); }
  }

  apply() {
    const entry=this.record();
    if (!entry || entry.end || entry.status!=='U radu') return;
    this.reviewed.emit({name:entry.name,address:entry.street+', '+entry.town});
    this.reset();
  }
}
