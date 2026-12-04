import { bootstrapApplication } from '@angular/platform-browser';
import { provideRouter, Routes } from '@angular/router';
import { App } from './app/app';

const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
  { path: 'dashboard', loadComponent: () => import('./app/dashboard').then(m => m.DashboardPage) },
  { path: 'invoices', pathMatch: 'full', loadComponent: () => import('./app/invoices').then(m => m.InvoicesPage) },
  { path: 'invoices/new', loadComponent: () => import('./app/invoice-editor').then(m => m.InvoiceEditor) },
  { path: 'invoices/:id/edit', loadComponent: () => import('./app/invoice-editor').then(m => m.InvoiceEditor) },
  { path: 'invoices/:id', loadComponent: () => import('./app/invoice-detail').then(m => m.InvoiceDetail) },
  { path: 'customers', loadComponent: () => import('./app/customers').then(m => m.CustomersPage) },
  { path: 'receipts', loadComponent: () => import('./app/receipts').then(m => m.ReceiptsPage) },
  { path: 'settings', loadComponent: () => import('./app/settings').then(m => m.SettingsPage) },
  { path: '**', redirectTo: 'dashboard' },
];

bootstrapApplication(App, { providers: [provideRouter(routes)] }).catch(console.error);
