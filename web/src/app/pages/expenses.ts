import { Component, inject, OnInit, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatIcon } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { ApiService } from '../core/api.service';
import { expenseStatusLabel, expenseStatusSeverity, formatMoney } from '../core/format';
import { ExpenseSummary } from '../core/models';
import { StatusChip } from '../ui/status-chip';

@Component({
  selector: 'app-expenses',
  imports: [RouterLink, MatButton, MatIcon, StatusChip],
  styles: `
    .head {
      display: flex;
      align-items: center;
      justify-content: space-between;
      margin-bottom: 1rem;
    }
    h1 {
      margin: 0;
      font-size: 1.5rem;
      font-weight: 600;
    }
    .list {
      display: flex;
      flex-direction: column;
      gap: 0.6rem;
    }
    a.claim {
      display: flex;
      gap: 1rem;
      align-items: center;
      background: #fff;
      border: 1px solid var(--app-border);
      border-radius: 0.75rem;
      padding: 0.8rem 1rem;
      color: inherit;
      text-decoration: none;
    }
    a.claim:hover,
    a.claim:focus-visible {
      border-color: var(--app-primary);
    }
    .what {
      flex: 1;
      min-width: 0;
    }
    .what small {
      display: block;
      color: var(--app-muted);
      margin-top: 0.15rem;
    }
    .amount {
      font-weight: 600;
      min-width: 7rem;
      text-align: right;
    }
  `,
  template: `
    <div class="head">
      <h1>My expenses</h1>
      <a mat-flat-button routerLink="/expenses/new"><mat-icon>add</mat-icon> New claim</a>
    </div>
    <div class="list">
      @for (c of claims(); track c.id) {
        <a class="claim" [routerLink]="['/expenses', c.id]">
          <div class="what">
            <strong>{{ c.title }}</strong>
            <small>
              Submitted {{ submitted(c.submittedAtUtc) }} · {{ c.itemCount }} item{{
                c.itemCount === 1 ? '' : 's'
              }}
              @if (c.hasPolicyWarnings) {
                ·
                <span class="warn-text"
                  ><mat-icon class="inline" aria-hidden="true">warning</mat-icon> over policy</span
                >
              }
            </small>
          </div>
          <span class="amount">{{ money(c.total, c.currency) }}</span>
          <app-status [label]="statusLabel(c.status)" [tone]="statusSeverity(c.status)" />
        </a>
      } @empty {
        <p>No claims yet. Use “New claim” to add your first one.</p>
      }
    </div>
  `,
})
export class ExpensesPage implements OnInit {
  private readonly api = inject(ApiService);
  protected readonly claims = signal<ExpenseSummary[]>([]);
  protected readonly money = formatMoney;
  protected readonly statusLabel = expenseStatusLabel;
  protected readonly statusSeverity = expenseStatusSeverity;

  ngOnInit(): void {
    this.api.myExpenses().subscribe((c) => this.claims.set(c));
  }

  protected submitted(utc: string): string {
    return new Date(utc).toLocaleDateString('en-GB', {
      day: 'numeric',
      month: 'short',
      year: 'numeric',
    });
  }
}
