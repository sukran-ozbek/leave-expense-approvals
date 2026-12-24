import { Component, inject, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Button } from 'primeng/button';
import { Tag } from 'primeng/tag';
import { ApiService } from '../core/api.service';
import { expenseStatusLabel, expenseStatusSeverity, formatMoney } from '../core/format';
import { ExpenseSummary } from '../core/models';

@Component({
  selector: 'app-expenses',
  imports: [RouterLink, Button, Tag],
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
      border: 1px solid var(--p-content-border-color);
      border-radius: 0.75rem;
      padding: 0.8rem 1rem;
      color: inherit;
      text-decoration: none;
    }
    a.claim:hover {
      border-color: var(--p-primary-color);
    }
    .what {
      flex: 1;
      min-width: 0;
    }
    .what small {
      display: block;
      color: var(--p-text-muted-color);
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
      <p-button label="New claim" icon="pi pi-plus" routerLink="/expenses/new" />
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
                · <i class="pi pi-exclamation-triangle" aria-hidden="true"></i> over policy
              }
            </small>
          </div>
          <span class="amount">{{ money(c.total, c.currency) }}</span>
          <p-tag [value]="statusLabel(c.status)" [severity]="statusSeverity(c.status)" />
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
