import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Api, decimalInput, Page, RequestState } from './api';
import type { CompanyBooks, LedgerEntry } from './company-api';
import { CompanyField, CompanyFields, FormValues, optionalDecimal } from './company-fields';
import { Locale } from './locale';

interface Asset { asset: { id: string; code: string; name: string; cost: string; }; accumulated: string; carryingAmount: string; disposedOn: string | null; }
interface StockItem { item: { id: string; code: string; name: string; unit: string; }; quantity: string; value: string; updatedOn: string | null; }
interface StockMovement { id: string; action: 'receive' | 'issue' | 'count'; date: string; quantityChange: string; valueChange: string; evidence: string; journalId: string | null; }
interface Depreciation { id: string; assetCode: string; amount: string; journalId: string; }
type Editor = 'asset' | 'item' | 'disposal' | 'movement';

@Component({
  imports: [FormsModule, MatButtonModule, RouterLink, CompanyFields],
  templateUrl: './company-assets.html',
})
export class CompanyAssetsPage {
  private readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly today = this.api.session()?.today ?? '';
  readonly assets = signal<Asset[]>([]);
  readonly items = signal<StockItem[]>([]);
  readonly history = signal<StockMovement[]>([]);
  readonly journal = signal<LedgerEntry[]>([]);
  readonly depreciation = signal<Depreciation[]>([]);
  readonly books = signal<CompanyBooks | null>(null);
  readonly editor = signal<Editor | null>(null);
  readonly selected = signal<StockItem | null>(null);
  readonly assetId = signal('');
  values: FormValues = {};
  month = this.today.slice(0, 7);
  readonly accounts = computed(() => this.books()?.accounts.filter(row => row.purpose === 'general')
    .map(row => ({ value: row.code, text: row.code + ' · ' + row.name })) ?? []);
  readonly registerFields = computed<CompanyField[]>(() => [
    { key: 'code', label: 'accountCode' }, { key: 'name', label: 'name' },
    { key: 'acquisitionEntryId', label: 'acquisitionSource', choices: this.journal().map(entry => ({ value: entry.id,
      text: this.locale.date(entry.date) + ' · ' + entry.reference })) },
    { key: 'acquiredOn', label: 'acquiredOn', type: 'date' }, { key: 'inServiceOn', label: 'inServiceOn', type: 'date' },
    { key: 'depreciationFrom', label: 'depreciationFrom', type: 'month' }, { key: 'cost', label: 'assetCost', type: 'decimal' },
    { key: 'residual', label: 'residualValue', type: 'decimal' }, { key: 'lifeMonths', label: 'lifeMonths', type: 'decimal' },
    { key: 'openingDepreciation', label: 'openingDepreciation', type: 'decimal' },
    { key: 'assetAccount', label: 'assetAccount', choices: this.accounts() },
    { key: 'accumulatedAccount', label: 'accumulatedAccount', choices: this.accounts() },
    { key: 'expenseAccount', label: 'expenseAccount', choices: this.accounts() }, { key: 'evidence', label: 'bookReference' },
  ]);
  readonly itemFields = computed<CompanyField[]>(() => [
    { key: 'code', label: 'accountCode' }, { key: 'name', label: 'name' }, { key: 'unit', label: 'unit' },
    { key: 'inventoryAccount', label: 'assetAccount', choices: this.accounts() },
  ]);
  readonly movementFields = computed<CompanyField[]>(() => [
    { key: 'action', label: 'kind', choices: [{ value: 'receive', label: 'receiveStock' }, { value: 'issue', label: 'issueStock' },
      { value: 'count', label: 'stockCount' }] },
    { key: 'date', label: 'bookDate', type: 'date' }, { key: 'quantity', label: 'quantity', type: 'decimal' },
    { key: 'unitCost', label: 'stockUnitCost', type: 'decimal', optional: true },
    { key: 'offsetAccount', label: 'offsetAccount', choices: this.accounts() }, { key: 'evidence', label: 'bookReference' },
  ]);
  readonly disposalFields = computed<CompanyField[]>(() => [{ key: 'date', label: 'bookDate', type: 'date' },
    { key: 'lossAccount', label: 'expenseAccount', choices: this.accounts() }, { key: 'evidence', label: 'bookReference' }]);

  constructor() {
    void this.state.run(async () => {
      const [assets, stock, books] = await Promise.all([this.api.get<Asset[]>('/company/assets'), this.api.get<StockItem[]>('/company/stock'),
        this.api.get<CompanyBooks>('/company/books')]);
      this.assets.set(assets);
      this.items.set(stock);
      this.books.set(books);
    });
  }

  startAsset(): Promise<void> {
    return this.state.run(async () => {
      this.journal.set((await this.api.get<Page<LedgerEntry>>('/company/journal')).items);
      this.values = { id: crypto.randomUUID(), acquiredOn: this.today, inServiceOn: this.today, depreciationFrom: this.month,
        residual: '0', openingDepreciation: '0', lifeMonths: '60' };
      this.editor.set('asset');
    });
  }

  startItem(): void { this.values = { id: crypto.randomUUID(), unit: 'kom' }; this.editor.set('item'); }
  dispose(asset: Asset): void { this.assetId.set(asset.asset.id); this.values = { date: this.today }; this.editor.set('disposal'); }
  startMove(): void { this.values = { id: crypto.randomUUID(), action: 'receive', date: this.today }; this.editor.set('movement'); }

  select(item: StockItem): Promise<void> {
    return this.state.run(async () => {
      this.selected.set(item);
      this.editor.set(null);
      this.history.set(await this.api.get<StockMovement[]>('/company/stock/' + item.item.id + '/movements'));
    });
  }

  post(): Promise<void> {
    return this.state.run(async () => {
      const form = this.values;
      switch (this.editor()) {
        case 'asset':
          await this.api.post('/company/assets', { ...form, depreciationFrom: form['depreciationFrom'] + '-01',
            cost: decimalInput(form['cost']), residual: decimalInput(form['residual']), lifeMonths: Number(form['lifeMonths']),
            openingDepreciation: decimalInput(form['openingDepreciation']) });
          this.assets.set(await this.api.get<Asset[]>('/company/assets'));
          break;
        case 'disposal':
          await this.api.post('/company/assets/' + this.assetId() + '/dispose', form);
          this.assets.set(await this.api.get<Asset[]>('/company/assets'));
          break;
        case 'item':
          await this.api.post('/company/stock', form);
          this.items.set(await this.api.get<StockItem[]>('/company/stock'));
          break;
        case 'movement': {
          const item = this.selected();
          if (!item) return;
          const path = '/company/stock/' + item.item.id + '/movements';
          await this.api.post(path, { ...form, quantity: decimalInput(form['quantity']), unitCost: optionalDecimal(form['unitCost']) });
          this.history.set(await this.api.get<StockMovement[]>(path));
          this.items.set(await this.api.get<StockItem[]>('/company/stock'));
          this.selected.set(this.items().find(row => row.item.id === item.item.id) ?? null);
          break;
        }
      }
      this.editor.set(null);
    });
  }

  depreciate(): Promise<void> {
    return this.state.run(async () => {
      const [year, month] = this.month.split('-').map(Number);
      this.depreciation.set(await this.api.post<Depreciation[]>('/company/assets/depreciation', { year, month }));
      this.assets.set(await this.api.get<Asset[]>('/company/assets'));
    });
  }
}
