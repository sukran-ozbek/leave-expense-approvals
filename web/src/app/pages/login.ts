import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButton, MatIconButton } from '@angular/material/button';
import { MatFormField, MatLabel, MatSuffix } from '@angular/material/form-field';
import { MatIcon } from '@angular/material/icon';
import { MatInput } from '@angular/material/input';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { Router } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { problemMessage } from '../core/format';
import { Notice } from '../ui/notice';

export const DEMO_ACCOUNTS = [
  {
    email: 'sam@kestrel.example',
    name: 'Sam Okafor',
    role: 'Employee',
    note: 'Requests leave and claims expenses',
  },
  {
    email: 'lena@kestrel.example',
    name: 'Lena Hoffmann',
    role: 'Manager',
    note: 'Approves the engineering team',
  },
  {
    email: 'omar@kestrel.example',
    name: 'Omar Haddad',
    role: 'Finance',
    note: 'Second approval on large claims, pays out',
  },
  {
    email: 'priya@kestrel.example',
    name: 'Priya Nair',
    role: 'HR',
    note: 'Sees everything, covers escalations',
  },
];

@Component({
  selector: 'app-login',
  imports: [
    FormsModule,
    MatButton,
    MatIconButton,
    MatFormField,
    MatLabel,
    MatSuffix,
    MatInput,
    MatIcon,
    MatProgressSpinner,
    Notice,
  ],
  styles: `
    .wrap {
      min-height: 100vh;
      display: grid;
      place-items: center;
      background: linear-gradient(160deg, #eef2ff, #f8fafc);
      padding: 1rem;
    }
    .panel {
      width: min(920px, 100%);
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 2rem;
      background: #fff;
      border-radius: 1rem;
      padding: 2rem;
      box-shadow: 0 10px 40px rgba(30, 27, 75, 0.08);
    }
    h1 {
      margin: 0 0 0.25rem;
      font-size: 1.6rem;
      font-weight: 600;
    }
    .lead {
      color: var(--app-muted);
      margin: 0 0 1.5rem;
    }
    form {
      display: flex;
      flex-direction: column;
      gap: 0.25rem;
    }
    .demo h2 {
      font-size: 1rem;
      margin: 0 0 0.75rem;
      font-weight: 600;
    }
    .account {
      display: flex;
      width: 100%;
      text-align: left;
      gap: 0.75rem;
      align-items: center;
      border: 1px solid var(--app-border);
      border-radius: 0.6rem;
      padding: 0.7rem 0.9rem;
      margin-bottom: 0.6rem;
      background: #fff;
      cursor: pointer;
      font: inherit;
      color: inherit;
    }
    .account:hover,
    .account:focus-visible {
      border-color: var(--app-primary);
      background: var(--app-primary-soft);
    }
    .account strong {
      display: block;
      font-weight: 600;
    }
    .account small {
      color: var(--app-muted);
    }
    .role {
      margin-left: auto;
      font-size: 0.75rem;
      font-weight: 600;
      color: #3730a3;
      background: var(--app-primary-soft);
      padding: 0.15rem 0.5rem;
      border-radius: 1rem;
    }
    .hint {
      font-size: 0.8rem;
      color: var(--app-muted);
    }
    .submit {
      height: 2.75rem;
    }
    @media (max-width: 760px) {
      .panel {
        grid-template-columns: 1fr;
      }
    }
  `,
  template: `
    <div class="wrap">
      <div class="panel">
        <div>
          <h1>ClearDesk</h1>
          <p class="lead">
            Leave, expenses and approvals for Kestrel Labs, a made-up 41-person company.
          </p>
          <form (ngSubmit)="submit()">
            <mat-form-field appearance="outline">
              <mat-label>Work email</mat-label>
              <input
                matInput
                id="email"
                name="email"
                type="email"
                autocomplete="username"
                [(ngModel)]="email"
                required
              />
            </mat-form-field>
            <mat-form-field appearance="outline">
              <mat-label>Password</mat-label>
              <input
                matInput
                id="password"
                name="password"
                [type]="showPassword() ? 'text' : 'password'"
                autocomplete="current-password"
                [(ngModel)]="password"
                required
              />
              <button
                mat-icon-button
                matSuffix
                type="button"
                [attr.aria-label]="showPassword() ? 'Hide password' : 'Show password'"
                (click)="showPassword.set(!showPassword())"
              >
                <mat-icon>{{ showPassword() ? 'visibility_off' : 'visibility' }}</mat-icon>
              </button>
            </mat-form-field>
            @if (error()) {
              <app-notice tone="error" class="mb-3">{{ error() }}</app-notice>
            }
            <button mat-flat-button class="submit" type="submit" [disabled]="busy()">
              @if (busy()) {
                <mat-spinner diameter="18" />
              } @else {
                Sign in
              }
            </button>
          </form>
        </div>
        <div class="demo">
          <h2>Try it with a demo account</h2>
          @for (a of accounts; track a.email) {
            <button type="button" class="account" (click)="useDemo(a.email)" [disabled]="busy()">
              <span>
                <strong>{{ a.name }}</strong>
                <small>{{ a.note }}</small>
              </span>
              <span class="role">{{ a.role }}</span>
            </button>
          }
          <p class="hint">
            Every demo account uses the password <code>demo1234</code>. Nothing is emailed for real.
          </p>
        </div>
      </div>
    </div>
  `,
})
export class LoginPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected readonly accounts = DEMO_ACCOUNTS;
  protected email = '';
  protected password = '';
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly showPassword = signal(false);

  protected useDemo(email: string): void {
    this.email = email;
    this.password = 'demo1234';
    void this.submit();
  }

  protected async submit(): Promise<void> {
    this.error.set(null);
    this.busy.set(true);
    try {
      const user = await this.auth.login(this.email, this.password);
      await this.router.navigateByUrl(user.role === 'Employee' ? '/leave' : '/approvals');
    } catch (err) {
      this.error.set(problemMessage(err));
    } finally {
      this.busy.set(false);
    }
  }
}
