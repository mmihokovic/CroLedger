import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, ApiError, decimalInput, RequestState } from './api';
import type { Allocation, BankLine, CompanyBooks, OpenItem, Statement, StatementSummary } from './company-api';
import { Locale } from './locale';

interface MatchForm {
  line: BankLine;
  method: 'items' | 'offset';
  allocations: Allocation[];
  offsetAccount: string;
  note: string;
}

@Component({
  imports: [FormsModule, MatButtonModule, RouterLink],
  templateUrl: './company-bank.html',
})
export class CompanyBankPage {
  private readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly books = signal<CompanyBooks | null>(null);
  readonly statements = signal<StatementSummary[]>([]);
  readonly selected = signal<Statement | null>(null);
  readonly match = signal<MatchForm | null>(null);
  private readonly openItems = signal<OpenItem[]>([]);
  readonly eligible = computed(() => {
    const line = this.match()?.line;
    if (!line) return [];
    return this.openItems().filter(item => item.kind === (line.amount.startsWith('-') ? 'payable' : 'receivable')
      && item.documentDate <= line.date && item.accountingDate <= line.date);
  });
  readonly showImport = signal(false);
  statementFile: File | null = null;
  reference = '';
  openingBalance = '';
  closingBalance = '';

  constructor() {
    void this.state.run(async () => {
      const [books, statements] = await Promise.all([
        this.api.get<CompanyBooks>('/company/books'), this.api.get<StatementSummary[]>('/company/bank/statements'),
      ]);
      this.books.set(books);
      this.statements.set(statements);
      if (statements.length) this.selected.set(await this.getStatement(statements[0].id));
    });
  }

  select(id: string): Promise<void> {
    return this.state.run(async () => {
      this.selected.set(await this.getStatement(id));
      this.match.set(null);
    });
  }

  selectFile(event: Event): void { this.statementFile = (event.target as HTMLInputElement).files?.item(0) ?? null; }

  uploadStatement(): Promise<void> {
    return this.state.run(async () => {
      if (!this.statementFile || this.statementFile.size > 250_000) throw new ApiError('statementCsv', 400);
      const statement = await this.api.post<Statement>('/company/bank/statements', {
        reference: this.reference, openingBalance: decimalInput(this.openingBalance),
        closingBalance: decimalInput(this.closingBalance), csv: await this.statementFile.text(),
      });
      this.selected.set(statement);
      this.statements.set(await this.api.get<StatementSummary[]>('/company/bank/statements'));
      this.showImport.set(false);
      this.statementFile = null;
      this.reference = this.openingBalance = this.closingBalance = '';
    });
  }

  start(line: BankLine): Promise<void> {
    return this.state.run(async () => {
      this.openItems.set(await this.api.get<OpenItem[]>('/company/items'));
      this.match.set({ line, method: 'items', allocations: [
        { itemId: '', documentAmount: '', euroAmount: line.amount.replace(/^-/, '') },
      ], offsetAccount: '', note: '' });
    });
  }

  addAllocation(match: MatchForm): void { match.allocations.push({ itemId: '', documentAmount: '', euroAmount: '' }); }

  removeAllocation(match: MatchForm, row: Allocation): void {
    match.allocations = match.allocations.filter(candidate => candidate !== row);
  }

  currency(id: string): string | undefined { return this.eligible().find(item => item.id === id)?.currency; }

  post(match: MatchForm, statementId: string): Promise<void> {
    return this.state.run(async () => {
      const allocate = match.method === 'items';
      const allocations = allocate ? match.allocations.map(allocation => ({
        itemId: allocation.itemId, euroAmount: decimalInput(allocation.euroAmount),
        documentAmount: decimalInput(this.currency(allocation.itemId) === 'EUR' ? allocation.euroAmount : allocation.documentAmount),
      })) : [];
      await this.api.post('/company/bank/lines/' + match.line.id + '/match', {
        allocations, offsetAccount: allocate ? null : match.offsetAccount, note: match.note || null,
      });
      this.match.set(null);
      const [statement, statements] = await Promise.all([
        this.getStatement(statementId), this.api.get<StatementSummary[]>('/company/bank/statements'),
      ]);
      this.selected.set(statement);
      this.statements.set(statements);
    });
  }

  private getStatement(id: string): Promise<Statement> { return this.api.get<Statement>('/company/bank/statements/' + id); }
}
