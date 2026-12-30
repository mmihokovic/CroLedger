import { PriorActivity } from './prior-activity';
import { SetupHelp } from './setup-help';
import { ActivatedRoute } from '@angular/router';
import { SetupSections, Section, Step } from './setup-sections';
import { SetupImportPage } from './setup-import';
import { TradeProfilePage } from './trade-profile';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { Api, decimalInput, GbpBankDetails, INVOICE_CURRENCIES, RequestState, Taxpayer, TaxpayerForm } from './api';
import { Locale } from './locale';
import { RegistryLookup } from './registry-lookup';

import { OwnerRegister } from './owner-register';
import { OwnerLookup } from './owner-lookup';
import { validOwner } from './owner-oib';

interface NumberPreview {
  year: number; series: string; previous: string | null; next: string | null; taken: boolean;
}

@Component({
  imports: [OwnerRegister,PriorActivity, SetupHelp,SetupSections,SetupImportPage,TradeProfilePage,RegistryLookup, FormsModule, MatButtonModule, RouterLink],
  template: `
    <div class="page-head"><h1>{{ locale.t('settings') }}</h1>
    </div>
    @if (state.error(); as code) { <p class="error" role="alert">{{ locale.error(code) }}</p> }
    @if (saved()) { <p role="status" class="success">{{ locale.t('saved') }}</p> }
    @if (details(); as taxpayer) {
      @if (manual(); as draft) {
        <app-setup-import [manual]="draft" (applied)="manualSaved()" (back)="returnToOwner($event)" />
      } @else {
      @if (guided(taxpayer) && firstSetup()) {
        <div class="actions">
          <a mat-stroked-button routerLink="/setup-import">{{ locale.t('setupAI') }}</a>
          <span>{{hr()?'Provjeri obrt pa nastavi na porezni profil i bankovne račune.':'Check business details, then continue to the tax profile and payment accounts.'}}</span>
        </div>
      }
      <section class="panel">
        @if (api.session()?.isDemo) { <p class="notice">{{ locale.t('demoProfile') }}</p> }
        <app-setup-sections [steps]="steps(taxpayer)" [selected]="section()" (selectedChange)="open($event)" [(collapsed)]="collapsed">
        @if (guided(taxpayer)) {
          @if (opened.has('history') && !firstSetup()){
            <div [hidden]="section()!=='history'">
              <app-prior-activity (billing)="open('billing')" />
              <p>{{locale.t(numberEdited()?'previewEdited':'previewSaved')}} · {{number()?.next??'—'}}</p>
            </div>
          }
          @if (opened.has('tax') && !firstSetup()) {
            <app-trade-profile [embedded]="true" (showHistory)="open('history')" [hidden]="section()!=='tax'" (updated)="periodCount=$event" />
          }
          <div [hidden]="section()!=='banks'">
            <a mat-stroked-button routerLink="/setup-import">{{ hr()?'Uvoz bankovnih podataka (JSON)':'Import bank details (JSON)' }}</a>
            @if (opened.has('banks') && !firstSetup()) {
              <app-setup-import [embedded]="true" (applied)="refreshBanks(taxpayer)" />
            }
          </div>
        }
        <div [hidden]="section()!=='business' && section()!=='billing'">
        <small>{{ locale.t('requiredStar') }}</small>
        <form #profile="ngForm" (input)="saved.set(false)" (change)="saved.set(false)" (ngSubmit)="save(taxpayer)">
          <fieldset [hidden]="section()!=='business'" class="form-grid profile-fields"  [disabled]="continuation.busy() || api.session()?.isDemo || !api.session()?.isAdmin">
            @if (firstSetup() && taxpayer.form==='obrt' && api.session()?.tradeRegisterEnabled) {
              <label class="wide">
                <input type="checkbox" name="onlineTrade" [ngModel]="online" (ngModelChange)="toggleRegister(taxpayer,$event)">
                {{hr()?'Pošalji valjani OIB vlasnika Obrtnom registru za automatsku pretragu. Isključi za lokalne dokumente.':
                  'Send the valid owner OIB to the Trade Register for automatic search. Turn off to use local documents.'}}
              </label>
            }
            @if (firstSetup() && taxpayer.form==='obrt' && !api.session()?.tradeRegisterEnabled &&
                 api.session()?.isAdmin && !api.session()?.isDemo) {
              <small class="wide">{{hr()?'Izravni dohvat iz Obrtnog registra je isključen. OIB se provjerava samo u lokalnim dokumentima.':
                'Direct Trade Register lookup is off. Only local documents are searched by owner OIB.'}}</small>
            }
            <label>{{ locale.t('legalForm') }}
              <select name="form" [disabled]="!firstSetup() && guided(taxpayer)" [ngModel]="taxpayer.form" (ngModelChange)="selectForm(taxpayer, $event)">
                <option value="obrt">{{ locale.t('obrt') }}</option><option value="jdoo">{{ locale.t('jdoo') }}</option>
              </select>
            </label>
            <div><label>{{ locale.t(taxpayer.form === 'obrt' ? 'ownerOib' : 'oib') }}
              <input name="oib" required maxlength="11" inputmode="numeric" pattern="[0-9]{11}"
                [ngModel]="taxpayer.oib" (ngModelChange)="changeOib(taxpayer,$event)">
              @if (taxpayer.form === 'obrt' && taxpayer.oib.length === 11 && !validOwner(taxpayer.oib)) {
                <small class="error" role="alert">{{ locale.t('ownerInvalid') }}</small>
              }
            </label><app-setup-help field="oib" /></div>
            @if (firstSetup() && taxpayer.form==='obrt' && validOwner(taxpayer.oib) &&
                online && api.session()?.tradeRegisterEnabled && !api.session()?.isDemo && api.session()?.isAdmin) {
              <app-owner-register class="wide" [oib]="taxpayer.oib"
                (reviewed)="owner.applyReviewed(taxpayer,$event)" />
            }
            @if (owner.status(); as status) {
              <section class="wide" aria-live="polite">
                <p>{{ locale.t(status) }}</p>
                @if (status === 'ownerMissing' || status === 'ownerUnavailable') {
                  <button type="button" mat-button (click)="owner.start(taxpayer)">{{ locale.t('ownerRetry') }}</button>
                  <a href="https://portor.gov.hr/index.php/pretrazivanje-obrta/" target="_blank" rel="noopener noreferrer">{{ locale.t('regTrade') }}</a>
                }
                @if (owner.entries().length > 1) {
                  <p>{{ locale.t('regChoose') }}</p>
                  @for (item of owner.entries(); track $index) {
                    <button mat-button type="button" (click)="owner.choose(taxpayer,item)">MBO {{ item.number }} · {{ item.name }} · {{ item.place }} · {{ item.status }}</button>
                  }
                }
                @if (owner.selected(); as e) {
                  @if (e.certificate) { <p>{{ locale.t('ownerCertificate') }}</p> }
                  <strong>MBO {{ e.number }} · {{ e.name }} · {{ owner.address(e) }}</strong>
                  @if (e.status) { <p>{{ locale.t('status') }} · {{ e.status }}</p> }
                  @if (e.activity) { <p>{{ locale.t('regActivity') }} · {{ e.activity }}</p> }
                  @if (e.started) { <p>{{ locale.t('regDate') }} · {{ e.started }}</p> }
                  @if (taxpayer.name !== e.name || (owner.address(e) && taxpayer.address !== owner.address(e))) {
                    <button mat-button type="button" (click)="owner.choose(taxpayer,e,true)">{{ locale.t('regUse') }}</button>
                  }
                }
              </section>
            }
            <label>{{ locale.t('name') }}<input name="name" required maxlength="150" [(ngModel)]="taxpayer.name"></label>
            @if (taxpayer.form === 'obrt' && !api.session()?.isDemo && api.session()?.isAdmin) {
              <app-registry-lookup class="wide" [owner]="true" [initialOwner]="firstSetup()" [oib]="taxpayer.oib" [currentName]="taxpayer.name"
                [currentAddress]="taxpayer.address" (applyEntry)="owner.applyReviewed(taxpayer,$event)" />
            }
            <div><label>{{ locale.t('supplierVatIdentifier') }}
              <input name="vatIdentifier" maxlength="32" [(ngModel)]="taxpayer.vatIdentifier">
              <small>{{ locale.t('supplierVatHelp') }}</small>
            </label><app-setup-help field="vatId" /></div>
            <label class="wide">{{ locale.t('address') }}<textarea name="address" required maxlength="250" [(ngModel)]="taxpayer.address"></textarea></label>
            <div><label>{{ locale.t('vatStatus') }}
              <select name="vat" [(ngModel)]="taxpayer.vatStatus">
                <option value="unknown">{{ locale.t('unknown') }}</option>
                <option value="outsideRegister">{{ locale.t('outsideRegister') }}</option>
                <option value="registered">{{ locale.t('registered') }}</option>
              </select>
            </label><app-setup-help field="vat" /></div>
            <label>{{ locale.t('email') }}<input type="email" name="email" required email maxlength="150" [(ngModel)]="taxpayer.email"></label>
          </fieldset>
          <fieldset [hidden]="section()!=='billing'" class="form-grid profile-fields" [disabled]="continuation.busy() || api.session()?.isDemo || !api.session()?.isAdmin">
            <h3 class="wide">{{ locale.t('invoiceDefaults') }}</h3>
            <div><label>{{ locale.t('series') }}<input name="series" required maxlength="12" pattern="[A-Za-z0-9]+" [(ngModel)]="taxpayer.series" (ngModelChange)="preview(taxpayer)"></label><app-setup-help field="series" /></div>
            <div><label>{{ locale.t('firstNumber') }}<input type="number" name="firstNumber" required min="1" max="999999" step="1" [(ngModel)]="taxpayer.firstNumber" (ngModelChange)="preview(taxpayer)"></label><app-setup-help field="firstNumber" /></div>
            @if (taxpayer.form === 'obrt' && api.session()?.isAdmin) {
              <div class="wide">
                <div aria-live="polite">
                  @if (number(); as n) {
                    <strong>{{ locale.t(numberEdited() ? 'previewEdited' : 'previewSaved') }} · {{ n.year }} · {{ n.series }}</strong>
                    <p>{{ n.previous ? n.previous + ' → ' : '' }}{{ n.next ?? locale.t('numberLimit') }}</p>
                    @if (n.taken) { <p class="error">{{ locale.t('previewTaken') }}</p> }
                  } @else if (previewFailed()) { <p class="error">{{ locale.t('previewFailed') }}</p> }
                </div>
                <p class="muted">{{ locale.t('previewHelp') }}</p>
                @if (numberEdited() && !api.session()?.isDemo) { <p>{{ locale.t('continueSave') }}</p> }
                <a routerLink="/imports">{{ locale.t('previewImport') }}</a>
              </div>
            }
            <div><label>{{ locale.t('currency') }}
              <select name="currency" [(ngModel)]="taxpayer.currency">
                @for (currency of currencies; track currency) { <option [value]="currency">{{ currency }}</option> }
              </select>
            </label><app-setup-help field="currency" /></div>
            <label>{{ locale.t('invoiceLanguage') }}
              <select name="language" [(ngModel)]="taxpayer.language"><option value="hr">Hrvatski</option><option value="en">English</option></select>
            </label>
            <div><label>{{ locale.t('paymentTerms') }}
              <input type="number" name="terms" required min="0" max="365" step="1" [(ngModel)]="taxpayer.paymentTermsDays">
            </label><app-setup-help field="terms" /></div>
          </fieldset>
          @if (!guided(taxpayer)) {
          <fieldset [hidden]="section()!=='business'" class="form-grid profile-fields" [disabled]="api.session()?.isDemo || !api.session()?.isAdmin">
            <h3 class="wide">{{ locale.t('payTo') }}</h3>
            <label>{{ locale.t('iban') }}
              <input name="iban" [required]="taxpayer.form === 'jdoo' || !!taxpayer.bic" maxlength="42" [(ngModel)]="taxpayer.iban">
            </label>
            <label>{{ locale.t('bic') }}
              <input name="bic" [required]="taxpayer.form === 'jdoo' || !!taxpayer.iban" maxlength="13" [(ngModel)]="taxpayer.bic">
            </label>
            <section class="book-fields wide">
              <h3>{{ locale.t('gbpPaymentDetails') }}</h3>
              <p class="muted">{{ locale.t('gbpPaymentHelp') }}</p>
              <div class="form-grid">
                <label class="wide">{{ locale.t('gbpBeneficiary') }}
                  <input name="gbpBeneficiary" maxlength="150" [(ngModel)]="gbpBank.beneficiary">
                </label>
                <label>{{ locale.t('gbpSortCode') }}
                  <input name="gbpSortCode" maxlength="12" [(ngModel)]="gbpBank.sortCode">
                </label>
                <label>{{ locale.t('gbpAccountNumber') }}
                  <input name="gbpAccountNumber" maxlength="8" inputmode="numeric" [(ngModel)]="gbpBank.accountNumber">
                </label>
                <label>{{ locale.t('gbpIban') }}
                  <input name="gbpIban" maxlength="42" [(ngModel)]="gbpBank.iban">
                </label>
                <label>{{ locale.t('gbpBic') }}
                  <input name="gbpBic" maxlength="13" [(ngModel)]="gbpBank.bic">
                </label>
                <label>{{ locale.t('gbpCorrespondent') }}
                  <input name="gbpCorrespondent" maxlength="13" [(ngModel)]="gbpBank.correspondentBic">
                </label>
              </div>
            </section>
            @if (taxpayer.company; as company) {
              <h3 class="wide">{{ locale.t('companyProfile') }}</h3>
              <label>{{ locale.t('registeredSeat') }}<input name="registeredSeat" required maxlength="150" [(ngModel)]="company.registeredSeat"></label>
              <label>{{ locale.t('registryCourt') }}<input name="registryCourt" required maxlength="150" [(ngModel)]="company.registryCourt"></label>
              <label>{{ locale.t('registryNumber') }}<input name="registryNumber" required maxlength="40" [(ngModel)]="company.registryNumber"></label>
              <label>{{ locale.t('directors') }}<input name="directors" required maxlength="200" [(ngModel)]="company.directors"></label>
              <label>{{ locale.t('bankName') }}<input name="bankName" required maxlength="150" [(ngModel)]="company.bankName"></label>
              <label>{{ locale.t('bankSeat') }}<input name="bankSeat" required maxlength="150" [(ngModel)]="company.bankSeat"></label>
              <label>{{ locale.t('shareCapital') }}<input name="shareCapital" required inputmode="decimal" [(ngModel)]="company.shareCapital"></label>
              <label>{{ locale.t('paidCapital') }}<input name="paidCapital" required inputmode="decimal" [(ngModel)]="company.paidCapital"></label>
            }
          </fieldset>
          }
          @if (api.session()?.isAdmin && !api.session()?.isDemo) {
              @if (guided(taxpayer) && !firstSetup()){
                <p class="muted">{{hr()?'Spremanje obuhvaća podatke obrta i postavke izdavanja.':'Save updates both business details and invoice defaults.'}}</p>
              }
              @if (profile.invalid && profile.dirty) {
                <p class="muted">{{hr()?'Provjeri obvezna polja obrta i izdavanja.':'Check required business and invoicing fields.'}}</p>
              }
              <div class="actions wide" style="margin-top:1rem"><button mat-flat-button type="submit" [disabled]="profile.invalid || invalidOwner(taxpayer) || state.busy() || continuation.busy() || syncing()">{{ locale.t(firstSetup() && guided(taxpayer)?'next':'save') }}</button></div>
            }
        </form>
        <div [hidden]="section()!=='billing'">
        @if (number(); as n) {
          @if (!firstSetup() && !api.session()?.isDemo && !numberEdited() && !state.busy() && !n.previous) {
            <form (ngSubmit)="continueSeries(n)">
              <h2>{{ locale.t('continueTitle') }}</h2>
              <p>{{ locale.t('continueGuide') }}</p>
              <div><label>{{ locale.t('continueLast') }} · {{ n.year }} · {{ n.series }}
                <input name="previous" required maxlength="48" placeholder="23-1-1" [ngModel]="previous"
                  (ngModelChange)="changePrevious($event)" [disabled]="continuation.busy()">
              </label><app-setup-help field="previous" /></div>
              @if (expected) {
                <p aria-live="polite"><strong>{{ previous }} → {{ expected }}</strong></p>
                <label><input type="checkbox" name="confirmSequence" [(ngModel)]="confirmed">
                  {{ locale.t('continueConfirm') }}</label>
                <button mat-flat-button type="submit" [disabled]="!confirmed || continuation.busy()">{{ locale.t('continueTitle') }}</button>
              } @else if (previous) { <p class="error">{{ locale.t('continueInvalid') }}</p> }
              @if (continuation.error(); as code) { <p role="alert" class="error">{{ locale.error(code) }}</p> }
            </form>
          }
          @if (applied()) { <p role="status">{{ locale.t('saved') }} · {{ n.previous }} → {{ n.next }}</p> }
        }
        </div>
        </div>
        </app-setup-sections>
      </section>
      }
    } @else if (state.busy()) { <p role="status">{{ locale.t('loading') }}</p> }
  `,
  styles: ['[hidden]{display:none!important} .form-grid{margin-bottom:1rem} label:has([required]) {position:relative} label:has([required])::before {content:"*";color:#805000;position:absolute;left:-.55rem} .profile-fields { border: 0; padding: 0; margin: 0; min-width: 0; }'],
})
export class SettingsPage {
  readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly manual=signal<Taxpayer|null>(null);
  manualSaved(){
    void this.state.run(async()=>{
      const profile=await this.api.get<Taxpayer>('/taxpayer');
      this.manual.set(null);
      this.firstSetup.set(false);
      this.details.set(profile);
      if(profile.gbpBank)this.gbpBank={...profile.gbpBank};
      this.remember(profile);

      this.saved.set(true);
      this.open('history');
      await this.profileSummary();
    });
  }
  returnToOwner(draft:Taxpayer){
    this.details.set(draft);
    this.manual.set(null);
    this.open('business');
  }
  readonly section=signal<Section>('business');
  readonly collapsed=signal(false);
  readonly syncing=signal(false);
  readonly opened=new Set<Section>();
  periodCount=0;
  banks:string[]=[];
  hr(){return this.locale.language()==='hr';}
  guided(t:Taxpayer){return t.form==='obrt' && !!this.api.session()?.isAdmin && !this.api.session()?.isDemo;}
  open(section:Section){this.section.set(section);this.opened.add(section);this.collapsed.set(false);}
  steps(t:Taxpayer):Step[] {
    const guided=this.guided(t);
    const locked=this.firstSetup();
    const missing=[t.name,t.email,t.address,t.oib].filter(x=>!x.trim()).length
      +Number(!!t.oib && !!guided && !validOwner(t.oib));
    const steps:Step[]=[{key:'business',summary:t.name||this.locale.t('legalForm'),missing}];
    if(guided && !locked) steps.push({key:'tax',summary:
      (this.hr()?'Razdoblja':'Periods')+' · '+this.periodCount,missing:!locked&&!this.periodCount?1:0});
    steps.push({key:'billing',summary:t.series+' · '+t.currency,
      missing:Number(!t.series)+Number(!t.firstNumber)+Number(t.paymentTermsDays==null)});
    if(guided && !locked) steps.push({key:'banks',summary:this.banks.join(' · ') || (this.hr()?'Dodaj račun':'Add account')});
    if(guided && !locked) steps.push({key:'history',summary:this.hr()?'Uvoz ili nastavak brojeva':'Import or continue numbering'});
    return steps;
  }
  async refreshBanks(t:Taxpayer){
    this.syncing.set(true);
    try {
      const current=await this.api.get<Taxpayer>('/taxpayer');
      t.iban=current.iban; t.bic=current.bic; t.gbpBank=current.gbpBank;
      this.gbpBank=current.gbpBank??{beneficiary:'',sortCode:null,accountNumber:null,iban:null,bic:null,correspondentBic:null};
      await this.bankSummary();
      this.syncing.set(false);
    } catch {this.state.error.set('setupChanged');}
  }
  private async profileSummary(){
    this.periodCount=(await this.api.get<{timeline:{periods:unknown[]}}[]>('/tax/profile'))[0]?.timeline.periods.length??0;
    await this.bankSummary();
  }
  private async bankSummary(){
    const choices=await this.api.get<{label:string;primary:boolean}[]>('/payment-accounts');
    this.banks=choices.map(c=>c.label+(c.primary?' ★':''));
  }
  readonly currencies = INVOICE_CURRENCIES;
  readonly state = new RequestState();
  readonly details = signal<Taxpayer | null>(null);
  readonly firstSetup = signal(false);
  readonly saved = signal(false);
  gbpBank: GbpBankDetails = { beneficiary: '', sortCode: null, accountNumber: null, iban: null, bic: null, correspondentBic: null };

