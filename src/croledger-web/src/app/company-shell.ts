import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Api } from './api';
import { Locale } from './locale';

@Component({
  imports: [RouterLink, RouterLinkActive, RouterOutlet],
  template: `
    @if (api.session()?.form === 'jdoo') {
      <nav class="company-navigation" [attr.aria-label]="locale.t('companyBooks')">
        <a routerLink="/company" routerLinkActive="current" [routerLinkActiveOptions]="{ exact: true }" ariaCurrentWhenActive="page">{{ locale.t('companyBooks') }}</a>
        <a routerLink="/company/items" routerLinkActive="current" ariaCurrentWhenActive="page">{{ locale.t('companyDocuments') }}</a>
        <a routerLink="/company/bank" routerLinkActive="current" ariaCurrentWhenActive="page">{{ locale.t('bankStatements') }}</a>
        <a routerLink="/company/journal" routerLinkActive="current" ariaCurrentWhenActive="page">{{ locale.t('journal') }}</a>
        <a routerLink="/company/fiscalisation" routerLinkActive="current" ariaCurrentWhenActive="page">{{ locale.t('salesCompliance') }}</a>
        <a routerLink="/company/vat" routerLinkActive="current" ariaCurrentWhenActive="page">{{ locale.t('vatBooks') }}</a>
        @if (api.session()?.isAdmin) {
          <a routerLink="/company/payroll" routerLinkActive="current" ariaCurrentWhenActive="page">{{ locale.t('payrollModule') }}</a>
        }
        <a routerLink="/company/assets" routerLinkActive="current" ariaCurrentWhenActive="page">{{ locale.t('assetsModule') }}</a>
        <a routerLink="/company/annual" routerLinkActive="current" ariaCurrentWhenActive="page">{{ locale.t('annualModule') }}</a>
      </nav>
      <router-outlet />
    } @else {
      <p class="notice">{{ locale.t('companyOnly') }} <a routerLink="/settings">{{ locale.t('settings') }}</a></p>
    }
  `,
})
export class CompanyShell {
  readonly api = inject(Api);
  readonly locale = inject(Locale);
}
