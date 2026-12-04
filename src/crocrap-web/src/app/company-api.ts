import type { Currency } from './api';

export type AccountPurpose = 'general' | 'bank' | 'receivables' | 'payables' | 'revenue' | 'inputVat' | 'outputVat' | 'exchangeGain' | 'exchangeLoss';
export interface Account { code: string; name: string; purpose: AccountPurpose; }
export interface CompanyBooks { openedOn: string | null; accounts: Account[]; paidCapital: string; }
export interface CompanyUser { id: string; username: string; active: boolean; }

export interface BookLine { account: string; debit: string; credit: string; openItemId?: string | null; }
export type OpenItemKind = 'receivable' | 'payable';
export interface OpeningItem {
  partner: string;
  partnerIdentifier: string;
  number: string;
  documentDate: string;
  dueDate: string;
  currency: Currency;
  amount: string;
}
export interface OpeningLine extends BookLine { openItem: OpeningItem | null; }
export interface OpenItem extends OpeningItem {
  id: string;
  kind: OpenItemKind;
  originalEuro: string;
  openAmount: string;
  openEuro: string;
  invoiceId: string | null;
  documentName: string | null;
  channelReference: string | null;
  fiscalisationReference: string | null;
  accountingDate: string;
  receivedOn: string | null;
  netEuro: string | null;
  vatEuro: string | null;
  deductibleVatEuro: string | null;
}

export interface StatementSummary {
  id: string;
  reference: string;
  firstDate: string;
  lastDate: string;
  openingBalance: string;
  closingBalance: string;
  lineCount: number;
  postedCount: number;
  postedMovement: string;
}
export interface BankLine { id: string; transactionId: string; date: string; amount: string; reference: string; entryId: string | null; }
export interface Statement { summary: StatementSummary; lines: BankLine[]; }
export interface Allocation { itemId: string; documentAmount: string; euroAmount: string; }

export interface LedgerEntry {
  id: string;
  kind: 'opening' | 'sale' | 'credit' | 'purchase' | 'externalSale' | 'bank' | 'adjustment' | 'reversal'
    | 'euServicePurchase' | 'payroll' | 'depreciation' | 'stock' | 'corporateTax' | 'profitAllocation' | 'closing' | 'disposal';
  sourceId: string;
  date: string;
  reference: string;
  description: string;
  postedBy: string;
  postedAt: string;
  lines: BookLine[];
}
export interface TrialBalanceRow extends BookLine {
  name: string;
  openingDebit: string;
  openingCredit: string;
  closingDebit: string;
  closingCredit: string;
}
export interface TrialBalance { from: string; to: string; lines: TrialBalanceRow[]; totals: TrialBalanceRow; }
