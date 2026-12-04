import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { Api, RequestState } from './api';
import type { CompanyUser } from './company-api';
import { Locale } from './locale';

@Component({
  selector: 'app-company-users',
  imports: [FormsModule, MatButtonModule],
  template: `
    <section class="panel">
      <h2>{{ locale.t('memberAccess') }}</h2>
      @if (state.error(); as code) { <p class="error" role="alert">{{ locale.error(code) }}</p> }
      <form class="filters" #userForm="ngForm" (ngSubmit)="create()">
        <label>{{ locale.t('username') }}<input name="username" autocomplete="off" required minlength="3" maxlength="40" [(ngModel)]="username"></label>
        <label>{{ locale.t('signInPassword') }}<input type="password" name="memberPassword" autocomplete="new-password" required minlength="14" maxlength="128" [(ngModel)]="password"></label>
        <button mat-flat-button type="submit" [disabled]="userForm.invalid || state.busy()">{{ locale.t('addBookkeeper') }}</button>
      </form>
      @if (users().length) {
        <div class="table-wrap"><table>
          <thead><tr><th scope="col">{{ locale.t('username') }}</th><th scope="col">{{ locale.t('status') }}</th><th scope="col"></th></tr></thead>
          <tbody>
            @for (user of users(); track user.id) {
              <tr><td>{{ user.username }}</td><td>{{ locale.t(user.active ? 'activeUser' : 'revokedUser') }}</td><td>
                @if (user.active) {
                  <button mat-stroked-button type="button" [disabled]="state.busy()" (click)="revoke(user.id)">{{ locale.t('revokeAccess') }}</button>
                }
              </td></tr>
            }
          </tbody>
        </table></div>
      }
    </section>
  `,
})
export class CompanyUsers {
  private readonly api = inject(Api);
  readonly locale = inject(Locale);
  readonly state = new RequestState();
  readonly users = signal<CompanyUser[]>([]);
  username = '';
  password = '';

  constructor() { void this.state.run(() => this.reload()); }

  create(): Promise<void> {
    return this.state.run(async () => {
      await this.api.post('/company/users', { username: this.username, password: this.password });
      this.username = this.password = '';
      await this.reload();
    });
  }

  revoke(id: string): Promise<void> {
    return this.state.run(async () => {
      await this.api.post('/company/users/' + id + '/revoke');
      await this.reload();
    });
  }

  private async reload(): Promise<void> { this.users.set(await this.api.get<CompanyUser[]>('/company/users')); }
}