  readonly continuation = new RequestState();
  readonly applied = signal(false);
  previous = '';
  expected = '';
  confirmed = false;

  changePrevious(value: string): void {
    this.previous = value;
    this.confirmed = false;
    this.continuation.error.set(null);
    const match = /^([1-9][0-9]{0,5})(-[A-Za-z0-9]{1,20}-[0-9]{1,20})$/.exec(value);
    this.expected = match && Number(match[1]) < 999999 ? String(Number(match[1]) + 1) + match[2] : '';
  }

  continueSeries(n: NumberPreview): Promise<void> {
    return this.continuation.run(async () => {
      if (!this.confirmed || !this.expected || this.numberEdited() || this.number() !== n) return;
      const result = await this.api.post<NumberPreview>('/taxpayer/continue-series', {
        year: n.year, series: n.series, previous: this.previous, expectedNext: this.expected, confirmed: true,
      });
      this.number.set(result);
      this.applied.set(true);
    });
  }

  readonly number = signal<NumberPreview | null>(null);
  readonly numberEdited = signal(false);
  readonly previewFailed = signal(false);
  private savedSeries?: string;
  private savedFirst?: number;
  private revision = 0;
  private timer?: ReturnType<typeof setTimeout>;

  private remember(value: Taxpayer | null): void {
    this.savedSeries = value?.series;
    this.savedFirst = value?.firstNumber;
    this.preview(this.details()!);
  }

