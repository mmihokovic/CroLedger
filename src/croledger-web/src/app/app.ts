import { DOCUMENT } from '@angular/common';
import { Component, computed, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Api, RequestState } from './api';
import { Locale, Message } from './locale';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, FormsModule, MatButtonModule],
  templateUrl: './app.html',
})
export class App {
  readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  private readonly document = inject(DOCUMENT);
  readonly navigation = computed<{ label: Message; path: string }[]>(() => [
    { label: 'dashboard', path: '/dashboard' },
    { label: 'invoices', path: '/invoices' },
    { label: 'customers', path: '/customers' },
    this.api.session()?.form === 'jdoo' ? { label: 'companyBooks', path: '/company' } : { label: 'receipts', path: '/receipts' },
    ...(this.api.session()?.form === 'obrt' && this.api.session()?.isAdmin
      ? [{ label: 'taxes' as const, path: '/taxes' }] : []),
    ...(this.api.session()?.isAdmin ? [{ label: 'clifMenu' as const, path: '/imports' }] : []),
    { label: 'settings', path: '/settings' },
  ]);

  password = '';
  username = '';
  setupCode = '';

  constructor() { void this.refresh(); }

  refresh(): Promise<void> { return this.state.run(() => this.api.refreshSession()); }

  skip(event: Event): void {
    event.preventDefault();
    this.document.getElementById('main-content')?.focus();
  }

  authenticate(setup: boolean): Promise<void> {
    return this.state.run(async () => {
      await this.api.post<void>(setup ? '/session/setup' : '/session/login',
        setup ? { setupCode: this.setupCode, password: this.password } : { username: this.username, password: this.password });
      this.password = '';
      this.setupCode = '';
      await this.api.refreshSession();
    });
  }

  logout(): Promise<void> {
    return this.state.run(async () => {
      await this.api.post<void>('/session/logout');
      await this.api.refreshSession();
    });
  }
}
