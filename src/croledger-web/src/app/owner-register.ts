import { Component, HostListener, inject, input, OnChanges, OnDestroy, output, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { Locale } from './locale';
import { reviewTrade, TradeReview } from './trade-review';

@Component({
  selector:'app-owner-register',
  imports:[MatButtonModule],
  styles:[':host{display:block;overflow-wrap:anywhere} section{padding:1rem;border:1px solid var(--line);border-radius:.7rem} p{margin:.5rem 0}'],
  template:`
    <section>
      <strong>{{tr('Obrtni registar','Trade Register')}}</strong>
      @if (available()) {
        <p>{{tr('Otvori službeni obrazac s OIB-om vlasnika. Potvrdi pretragu, otvori obrt i odaberi „Prenesi u CroLedger na pregled”.',
          'Open the official form with the owner OIB. Submit the search, open a trade and choose “Review in CroLedger”.')}}</p>
        <button mat-stroked-button type="button" [attr.data-register-id]="ticket" (click)="start($event)">
          {{tr('Otvori registar s mojim OIB-om','Open register with my OIB')}}
        </button>
        <div aria-live="polite">
          @if (phase()==='waiting') {
            <p>{{tr('Čekam odabir u registru. Poveznica vrijedi pet minuta.','Waiting for your selection. The link expires in five minutes.')}}</p>
          }
          @if (phase()==='failed') {
            <p role="alert">{{tr('Nije moguće potvrditi podatke. Pokušaj ponovno ili učitaj izvadak.','Cannot verify details. Retry or upload an extract.')}}</p>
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
      } @else {
        <p>{{tr('Za prijenos iz službenog pretraživača na localhost:8089 potreban je dodatak CroLedger za Chrome ili Edge. Možeš i učitati izvadak ispod.',
          'Register transfer on localhost:8089 requires the CroLedger extension for Chrome or Edge. You can also upload an extract below.')}}</p>
      }
    </section>
  `
})
export class OwnerRegister implements OnChanges, OnDestroy {
  readonly locale=inject(Locale);
  readonly oib=input.required<string>();
  readonly reviewed=output<{name:string;address:string}>();
  readonly phase=signal<'idle'|'waiting'|'failed'>('idle');
  readonly record=signal<TradeReview|null>(null);
  ticket='';
  private until=0;
  private timer?: ReturnType<typeof setTimeout>;
  available() { return document.documentElement.dataset['croledgerTrade']==='1'; }
  tr(hr:string,en:string) {return this.locale.language()==='hr'?hr:en;}

  ngOnChanges() { this.reset(); }
  ngOnDestroy() { clearTimeout(this.timer); }

  private reset() {
    clearTimeout(this.timer);
    this.ticket='';
    this.record.set(null);
    this.phase.set('idle');
  }

  start(event:MouseEvent) {
    this.reset();
    this.ticket=crypto.randomUUID();
    (event.currentTarget as HTMLButtonElement).dataset['registerId']=this.ticket;
    this.until=Date.now()+300000;
    this.timer=setTimeout(() => {
      this.ticket='';
      this.phase.set('failed');
    },300000);
    this.phase.set('waiting');
  }

  @HostListener('window:message',['$event'])
  receive(event:MessageEvent) {
    if (event.source!==window || event.origin!==location.origin || !this.ticket ||
        event.data?.type!=='croledger-trade' || event.data.id!==this.ticket) return;
    if (event.data.status==='ready' || event.data.status==='reviewing') return;
    clearTimeout(this.timer);
    this.ticket='';
    try {
      if(event.data.status!=='result' || Date.now()>this.until) throw new Error();
      const {owner,seat,activities}=event.data.data;
      this.record.set(reviewTrade(this.oib(),owner,seat,activities));
      this.phase.set('idle');
    } catch { this.phase.set('failed'); }
  }

  apply() {
    const entry=this.record();
    if (!entry || entry.end || entry.status!=='U radu') return;
    this.reviewed.emit({name:entry.name,address:entry.street+', '+entry.town});
    this.reset();
  }
}
