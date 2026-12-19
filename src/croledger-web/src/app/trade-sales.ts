import { LimitsPanel } from './limits';
import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Api, decimalInput, RequestState } from './api';
import { attachment, CompanyField, CompanyFields, FormValues } from './company-fields';
import { Locale } from './locale';

interface Sale {
  number: string; route: string; digest: string; retryBy: string | null;
  confirmation: { jir: string; confirmedOn: string; reference: string } | null;
  sale: { id: string; issuedOn: string; amount: string; reference: string; jir: string | null;
    operatorCode: string; zki: string | null; qr: string | null; refundOf: string | null };
}

@Component({
  imports: [LimitsPanel, FormsModule, RouterLink, MatButtonModule, CompanyFields],
  templateUrl: './trade-sales.html',
  styles: ['details { padding: .8rem 0; overflow-wrap: anywhere; border-top: 1px solid var(--line); } summary { cursor:pointer; }'],
})
export class TradeSalesPage {
  private readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly supplyAdded = signal<{ year: number } | null>(null);
  readonly today = this.api.session()?.today ?? '';
  readonly path = '/trade/fiscalisation/sales';
  readonly rows = signal<Sale[]>([]);
  readonly selected = signal<Sale | null>(null);
  readonly fields: CompanyField[] = [
    {key:'issuedOn',label:'issueDate',type:'date'}, {key:'issuedAt',label:'issueTime',type:'time'},
    {key:'audience',label:'audience',choices:[{value:'consumer',label:'consumer'},{value:'business',label:'business'}]},
    {key:'buyerOib',label:'buyerOib',optional:true},
    {key:'payment',label:'invoicePayment',choices:[{value:'transfer',label:'transfer'},{value:'cash',label:'cash'},{value:'card',label:'card'}]},
    {key:'amount',label:'tradeSaleAmount',type:'decimal'}, {key:'premise',label:'tradePremise'},
    {key:'device',label:'tradeDevice'}, {key:'serial',label:'tradeSerial'},
    {key:'byPremise',label:'tradeByPremise',type:'checkbox'}, {key:'premiseEvidence',label:'tradePremiseEvidence'},
    {key:'operatorCode',label:'tradeOperator'}, {key:'operatorOib',label:'operatorOib'},
    {key:'reference',label:'tradeProof'}, {key:'zki',label:'tradeZki',optional:true},
    {key:'jir',label:'tradeJir',optional:true}, {key:'qr',label:'tradeQrText',optional:true},
    {key:'interruptedOn',label:'tradeOutage',type:'date',optional:true},
  ];
  private id = crypto.randomUUID();
  form: FormValues = { issuedOn:this.today, audience:'consumer', payment:'cash', device:'1', serial:'1' };
  file: File | null = null;
  confirmation = { jir:'', reference:'', confirmedOn:this.today };

  readonly requested = inject(ActivatedRoute).snapshot.queryParamMap.get('sale');

  constructor() {
    void this.state.run(async () => {
      await this.reload();
      this.selected.set(this.rows().find(row => row.sale.id === this.requested) ?? null);
    });
  }

  private async reload(): Promise<void> {
    const years = await Promise.all([2026,2027].map(year => this.api.get<Sale[]>(this.path + '/' + year)));
    this.rows.set(years.reverse().flat());
  }
  upload(e: Event): void { this.file = (e.target as HTMLInputElement).files?.item(0) ?? null; }

  save(file: HTMLInputElement): Promise<void> {
    return this.state.run(async () => {
      const f = this.form;
      const sale = { ...f, id:this.id, serial:Number(f['serial']), amount:decimalInput(f['amount']),
        issuedAt:f['issuedAt'].length===5 ? f['issuedAt']+':00' : f['issuedAt'], byPremise:f['byPremise']==='true',
        buyerOib:f['buyerOib'] || null, zki:f['zki'] || null, jir:f['jir'] || null, qr:f['qr'] || null,
        interruptedOn:f['interruptedOn'] || null, refundOf:f['refundOf'] || null };
      await this.api.post(this.path,{sale,pdf:await attachment(this.file)});
      this.supplyAdded.set({ year: Number(f['issuedOn'].slice(0, 4)) });
      this.id = crypto.randomUUID();
      this.form = { ...f, serial:String(sale.serial+1), amount:'', reference:'', zki:'', jir:'', qr:'', interruptedOn:'', refundOf:'' };
      this.file = null;
      file.value = '';
      await this.reload();
    });
  }

  confirm(row: Sale): Promise<void> {
    return this.state.run(async () => {
      await this.api.post(this.path+'/'+row.sale.id+'/confirm',this.confirmation);
      this.selected.set(null);
      this.confirmation = { jir:'', reference:'', confirmedOn:this.today };
      await this.reload();
    });
  }
}
