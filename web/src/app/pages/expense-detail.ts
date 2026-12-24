import { Component, computed, inject, input, OnInit, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { MessageService } from 'primeng/api';
import { Button } from 'primeng/button';
import { Card } from 'primeng/card';
import { Message } from 'primeng/message';
import { Tag } from 'primeng/tag';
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
  imports: [RouterLink, Button, Card, Message, Tag],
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
      flex: 1;
    }
    table {
      width: 100%;
      border-collapse: collapse;
    }
    th,
    td {
      text-align: left;
      padding: 0.55rem 0.5rem;
      border-bottom: 1px solid var(--p-content-border-color);
      vertical-align: top;
    }
    th {
      font-size: 0.8rem;
      color: var(--p-text-muted-color);
      font-weight: 600;
    }
    td.num,
    th.num {
      text-align: right;
      white-space: nowrap;
    }
    .warn {
      color: var(--p-orange-700);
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
      border-left: 2px solid var(--p-primary-200);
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
      background: var(--p-primary-500);
    }
    li small {
      display: block;
      color: var(--p-text-muted-color);
    }
    .total td {
      font-weight: 700;
      border-bottom: none;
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
        <p-tag [value]="statusLabel(c.status)" [severity]="statusSeverity(c.status)" />
        @if (canReimburse()) {
          <p-button
            label="Mark as paid"
            icon="pi pi-check"
            (onClick)="reimburse(c)"
            [loading]="busy()"
          />
        }
        @if (c.canCancel && isMine()) {
          <p-button
            label="Withdraw"
            severity="secondary"
            [outlined]="true"
            (onClick)="cancel(c)"
            [loading]="busy()"
          />
        }
      </div>
      @if (c.decisionNote) {
        <p-message [severity]="c.status === 'Rejected' ? 'error' : 'info'" class="mb-3">{{
          'Note from the approver: ' + c.decisionNote
        }}</p-message>
      }
      <div class="grid">
        <p-card>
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
                      <span class="warn"
                        ><i class="pi pi-exclamation-triangle" aria-hidden="true"></i>
                        {{ i.policyWarning }}</span
                      >
                    }
                  </td>
                  <td>
                    @if (i.receipt; as r) {
                      <p-button
                        [label]="r.fileName"
                        icon="pi pi-paperclip"
                        size="small"
                        [link]="true"
                        (onClick)="openReceipt(r.id)"
                      />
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
        </p-card>
        <p-card header="History">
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
        </p-card>
      </div>
      <p><a routerLink="/expenses">Back to my expenses</a></p>
    } @else if (error()) {
      <p-message severity="error">{{ error()! }}</p-message>
    }
  `,
})
export class ExpenseDetailPage implements OnInit {
  readonly id = input.required<string>();

  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(MessageService);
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