  preview(value: Taxpayer): void {
    this.applied.set(false);
    this.changePrevious('');
    const revision = ++this.revision;
    clearTimeout(this.timer);
    this.number.set(null);
    this.previewFailed.set(false);
    const { series, firstNumber } = value;
    if (!this.api.session()?.isAdmin || value.form !== 'obrt' || !/^[a-zA-Z0-9]{1,12}$/.test(series)
      || !Number.isInteger(firstNumber) || firstNumber < 1 || firstNumber > 999999) return;
    this.numberEdited.set(series !== this.savedSeries || firstNumber !== this.savedFirst);
    this.timer = setTimeout(async () => {
      try {
        const result = await this.api.get<NumberPreview>(
          '/taxpayer/number-preview?series=' + encodeURIComponent(series) + '&firstNumber=' + firstNumber);
        if (revision === this.revision) this.number.set(result);
      } catch {
        if (revision === this.revision) this.previewFailed.set(true);
      }
    }, 250);
  }

  constructor() {
    const requested=inject(ActivatedRoute).snapshot.queryParamMap.get('section');
    inject(DestroyRef).onDestroy(() => clearTimeout(this.timer));
    void this.state.run(async () => {
      const current = await this.api.get<Taxpayer | null>('/taxpayer');
      this.firstSetup.set(!current && !this.api.session()?.isDemo);
      if (current?.gbpBank) this.gbpBank = { ...current.gbpBank };
      this.details.set(current ?? {
        name: '', address: '', oib: '', vatIdentifier: null, vatStatus: 'unknown', email: '', iban: '', bic: '',
        series: 'INV', firstNumber: 1, currency: 'EUR', language: 'hr', paymentTermsDays: 30, form: 'obrt', company: null,
      });
      this.remember(current);
      if (current && this.guided(current)){
        if(requested==='billing'||requested==='banks'||requested==='tax'||requested==='history') this.open(requested);
        await this.profileSummary();
      }
    });
  }

