import { Component, computed, inject, input, OnInit, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { MatIcon } from '@angular/material/icon';
import { Router, RouterLink } from '@angular/router';
import { ApiService, openBlob } from '../core/api.service';
import { AuthService } from '../core/auth.service';
import {
  expenseStatusLabel,
  expenseStatusSeverity,
  formatDayYear,
  formatMoney,
  problemMessage,
} from '../core/format';
import { ApprovalStep, ExpenseClaim } from '../core/models';
import { Notice } from '../ui/notice';
import { StatusChip } from '../ui/status-chip';
import { ToastService } from '../ui/toast.service';

const STEP_LABEL: Record<ApprovalStep['action'], string> = {
  Submitted: 'Submitted',
  Approved: 'Approved by manager',
  FinanceApproved: 'Approved by finance',
  Rejected: 'Declined',
  Cancelled: 'Withdrawn',
  Reimbursed: 'Paid',
};

@Component({
  selector: 'app-expense-detail',
  imports: [RouterLink, MatButton, MatIcon, Notice, StatusChip],
  styles: `
    .head {
      display: flex;
      align-items: center;
      gap: 1rem;
      flex-wrap: wrap;
      margin-bottom: 1rem;
    }
    h1 {
      margin: 0;
      font-size: 1.5rem;
      font-weight: 600;
      flex: 1;
    }
    h2 {
      margin: 0 0 0.75rem;
      font-size: 1.05rem;
      font-weight: 600;
    }
    table {
      width: 100%;
      border-collapse: collapse;
    }
    th,
    td {
      text-align: left;
      padding: 0.55rem 0.5rem;
      border-bottom: 1px solid var(--app-border);
      vertical-align: top;
    }
    th {
      font-size: 0.8rem;
      color: var(--app-muted);
      font-weight: 600;
    }
    td.num,
    th.num {
      text-align: right;
      white-space: nowrap;
    }
    td.date {
      white-space: nowrap;
    }
    .warn {
      font-size: 0.85rem;
      display: block;
    }
    .grid {
      display: grid;
      grid-template-columns: 1fr 300px;
      gap: 1.25rem;
      align-items: start;
    }
    ol {
      list-style: none;
      margin: 0;
      padding: 0;
    }
    li {
      padding: 0.5rem 0 0.5rem 1.2rem;
      border-left: 2px solid #c7d2fe;
      position: relative;
    }
    li::before {
      content: '';
      position: absolute;
      left: -6px;
      top: 0.85rem;
      width: 10px;
      height: 10px;
      border-radius: 50%;
      background: var(--app-primary);
    }
    li small {
      display: block;
      color: var(--app-muted);
    }
    .total td {
      font-weight: 700;
      border-bottom: none;
    }
    .receipt {
      padding: 0 0.5rem;
      min-width: 0;
    }
    @media (max-width: 900px) {
      .grid {
        grid-template-columns: 1fr;
      }
    }
  `,
  template: `
    @if (claim(); as c) {
      <div class="head">
        <h1>{{ c.title }}</h1>
        <app-status [label]="statusLabel(c.status)" [tone]="statusSeverity(c.status)" />
        @if (canReimburse()) {
          <button mat-flat-button (click)="reimburse(c)" [disabled]="busy()">
            <mat-icon>payments</mat-icon> Mark as paid
          </button>
        }
        @if (c.canCancel && isMine()) {
          <button mat-stroked-button (click)="cancel(c)" [disabled]="busy()">Withdraw</button>
        }
      </div>
      @if (c.decisionNote) {
        <app-notice
          [tone]="c.status === 'Rejected' ? 'error' : 'info'"
          class="mb-3"
          style="display: block"
          >Note from the approver: {{ c.decisionNote }}</app-notice
        >
      }
      <div class="grid">
        <section class="panel">
          <p>
            {{ c.employeeName }} · submitted {{ when(c.submittedAtUtc) }}
            @if (c.needsFinanceApproval) {
              · needs finance approval
            }
          </p>
          <table>
            <thead>
              <tr>
                <th>Date</th>
                <th>Category</th>
                <th>Description</th>
                <th>Receipt</th>
                <th class="num">Amount</th>
              </tr>
            </thead>
            <tbody>
              @for (i of c.items; track i.id) {
                <tr>
                  <td class="date">{{ day(i.date) }}</td>
                  <td>{{ i.category }}</td>
                  <td>
                    {{ i.description }}
                    @if (i.policyWarning) {
                      <span class="warn warn-text"
                        ><mat-icon class="inline" aria-hidden="true">warning</mat-icon>
                        {{ i.policyWarning }}</span
                      >
                    }
                  </td>
                  <td>
                    @if (i.receipt; as r) {
                      <button mat-button class="receipt" (click)="openReceipt(r.id)">
                        <mat-icon>attach_file</mat-icon>{{ r.fileName }}
                      </button>
                    } @else {
                      –
                    }
                  </td>
                  <td class="num">{{ money(i.amount, c.currency) }}</td>
                </tr>
              }
              <tr class="total">
                <td colspan="4">Total</td>
                <td class="num">{{ money(c.total, c.currency) }}</td>
              </tr>
            </tbody>
          </table>
        </section>
        <section class="panel">
          <h2>History</h2>
          <ol>
            @for (h of c.history; track $index) {
              <li>
                <strong>{{ stepLabel(h.action) }}</strong>
                <small>{{ h.actorName }} · {{ when(h.atUtc) }}</small>
                @if (h.note) {
                  <small>“{{ h.note }}”</small>
                }
              </li>
            }
          </ol>
        </section>
      </div>
      <p><a routerLink="/expenses">Back to my expenses</a></p>
    } @else if (error()) {
      <app-notice tone="error">{{ error() }}</app-notice>
    }
  `,
})
export class ExpenseDetailPage implements OnInit {
  readonly id = input.required<string>();

  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);

  protected readonly claim = signal<ExpenseClaim | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly busy = signal(false);

  protected readonly isMine = computed(() => this.claim()?.employeeId === this.auth.user()?.id);
  protected readonly canReimburse = computed(
    () =>
      this.claim()?.status === 'Approved' &&
      this.auth.hasRole('Finance', 'Admin') &&
      !this.isMine(),
  );

  protected readonly money = formatMoney;
  protected readonly day = formatDayYear;
  protected readonly statusLabel = expenseStatusLabel;
  protected readonly statusSeverity = expenseStatusSeverity;
  protected stepLabel(a: ApprovalStep['action']): string {
    return STEP_LABEL[a];
  }
  protected when(utc: string): string {
    return new Date(utc).toLocaleString('en-GB', {
      day: 'numeric',
      month: 'short',
      hour: '2-digit',
      minute: '2-digit',
    });
  }

  ngOnInit(): void {
    this.api.expense(this.id()).subscribe({
      next: (c) => this.claim.set(c),
      error: (err) => this.error.set(problemMessage(err)),
    });
  }

  protected openReceipt(id: string): void {
    this.api.receipt(id).subscribe({
      next: openBlob,
      error: (err) =>
        this.toast.add({
          severity: 'error',
          summary: 'Couldn’t open the receipt',
          detail: problemMessage(err),
        }),
    });
  }

  protected reimburse(c: ExpenseClaim): void {
    this.busy.set(true);
    this.api.reimburse(c.id, c.version).subscribe({
      next: (updated) => {
        this.busy.set(false);
        this.claim.set(updated);
        this.toast.add({
          severity: 'success',
          summary: 'Marked as paid',
          detail: `${c.employeeName} gets an email.`,
        });
      },
      error: (err) => {
        this.busy.set(false);
        this.toast.add({
          severity: 'error',
          summary: 'Couldn’t update',
          detail: problemMessage(err),
        });
      },
    });
  }

  protected cancel(c: ExpenseClaim): void {
    this.busy.set(true);
    this.api.cancelExpense(c.id).subscribe({
      next: () => {
        this.toast.add({ severity: 'info', summary: 'Claim withdrawn' });
        void this.router.navigateByUrl('/expenses');
      },
      error: (err) => {
        this.busy.set(false);
        this.toast.add({
          severity: 'error',
          summary: 'Couldn’t withdraw',
          detail: problemMessage(err),
        });
      },
    });
  }
}
