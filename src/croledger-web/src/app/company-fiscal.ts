import { LimitsPanel } from './limits';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Api, decimalInput, RequestState, Taxpayer } from './api';
import type { CompanyBooks } from './company-api';
import { attachment, CompanyField, CompanyFields, downloadAttachment, FieldChoice, FormValues } from './company-fields';
import { Locale, Message } from './locale';

type FiscalAction = 'exchange' | 'issueFiscalisation' | 'receiptFiscalisation' | 'collection' | 'rejection';
interface ArchivedInvoice {
  id: string;
  direction: 'receivable' | 'payable';
  route: string;
  channel: string;
  sha256: string;
  document: { kind: string; originalNumber: string | null; number: string; issueDate: string; supplierName: string; buyerName: string; net: string; tax: string; payable: string; };
  receivedOn: string | null;
  posted: boolean;
  evidence: { id: string; action: FiscalAction; eventOn: string; dueOn: string | null; reference: string; failed: boolean; reason: string | null }[];
  outstanding: { action: FiscalAction; dueOn: string | null }[];
}
interface FiscalCollection { id: string; date: string; reference: string; amount: string; }
const channel: Record<string, Message> = {
  ordinary: 'routeOrdinary', electronicInvoice: 'routeElectronic', publicProcurement: 'routeProcurement',
  consumerFiscalisation: 'routeConsumer', article39Receipt: 'routeArticle39',
};
const channelField: CompanyField = { key: 'channel', label: 'domesticChannel', choices: [
  {value:'external', label:'domesticExternal'}, {value:'intermediary', label:'domesticIntermediary'},
  {value:'ownAccessPoint', label:'domesticOwn'}] };
const business: FieldChoice[] = [{ value: 'business', label: 'business' }, { value: 'publicProcurement', label: 'procurement' }];
const payment: FieldChoice[] = ['transfer', 'cash', 'card'].map(value => ({ value, label: value as Message }));
const operationChoices = (actions: FiscalAction[]): FieldChoice[] => actions.map(action => ({ value: action, label: action }));
const blankLine = (): FormValues => ({ name: '', unit: 'HUR', quantity: '1', unitPrice: '', kpd: '', vatRate: '25' });

