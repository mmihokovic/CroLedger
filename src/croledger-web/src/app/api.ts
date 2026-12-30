import { Injectable, signal } from '@angular/core';

export type Language = 'hr' | 'en';
export const INVOICE_CURRENCIES = ['EUR', 'GBP', 'USD'] as const;
export type Currency = typeof INVOICE_CURRENCIES[number];
export type CustomerKind = 'unknown' | 'business' | 'consumer';
export type VatStatus = 'unknown' | 'outsideRegister' | 'registered';
export type VatScope = 'unknown' | 'withinScope' | 'outsideScope';
export type InvoiceStatus = 'draft' | 'issued' | 'credited' | 'creditNote';
export type VatTreatment = 'unconfirmed' | 'euReverseCharge' | 'nonEu' | 'nonEuReverseCharge';
export type InvoiceRoute = 'ordinary' | 'needsClassification' | 'consumerUnsupported' | 'domesticUnsupported'
  | 'unsupported' | 'reviewVatTerritory';
export type PaymentStatus = 'unpaid' | 'partiallyPaid' | 'paid';
export type Treatment = 'turnover' | 'excluded';
export type TaxpayerForm = 'obrt' | 'jdoo';

export interface Session {
  tradeRegisterEnabled?: boolean;
  signedIn: boolean;
  setupRequired: boolean;
  isDemo: boolean;
  csrf: string;
  today: string;
  form: TaxpayerForm;
  isAdmin: boolean;
}

export interface Taxpayer {
  name: string;
  address: string;
  oib: string;
  vatIdentifier: string | null;
  vatStatus: VatStatus;
  email: string;
  iban: string;
  bic: string;
  series: string;
  firstNumber: number;
  currency: Currency;
  language: Language;
  paymentTermsDays: number;
  form: TaxpayerForm;
  company: CompanyProfile | null;
  gbpBank?: GbpBankDetails | null;
}

export interface GbpBankDetails {
  beneficiary: string;
  sortCode: string | null;
  accountNumber: string | null;
  iban: string | null;
  bic: string | null;
  correspondentBic: string | null;
}

export interface CompanyProfile {
  registeredSeat: string;
  registryCourt: string;
  registryNumber: string;
  directors: string;
  bankName: string;
  bankSeat: string;
  shareCapital: string;
  paidCapital: string;
}

export interface BankChoice { id:string; currency:string; label:string; primary:boolean; local:boolean; swift:boolean }
export interface Customer {
  eurAccount?:string|null;
  gbpAccount?:string|null;
  name: string;
  address: string;
  billingCountry: string;
  taxEstablishment: string | null;
  kind: CustomerKind;
  businessIdentifier: string | null;
  vatIdentifier: string | null;
  currency: Currency;
  language: Language;
  paymentTermsDays: number;
}

export interface CustomerView { id: string; details: Customer; }

export interface Line {
  description: string;
  unit: string;
  quantity: string;
  unitPrice: string;
  discountPercent: string;
}

export interface Draft {
  dueDate?:string|null;
  paymentAccount?:string|null;
  customerId: string;
  currency: Currency;
  language: Language;
  serviceDate: string;
  paymentTermsDays: number;
  vatScope: VatScope;
  serviceRecipientCountry: string | null;
  generalRuleServices: boolean;
  vatTreatment: VatTreatment;
  exchangeRate: InvoiceExchangeRate | null;
  accountingRate?: InvoiceExchangeRate | null;
  vatVerification?: string | null;
  gbpPaymentRoute?: 'local' | 'swift' | null;
  legalNote: string | null;
  lines: Line[];
}

export interface InvoiceExchangeRate {
  euroPerUnit: string | null;
  effectiveOn: string | null;
  evidence: string | null;
}

export interface InvoiceSummary {
  id: string;
  number: string | null;
  customerName: string;
  currency: Currency;
  status: InvoiceStatus;
  paymentStatus: PaymentStatus | null;
  total: string;
  paid: string;
  open: string;
  adjusted: string;
  issueDate: string | null;
  dueDate: string | null;
}