  readonly owner = new OwnerLookup();
  readonly validOwner = validOwner;
  invalidOwner(t:Taxpayer) {
    return t.form === 'obrt' && (!validOwner(t.oib) || this.owner.status() === 'ownerLoading');
  }

  changeOib(t:Taxpayer, value:string) {
    if (value === t.oib) return;
    t.oib = value;
    this.lookup(t);
  }

  online=true;
  toggleRegister(t:Taxpayer, value:boolean) {
    this.online=value;
    this.lookup(t);
  }

  private lookup(t:Taxpayer) {
    if (this.online && this.api.session()?.tradeRegisterEnabled) {
      this.owner.reset(t);
      return;
    }
    if (this.firstSetup() && this.savedSeries === undefined && this.api.session()?.isAdmin) this.owner.start(t);
  }

  selectForm(taxpayer: Taxpayer, form: TaxpayerForm): void {
    if(form!==taxpayer.form && !this.firstSetup() && this.guided(taxpayer)) return;
    taxpayer.form = form;
    this.lookup(taxpayer);
    this.preview(taxpayer);
    taxpayer.company = form === 'jdoo' ? taxpayer.company ?? {
      registeredSeat: '', registryCourt: '', registryNumber: '', directors: '', bankName: '', bankSeat: '',
      shareCapital: '1', paidCapital: '1',
    } : null;
  }

  save(details: Taxpayer): Promise<void> {
    if (this.invalidOwner(details) || this.syncing() || this.continuation.busy()) return Promise.resolve();
    if (this.firstSetup() && this.guided(details)){
      this.manual.set(details);
      return Promise.resolve();
    }
    return this.state.run(async () => {
      this.saved.set(false);
      if(this.guided(details)){
        const current=await this.api.get<Taxpayer>('/taxpayer');
        if(current.iban!==details.iban || current.bic!==details.bic ||
           JSON.stringify(current.gbpBank)!==JSON.stringify(details.gbpBank)){
          this.state.error.set('setupChanged');
          return;
        }
      }
      const company = details.company;
      const updated = await this.api.put<Taxpayer>('/taxpayer', {
        ...details, gbpBank: this.guided(details) ? details.gbpBank : this.gbpBank,
        company: company && { ...company, shareCapital: decimalInput(company.shareCapital), paidCapital: decimalInput(company.paidCapital) },
      });
      if (updated.gbpBank) this.gbpBank = { ...updated.gbpBank };
      this.owner.reset();
      this.details.set(updated);
      this.remember(updated);
      await this.api.refreshSession();
      this.saved.set(true);
      this.firstSetup.set(false);
    });
  }
}
