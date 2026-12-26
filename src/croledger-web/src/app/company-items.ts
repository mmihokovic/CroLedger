import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Api, ApiError, decimalInput, RequestState } from './api';
import type { CompanyBooks, OpenItem, OpenItemKind } from './company-api';
import { Locale } from './locale';
import { RegistryLookup } from './registry-lookup';

interface DocumentForm {
  id: string;
  kind: OpenItemKind;
  partner: string;
  partnerOib: string;
  number: string;
  documentDate: string;
  accountingDate: string;
  receivedOn: string | null;
  dueDate: string;
  description: string;
  netAmount: string;
  vatAmount: string;
  deductibleVat: string;
  vatRate: string;
  vatDate: string;
  expenseAccount: string | null;
  channelReference: string;
  fiscalisationReference: string;
  document: File | null;
  receipt: { audience: 'consumer' | 'business'; payment: 'transfer' | 'cash' | 'card'; jir: string; zki: string; clearingAccount: string } | null;
}

@Component({
  imports: [RegistryLookup, FormsModule, MatButtonModule, RouterLink],
  templateUrl: './company-items.html',
})
export class CompanyItemsPage {
  private readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly books = signal<CompanyBooks | null>(null);
  readonly items = signal<OpenItem[]>([]);
  readonly editor = signal<DocumentForm | null>(null);
  readonly today = this.api.session()?.today ?? '';
  includeSettled = false;

  constructor() {
    const receipt = inject(ActivatedRoute).snapshot.queryParamMap.has('receipt');
    void this.state.run(async () => {
      const [books, items] = await Promise.all([
        this.api.get<CompanyBooks>('/company/books'), this.api.get<OpenItem[]>('/company/items'),
      ]);
      this.books.set(books);
      this.items.set(items);
      if (receipt && books.openedOn) this.start('receivable', true);
    });
  }

  start(kind: OpenItemKind, receipt = false): void {
    this.editor.set({
      id: crypto.randomUUID(), kind, partner: '', partnerOib: '', number: '', documentDate: this.today, accountingDate: this.today,
      receivedOn: kind === 'payable' ? this.today : null, dueDate: this.today, description: '', netAmount: '', vatAmount: '0',
      deductibleVat: '0', expenseAccount: kind === 'payable' ? '4600' : null, vatRate: '', vatDate: this.today,
      channelReference: '', fiscalisationReference: '', document: null,
      receipt: receipt ? { audience: 'consumer', payment: 'transfer', jir: '', zki: '', clearingAccount: '' } : null,
    });
  }

  selectDocument(input: DocumentForm, event: Event): void {
    input.document = (event.target as HTMLInputElement).files?.item(0) ?? null;
  }

  record(input: DocumentForm): Promise<void> {
    return this.state.run(async () => {
      const { document, ...fields } = input;
      if (!document || document.size > 1_000_000) throw new ApiError('bookDocumentRequired', 400);
      await this.api.post('/company/items', {
        ...fields, netAmount: decimalInput(input.netAmount), vatAmount: decimalInput(input.vatAmount),
        deductibleVat: decimalInput(input.deductibleVat), vatRate: input.vatRate ? decimalInput(input.vatRate) : null,
        receipt: input.receipt && { ...input.receipt, article39: input.receipt.audience === 'business' },
        document: { name: document.name, content: await base64(document) },
      });
      this.editor.set(null);
      await this.reload();
    });
  }

  filter(include: boolean): Promise<void> {
    this.includeSettled = include;
    return this.state.run(() => this.reload());
  }

  private async reload(): Promise<void> {
    this.items.set(await this.api.get<OpenItem[]>('/company/items?includeSettled=' + this.includeSettled));
  }
}

function base64(file: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result).split(',', 2)[1]);
    reader.onerror = () => reject(new ApiError('bookDocumentRequired', 400));
    reader.readAsDataURL(file);
  });
}