export interface FlatRateTaxPayment {
  id: string;
  paidOn: string;
  amountEur: string;
  pkkReference: string;
  bankReference: string | null;
  correction: { reason: string } | null;
}

export interface InvoiceView {
  proposedNumber: string | null;
  summary: InvoiceSummary;
  draft: Draft;
  version: number;
  route: InvoiceRoute;
  totals: {
    lines: { line: Line; subtotal: string; discount: string; total: string }[];
    subtotal: string;
    discount: string;
    tax: string;
    total: string;
  };
  documentSha256: string | null;
  relatedInvoiceId: string | null;
  euroTotal: string | null;
  payments: Payment[];
}

export interface PaymentInput {
  id: string;
  amount: string;
  receivedOn: string;
  euroPerUnit: string | null;
  rateDate: string | null;
  rateEvidence: string | null;
  treatment: Treatment | '';
  exclusionReason: string | null;
  bankReference: string;
}

export interface Payment extends PaymentInput {
  invoiceId: string;
  invoiceNumber: string;
  customerName: string;
  currency: Currency;
  euroAmount: string;
  euroPerUnit: string;
  treatment: Treatment;
  reversal: { reference: string; reason: string } | null;
}

export interface DashboardData {
  balances: { currency: Currency; outstanding: string }[];
  recentPayments: Payment[];
}

export interface Page<T> { items: T[]; pageNumber: number; pageSize: number; total: number; }

export class ApiError extends Error {
  constructor(readonly code: string, readonly status: number) { super(code); }
}

@Injectable({ providedIn: 'root' })
export class Api {
  readonly session = signal<Session | null>(null);

  async refreshSession(): Promise<void> {
    this.session.set(await this.get<Session>('/session'));
  }

  get<T>(path: string): Promise<T> { return this.request<T>('GET', path); }
  post<T>(path: string, body?: unknown): Promise<T> { return this.request<T>('POST', path, body); }
  put<T>(path: string, body: unknown): Promise<T> { return this.request<T>('PUT', path, body); }

  private async request<T>(method: 'GET' | 'POST' | 'PUT', path: string, body?: unknown): Promise<T> {
    const headers = new Headers({ Accept: 'application/json' });
    if (method !== 'GET') {
      headers.set('X-CroLedger-CSRF', this.session()?.csrf ?? '');
      if (body !== undefined) headers.set('Content-Type', 'application/json');
    }
    const response = await fetch('/api' + path, { method, headers, body: JSON.stringify(body), cache: 'no-store' });
    if (!response.ok) {
      const problem = await response.json().catch(() => undefined) as { code?: string } | undefined;
      if (response.status === 401 && !path.startsWith('/session')) await this.refreshSession();
      if (problem?.code === 'invalidCsrf') await this.refreshSession();
      const responseCodes: Record<number, string> = { 403: 'accessDenied', 429: 'rateLimited' };
      throw new ApiError(problem?.code ?? responseCodes[response.status] ?? 'unexpectedError', response.status);
    }
    return response.status === 204 ? undefined as T : await response.json() as T;
  }
}

export class RequestState {
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);

  async run(action: () => Promise<void>): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set(null);
    try {
      await action();
    } catch (error) {
      this.error.set(error instanceof ApiError ? error.code : 'unexpectedError');
    } finally {
      this.busy.set(false);
    }
  }
}

export function decimalInput(value: string): string {
  return value.trim().replace(',', '.');
}

export function invoiceExchangeRate(input: InvoiceExchangeRate): InvoiceExchangeRate | null {
  const euroPerUnit = decimalInput(input.euroPerUnit ?? '') || null;
  const effectiveOn = input.effectiveOn || null;
  const evidence = input.evidence?.trim() || null;
  return euroPerUnit || effectiveOn || evidence ? { euroPerUnit, effectiveOn, evidence } : null;
}