@Component({
  imports: [LimitsPanel, FormsModule, MatButtonModule, RouterLink, CompanyFields],
  templateUrl: './company-fiscal.html',
})
export class CompanyFiscalPage {
  private readonly api = inject(Api);
  readonly trade = this.api.session()?.form === 'obrt';
  readonly demo = this.api.session()?.isDemo ?? false;
  readonly root = this.trade ? '/trade/fiscalisation' : '/company/fiscalisation';
  readonly channels: Record<string, Message> = { external: 'domesticExternal', intermediary: 'domesticIntermediary', ownAccessPoint: 'domesticOwn' };
  readonly kinds: Record<string, Message> = { invoice: 'domesticInvoice', advance: 'domesticAdvance', credit: 'domesticCredit', final: 'domesticFinal' };
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly supplyAdded = signal<{ year: number } | null>(null);
  readonly today = this.api.session()?.today ?? '';
  readonly invoices = signal<ArchivedInvoice[]>([]);
  readonly result = signal<{ route: string; vatStatus: string; fiscalDeadline: string | null } | null>(null);
  readonly selected = signal<ArchivedInvoice | null>(null);
  readonly page = signal(1);
  readonly hasNext = signal(false);
  private readonly collections = signal<FiscalCollection[]>([]);
  readonly mode = signal<'route' | 'outbound' | 'inbound' | null>(null);
  readonly books = signal<CompanyBooks | null>(null);
  private profile: Taxpayer | null = null;
  private id = '';
  private evidenceId = '';
  input: FormValues = {};
  positions: FormValues[] = [];
  evidence: FormValues = {};
  posting: FormValues = {};
  file: File | null = null;
  readonly routeFields: CompanyField[] = [
    { key: 'date', label: 'issueDate', type: 'date' },
    { key: 'direction', label: 'domesticDirection', choices: [{ value: 'receivable', label: 'receivable' }, { value: 'payable', label: 'payable' }] },
    { key: 'audience', label: 'audience', choices: [...business, { value: 'consumer', label: 'consumer' }] },
    { key: 'payment', label: 'invoicePayment', choices: payment },
    { key: 'domestic', label: 'domesticSupply', type: 'checkbox' }, { key: 'article39', label: 'article39', type: 'checkbox' },
  ];
  readonly outgoingFields: CompanyField[] = [
    ...(this.trade ? [channelField, { key:'kind', label:'domesticKind', choices: Object.keys(this.kinds).map(value => ({value, label:this.kinds[value]})) } as CompanyField] : []),
    { key: 'number', label: 'number' }, { key: 'issueDate', label: 'issueDate', type: 'date' },
    { key: 'issueTime', label: 'issueTime', type: 'time' }, { key: 'supplyDate', label: 'serviceDate', type: 'date' },
    { key: 'dueDate', label: 'due', type: 'date' }, { key: 'audience', label: 'audience', choices: business },
    { key: 'buyerName', label: 'buyer' }, { key: 'buyerOib', label: 'buyerOib' }, { key: 'buyerVatId', label: 'vatIdentifier' },
    { key: 'buyerStreet', label: 'street' }, { key: 'buyerCity', label: 'city' }, { key: 'buyerPostal', label: 'postalCode' },
    { key: 'supplierStreet', label: 'supplierStreet' }, { key: 'supplierCity', label: 'supplierCity' },
    { key: 'supplierPostal', label: 'supplierPostal' }, { key: 'operatorOib', label: 'operatorOib' },
    { key: 'operatorName', label: 'operatorName' }, { key: 'buyerReference', label: 'buyerReference', optional: true },
    { key: 'orderReference', label: 'orderReference', optional: true },
  ];
  readonly incomingFields: CompanyField[] = [
    ...(this.trade ? [channelField] : []),
    { key: 'receivedOn', label: 'supplierReceivedOn', type: 'date' }, { key: 'audience', label: 'audience', choices: business },
    { key: 'reference', label: 'channelReference' },
  ];
  readonly lineFields: CompanyField[] = [
    { key: 'name', label: 'description' }, { key: 'quantity', label: 'quantity', type: 'decimal' },
    { key: 'unit', label: 'unit', choices: ['HUR', 'H87', 'DAY', 'C62', 'MON'].map(value => ({ value, text: value })) },
    { key: 'unitPrice', label: 'unitPrice', type: 'decimal' }, { key: 'kpd', label: 'kpd', optional: this.trade },
    { key: 'vatRate', label: 'taxRate', type: 'decimal' },
  ];
  readonly evidenceFields = computed<CompanyField[]>(() => {
    const row = this.selected();
    const eligible: FiscalAction[] = row?.direction === 'payable' ? ['receiptFiscalisation', 'rejection'] :
      ['exchange', 'issueFiscalisation', 'collection'];
    const actions = operationChoices(eligible.filter(action => {
      if (!this.trade || !row) return true;
      if (action === 'collection') return !['advance', 'credit'].includes(row.document.kind);
      return !row.evidence.some(e => !e.failed && e.action === action);
    }));
    const fields: CompanyField[] = [{ key: 'action', label: 'fiscalAction', choices: actions },
      { key: 'eventOn', label: 'eventDate', type: 'date' }, { key: 'reference', label: 'fiscalEvidence', optional: true }];
    if (this.trade) fields.push({key:'failed', label:'domesticFailed', type:'checkbox'});
    if (this.trade || row?.direction === 'payable') fields.push({ key: 'reason', label: 'bookDescription', optional: true });
    if (actions.some(a => a.value === 'collection')) fields.push({ key: 'bankLineId', label: this.trade ? 'domesticReceipt' : 'bankLineId', optional: true, choices: this.collections().map(line => ({
      value: line.id, text: [this.locale.date(line.date), line.reference, this.locale.money(line.amount, 'EUR')].join(' · '),
    })) });
    return fields;
  });
  readonly postingFields = computed<CompanyField[]>(() => {
    const fields: CompanyField[] = [{ key: 'accountingDate', label: 'bookDate', type: 'date' }, { key: 'vatDate', label: 'taxPoint', type: 'date' }];
    if (this.selected()?.direction === 'payable') fields.push({ key: 'deductibleVat', label: 'deductibleVat', type: 'decimal' },
      { key: 'expenseAccount', label: 'expenseAccount', choices: this.books()?.accounts.filter(row => row.purpose === 'general')
        .map(row => ({ value: row.code, text: row.code + ' · ' + row.name })) });
    return fields;
  });

