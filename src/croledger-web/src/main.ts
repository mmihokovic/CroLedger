import { bootstrapApplication } from '@angular/platform-browser';
import { provideRouter, Routes } from '@angular/router';
import { App } from './app/app';

const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
  { path: 'dashboard', loadComponent: () => import('./app/dashboard').then(m => m.DashboardPage) },
  { path: 'invoices', pathMatch: 'full', loadComponent: () => import('./app/invoices').then(m => m.InvoicesPage) },
  { path: 'domestic', loadComponent: () => import('./app/company-fiscal').then(m => m.CompanyFiscalPage) },
  { path: 'domestic/sales', loadComponent: () => import('./app/trade-sales').then(m => m.TradeSalesPage) },
  { path: 'invoices/new', loadComponent: () => import('./app/invoice-editor').then(m => m.InvoiceEditor) },
  { path: 'invoices/:id/edit', loadComponent: () => import('./app/invoice-editor').then(m => m.InvoiceEditor) },
  { path: 'invoices/:id', loadComponent: () => import('./app/invoice-detail').then(m => m.InvoiceDetail) },
  { path: 'customers/import', loadComponent: () => import('./app/customer-import').then(m => m.CustomerImportPage) },
  { path: 'customers', loadComponent: () => import('./app/customers').then(m => m.CustomersPage) },
  { path: 'receipts/revolut', loadComponent: () => import('./app/revolut').then(m => m.RevolutPage) },
  { path: 'receipts', loadComponent: () => import('./app/receipts').then(m => m.ReceiptsPage) },
  { path: 'taxes/close', loadComponent: () => import('./app/year-close').then(m => m.YearClosePage) },
  { path: 'taxes/profile', loadComponent: () => import('./app/trade-profile').then(m => m.TradeProfilePage) },
  { path: 'taxes/conversion/:year', loadComponent: () => import('./app/conversion').then(m => m.ConversionPage) },
  { path: 'taxes/handover/:year', loadComponent: () => import('./app/handover').then(m => m.HandoverPage) },
  { path: 'taxes/calendar', loadComponent: () => import('./app/flat-rate-tax-calendar').then(m => m.FlatRateTaxCalendarPage) },
  { path: 'taxes/settlement', loadComponent: () => import('./app/posd-settlement').then(m => m.PosdSettlementPage) },
  { path: 'taxes/advances', loadComponent: () => import('./app/flat-rate-advances').then(m => m.FlatRateAdvancesPage) },
  { path: 'taxes/contributions', loadComponent: () => import('./app/flat-rate-contributions').then(m => m.FlatRateContributionsPage) },
  { path: 'taxes/trace/:year/:id', loadComponent: () => import('./app/posd-trace').then(m => m.PosdTracePage) },
  { path: 'taxes', loadComponent: () => import('./app/flat-rate-tax').then(m => m.FlatRateTaxPage) },
  { path: 'imports/:id/transfer', loadComponent: () => import('./app/transfer').then(m => m.TransferPage) },
  { path: 'imports', loadComponent: () => import('./app/imports').then(m => m.ImportsPage) },
  { path: 'setup-import', loadComponent: () => import('./app/setup-import').then(m => m.SetupImportPage) },
  { path: 'registry-preview', loadComponent: () => import('./app/register-prototype/preview').then(m => m.RegisterPreview) },
  { path: 'settings', loadComponent: () => import('./app/settings').then(m => m.SettingsPage) },
  {
    path: 'company', loadComponent: () => import('./app/company-shell').then(m => m.CompanyShell), children: [
      { path: '', pathMatch: 'full', loadComponent: () => import('./app/company-opening').then(m => m.CompanyOpeningPage) },
      { path: 'items', loadComponent: () => import('./app/company-items').then(m => m.CompanyItemsPage) },
      { path: 'bank', loadComponent: () => import('./app/company-bank').then(m => m.CompanyBankPage) },
      { path: 'journal', loadComponent: () => import('./app/company-journal').then(m => m.CompanyJournalPage) },
      { path: 'fiscalisation', loadComponent: () => import('./app/company-fiscal').then(m => m.CompanyFiscalPage) },
      { path: 'vat', loadComponent: () => import('./app/company-vat').then(m => m.CompanyVatPage) },
      { path: 'payroll', loadComponent: () => import('./app/company-payroll').then(m => m.CompanyPayrollPage) },
      { path: 'assets', loadComponent: () => import('./app/company-assets').then(m => m.CompanyAssetsPage) },
      { path: 'annual', loadComponent: () => import('./app/company-annual').then(m => m.CompanyAnnualPage) },
    ],
  },
  { path: '**', redirectTo: 'dashboard' },
];

bootstrapApplication(App, { providers: [provideRouter(routes)] }).catch(console.error);