  constructor() {
    const invoice = inject(ActivatedRoute).snapshot.queryParamMap.get('invoice');
    void this.state.run(async () => {
      const [, taxpayer, books] = await Promise.all([this.loadPage(1), this.api.get<Taxpayer | null>('/taxpayer'),
        this.trade ? null : this.api.get<CompanyBooks>('/company/books')]);
      this.profile = taxpayer;
      this.books.set(books);
      if (this.trade && invoice && /^[a-f0-9-]{36}$/i.test(invoice)) {
        await this.selectInvoice(await this.api.get<ArchivedInvoice>(this.root + '/invoices/' + invoice));
      }
    });
  }

  start(mode: 'route' | 'outbound' | 'inbound'): void {
    this.id = crypto.randomUUID();
    this.file = null;
    this.mode.set(mode);
    this.result.set(null);
    this.selected.set(null);
    this.input = { channel: 'external', kind: 'invoice', date: this.today, direction: 'receivable', audience: 'business', payment: 'transfer', domestic: 'true',
      issueDate: this.today, issueTime: new Date().toTimeString().slice(0, 5), supplyDate: this.today, dueDate: this.today,
      receivedOn: this.today, supplierStreet: this.profile?.address.split('\n')[0] ?? '',
      supplierCity: this.profile?.company?.registeredSeat ?? '' };
    this.positions = [];
    this.addPosition();
  }

  addPosition(): void { this.positions = [...this.positions, { ...blankLine(), vatRate: this.profile?.vatStatus === 'registered' ? '25' : '0' }]; }
  removePosition(line: FormValues): void { this.positions = this.positions.filter(candidate => candidate !== line); }
  routeLabel(value: string): Message { return channel[value] ?? 'routeResult'; }
  upload(event: Event): void { this.file = (event.target as HTMLInputElement).files?.item(0) ?? null; }

  classify(): Promise<void> {
    return this.state.run(async () => this.result.set(await this.api.post(this.root + '/route', {
      ...this.input, article39: this.input['article39'] === 'true', domestic: this.input['domestic'] === 'true',
    })));
  }

  prepare(): Promise<void> {
    return this.state.run(async () => {
      const form = this.input;
      const row = await this.api.post<ArchivedInvoice>(this.root + '/prepare', { ...form, id: this.id,
        buyerReference: form['buyerReference'] || null, orderReference: form['orderReference'] || null,
        originalNumber: ['credit','final'].includes(form['kind']) ? form['originalNumber'] : null,
        originalDate: ['credit','final'].includes(form['kind']) ? form['originalDate'] : null,
        prepaid: form['kind'] === 'final' ? decimalInput(form['prepaid'] ?? '') : '0',
        issueTime: form['issueTime'].length === 5 ? form['issueTime'] + ':00' : form['issueTime'],
        buyer: { name: form['buyerName'], oib: form['buyerOib'], vatId: form['buyerVatId'] || null,
          address: { street: form['buyerStreet'], city: form['buyerCity'], postalCode: form['buyerPostal'] } },
        supplierAddress: { street: form['supplierStreet'], city: form['supplierCity'], postalCode: form['supplierPostal'] },
        lines: this.positions.map(line => ({ ...line, kpd: line['kpd'] ?? '', quantity: decimalInput(line['quantity']),
          unitPrice: decimalInput(line['unitPrice']), vatRate: decimalInput(line['vatRate']) })),
      });
      if (this.trade) {
        const date = form['kind'] === 'credit' ? row.document.issueDate : form['supplyDate'];
        this.supplyAdded.set({ year: Number(date.slice(0, 4)) });
      }
      await this.loadPage(1);
      await this.selectInvoice(row);
      this.mode.set(null);
    });
  }

  receive(): Promise<void> {
    return this.state.run(async () => {
      const row = await this.api.post<ArchivedInvoice>(this.root + '/receive', { id: this.id,
        channel: this.input['channel'], receivedOn: this.input['receivedOn'], audience: this.input['audience'], receiptReference: this.input['reference'],
        document: await attachment(this.file, 'electronicInvoiceXml'),
      });
      await this.loadPage(1);
      await this.selectInvoice(row);
      this.mode.set(null);
    });
  }

  select(row: ArchivedInvoice): Promise<void> { return this.state.run(() => this.selectInvoice(row)); }

  private async selectInvoice(row: ArchivedInvoice): Promise<void> {
    this.mode.set(null);
    this.selected.set(row);
    this.evidenceId = crypto.randomUUID();
    const action = row.outstanding[0]?.action ?? (row.direction === 'receivable' ? 'collection' : '');
    const retry = row.evidence.find(e => e.failed && e.action === action);
    this.evidence = { action, eventOn: retry?.eventOn ?? (action === 'exchange' ? row.document.issueDate : this.today) };
    this.posting = { accountingDate: row.receivedOn ?? row.document.issueDate, vatDate: row.receivedOn ?? row.document.issueDate,
      expenseAccount: '4600', deductibleVat: '0' };
    this.collections.set((row.posted || this.trade) && row.direction === 'receivable' ? await this.api.get(this.path(row) + '/collections') : []);
  }

  record(row: ArchivedInvoice): Promise<void> {
    return this.state.run(async () => {
      const collection = this.evidence['action'] === 'collection' ?
        this.collections().find(line => line.id === this.evidence['bankLineId']) : undefined;
      const archived = await this.api.post<ArchivedInvoice>(this.path(row) + '/evidence', { ...this.evidence,
        failed: this.evidence['failed'] === 'true', id: this.evidenceId, eventOn: collection?.date ?? this.evidence['eventOn'], bankLineId: collection?.id ?? null });
      await this.loadPage(this.page());
      await this.selectInvoice(archived);
    });
  }

  payload(row: ArchivedInvoice): Promise<void> {
    return this.state.run(async () => {
      const file = await this.api.post<{name: string; content: string}>(this.path(row) + '/payload', {
        ...this.evidence, bankLineId: this.evidence['action'] === 'collection' ? this.evidence['bankLineId'] : null,
      });
      downloadAttachment(file, 'application/xml');
    });
  }

  book(row: ArchivedInvoice): Promise<void> {
    return this.state.run(async () => {
      await this.api.post(this.path(row) + '/post', { ...this.posting, deductibleVat: decimalInput(this.posting['deductibleVat']) });
      await this.loadPage(this.page());
      await this.selectInvoice({ ...row, posted: true });
    });
  }

  status(row: ArchivedInvoice): Message {
    if (!this.trade) return row.posted ? 'posted' : 'unposted';
    if (row.outstanding.length) return 'domesticPending';
    if (row.evidence.some(e => !e.failed && e.action === 'rejection')) return 'domesticRejected';
    return 'domesticDone';
  }
  path(row: ArchivedInvoice): string { return this.root + '/invoices/' + row.id; }
  mayPost(row: ArchivedInvoice): boolean {
    return !this.trade && !row.posted && row.evidence.some(item => item.action === 'exchange') &&
      !row.evidence.some(item => item.action === 'rejection');
  }
  changePage(page: number): Promise<void> {
    return this.state.run(async () => { await this.loadPage(page); this.selected.set(null); });
  }

  private async loadPage(page: number): Promise<void> {
    const result = await this.api.get<{items: ArchivedInvoice[]; hasNext: boolean}>(this.root + '/invoices?page=' + page);
    this.page.set(page);
    this.hasNext.set(result.hasNext);
    this.invoices.set(result.items);
  }
}
