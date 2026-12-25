import { Component, computed, inject, OnInit, signal, TemplateRef, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButton } from '@angular/material/button';
import { MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormField, MatLabel } from '@angular/material/form-field';
import { MatIcon } from '@angular/material/icon';
import { MatInput } from '@angular/material/input';
import { MatTab, MatTabGroup } from '@angular/material/tabs';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { ApiService } from '../core/api.service';
import {
  formatDays,
  formatHours,
  formatMoney,
  formatPeriod,
  leaveTypeLabel,
  problemMessage,
} from '../core/format';
import { ApprovalQueue, Decision, ExpenseApprovalItem, LeaveApprovalItem } from '../core/models';
import { StatusChip } from '../ui/status-chip';
import { ToastService } from '../ui/toast.service';

interface Pending {
  kind: 'leave' | 'expense';
  id: string;
  version: number;
  decision: Decision;
  title: string;
}

type TabKey = 'leave' | 'expenses' | 'pay';

@Component({
  selector: 'app-approvals',
  imports: [
    FormsModule,
    RouterLink,
    MatButton,
    MatDialogModule,
    MatFormField,
    MatLabel,
    MatIcon,
    MatInput,
    MatTabGroup,
    MatTab,
    StatusChip,
  ],
  styles: `
    h1 {
      margin: 0 0 0.25rem;
      font-size: 1.5rem;
      font-weight: 600;
    }
    .lead {
      margin: 0 0 1rem;
      color: var(--app-muted);
    }
    .tabs {
      background: #fff;
      border: 1px solid var(--app-border);
      border-radius: 0.75rem;
      overflow: hidden;
    }
    .cards {
      display: flex;
      flex-direction: column;
      gap: 0.75rem;
      padding: 1rem;
    }
    .card {
      background: #fff;
      border: 1px solid var(--app-border);
      border-radius: 0.75rem;
      padding: 1rem;
      display: grid;
      grid-template-columns: 1fr auto;
      gap: 0.75rem;
    }
    .card h3 {
      margin: 0 0 0.25rem;
      font-size: 1rem;
      font-weight: 600;
    }
    .meta {
      color: var(--app-muted);
      font-size: 0.9rem;
    }
    .facts {
      display: flex;
      flex-wrap: wrap;
      gap: 0.4rem 1.2rem;
      margin-top: 0.5rem;
      font-size: 0.9rem;
      align-items: center;
    }
    .actions {
      display: flex;
      gap: 0.5rem;
      align-items: center;
      flex-wrap: wrap;
      justify-content: flex-end;
      align-self: start;
    }
    .note {
      font-style: italic;
      margin-top: 0.4rem;
    }
    .empty {
      padding: 2rem 0;
      text-align: center;
      color: var(--app-muted);
    }
    @media (max-width: 700px) {
      .card {
        grid-template-columns: 1fr;
      }
      .actions {
        justify-content: flex-start;
      }
    }
  `,
  template: `
    <h1>Approvals</h1>
    <p class="lead">Requests waiting for you. People get an email as soon as you decide.</p>

    <div class="tabs">
      <mat-tab-group
        [selectedIndex]="tabIndex()"
        (selectedIndexChange)="selectIndex($event)"
        animationDuration="0ms"
      >
        <mat-tab [label]="'Leave (' + (queue()?.leave?.length ?? 0) + ')'">
          <div class="cards">
            @for (r of queue()?.leave ?? []; track r.id) {
              <article class="card" [attr.aria-label]="r.employeeName + ', ' + label(r.type)">
                <div>
                  <h3>{{ r.employeeName }} · {{ label(r.type) }}</h3>
                  <div class="meta">{{ r.department }} · asked {{ hours(r.waitingHours) }} ago</div>
                  <div class="facts">
                    <span
                      ><mat-icon class="inline" aria-hidden="true">event</mat-icon>
                      {{ period(r) }} ({{ days(r.days) }})</span
                    >
                    @if (r.annualDaysLeftAfter !== null) {
                      <span [class.warn-text]="r.annualDaysLeftAfter < 3"
                        >{{ days(r.annualDaysLeftAfter) }} left after this</span
                      >
                    }
                    @if (r.alsoAway.length) {
                      <span class="warn-text"
                        ><mat-icon class="inline" aria-hidden="true">group</mat-icon> Also away:
                        {{ r.alsoAway.join(', ') }}</span
                      >
                    } @else {
                      <span>Nobody else in the team is away</span>
                    }
                  </div>
                  @if (r.reason) {
                    <div class="note">“{{ r.reason }}”</div>
                  }
                </div>
                <div class="actions">
                  @if (r.escalated) {
                    <app-status label="Waiting over 3 days" tone="warn" />
                  }
                  <button mat-stroked-button (click)="ask('leave', r, 'Reject')">Decline</button>
                  <button
                    mat-flat-button
                    (click)="decideLeave(r, 'Approve')"
                    [disabled]="busyId() === r.id"
                  >
                    <mat-icon>check</mat-icon> Approve
                  </button>
                </div>
              </article>
            } @empty {
              <p class="empty">No leave requests waiting. Nice.</p>
            }
          </div>
        </mat-tab>

        <mat-tab [label]="'Expenses (' + (queue()?.expenses?.length ?? 0) + ')'">
          <div class="cards">
            @for (c of queue()?.expenses ?? []; track c.id) {
              <article class="card" [attr.aria-label]="c.employeeName + ', ' + c.title">
                <div>
                  <h3>{{ c.employeeName }} · {{ c.title }}</h3>
                  <div class="meta">
                    {{ c.department }} ·
                    {{
                      c.step === 'Finance'
                        ? 'manager approved, waiting for finance'
                        : 'waiting for the manager'
                    }}
                    · {{ hours(c.waitingHours) }}
                  </div>
                  <div class="facts">
                    <strong>{{ money(c.total, c.currency) }}</strong>
                    <span>{{ c.itemCount }} item{{ c.itemCount === 1 ? '' : 's' }}</span>
                    @if (c.needsFinanceApproval && c.step === 'Manager') {
                      <span>Finance approves next</span>
                    }
                    @if (c.hasPolicyWarnings) {
                      <span class="warn-text"
                        ><mat-icon class="inline" aria-hidden="true">warning</mat-icon> Over policy
                        on some items</span
                      >
                    }
                  </div>
                </div>
                <div class="actions">
                  @if (c.escalated) {
                    <app-status label="Waiting over 3 days" tone="warn" />
                  }
                  <a mat-button [routerLink]="['/expenses', c.id]">Details</a>
                  <button mat-stroked-button (click)="ask('expense', c, 'Reject')">Decline</button>
                  <button
                    mat-flat-button
                    (click)="decideExpense(c, 'Approve')"
                    [disabled]="busyId() === c.id"
                  >
                    <mat-icon>check</mat-icon> Approve
                  </button>
                </div>
              </article>
            } @empty {
              <p class="empty">No claims waiting.</p>
            }
          </div>
        </mat-tab>

        @if (showPayments()) {
          <mat-tab [label]="'To pay (' + (queue()?.toReimburse?.length ?? 0) + ')'">
            <div class="cards">
              @for (c of queue()?.toReimburse ?? []; track c.id) {
                <article class="card" [attr.aria-label]="c.employeeName + ', ' + c.title">
                  <div>
                    <h3>{{ c.employeeName }} · {{ c.title }}</h3>
                    <div class="meta">
                      {{ c.department }} · approved {{ hours(c.waitingHours) }} ago
                    </div>
                    <div class="facts">
                      <strong>{{ money(c.total, c.currency) }}</strong>
                    </div>
                  </div>
                  <div class="actions">
                    <a mat-button [routerLink]="['/expenses', c.id]">Details</a>
                    <button mat-flat-button (click)="pay(c)" [disabled]="busyId() === c.id">
                      <mat-icon>payments</mat-icon> Mark as paid
                    </button>
                  </div>
                </article>
              }
            </div>
          </mat-tab>
        }
      </mat-tab-group>
    </div>

    <ng-template #declineDialog>
      <h2 mat-dialog-title>Decline {{ pending()?.title }}</h2>
      <mat-dialog-content>
        <mat-form-field appearance="outline" class="w-full" style="margin-top: 0.5rem">
          <mat-label>Reason (they'll see this)</mat-label>
          <textarea matInput rows="3" maxlength="500" [(ngModel)]="note" cdkFocusInitial></textarea>
        </mat-form-field>
      </mat-dialog-content>
      <mat-dialog-actions align="end">
        <button mat-button mat-dialog-close>Back</button>
        <button mat-flat-button class="danger" [disabled]="!note.trim()" (click)="confirmDecline()">
          Decline
        </button>
      </mat-dialog-actions>
    </ng-template>
  `,
})
export class ApprovalsPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly toast = inject(ToastService);
  private readonly dialog = inject(MatDialog);
  private readonly declineDialog = viewChild.required<TemplateRef<unknown>>('declineDialog');
  private dialogRef: MatDialogRef<unknown> | null = null;

  protected readonly queue = signal<ApprovalQueue | null>(null);
  protected readonly tab = signal<TabKey>('leave');
  protected readonly busyId = signal<string | null>(null);
  protected readonly pending = signal<Pending | null>(null);
  protected note = '';

  protected readonly showPayments = computed(() => (this.queue()?.toReimburse.length ?? 0) > 0);
  private readonly tabKeys = computed<TabKey[]>(() =>
    this.showPayments() ? ['leave', 'expenses', 'pay'] : ['leave', 'expenses'],
  );
  protected readonly tabIndex = computed(() => Math.max(0, this.tabKeys().indexOf(this.tab())));

  protected readonly label = leaveTypeLabel;
  protected readonly days = formatDays;
  protected readonly hours = formatHours;
  protected readonly money = formatMoney;
  protected period(r: LeaveApprovalItem): string {
    return formatPeriod(r.startDate, r.endDate, r.halfDay);
  }

  ngOnInit(): void {
    this.load(true);
  }

  protected selectIndex(i: number): void {
    this.tab.set(this.tabKeys()[i] ?? 'leave');
  }

  private load(pickTab = false): void {
    this.api.approvals().subscribe((q) => {
      this.queue.set(q);
      if (pickTab) {
        this.tab.set(
          q.leave.length
            ? 'leave'
            : q.expenses.length
              ? 'expenses'
              : q.toReimburse.length
                ? 'pay'
                : 'leave',
        );
      }
    });
  }

  protected ask(
    kind: 'leave' | 'expense',
    item: LeaveApprovalItem | ExpenseApprovalItem,
    decision: Decision,
  ): void {
    this.note = '';
    const title =
      kind === 'leave' ? `${item.employeeName}'s leave` : `${item.employeeName}'s claim`;
    this.pending.set({ kind, id: item.id, version: item.version, decision, title });
    this.dialogRef = this.dialog.open(this.declineDialog(), {
      width: '28rem',
      autoFocus: 'dialog',
    });
    this.dialogRef.afterClosed().subscribe(() => {
      this.dialogRef = null;
    });
  }

  protected confirmDecline(): void {
    const p = this.pending();
    if (!p) {
      return;
    }
    this.pending.set(null);
    this.dialogRef?.close();
    const call =
      p.kind === 'leave'
        ? this.api.decideLeave(p.id, p.decision, p.version, this.note)
        : this.api.decideExpense(p.id, p.decision, p.version, this.note);
    this.run(p.id, call, 'Declined', 'They get an email with your reason.');
  }

  protected decideLeave(r: LeaveApprovalItem, decision: Decision): void {
    this.run(
      r.id,
      this.api.decideLeave(r.id, decision, r.version),
      'Approved',
      `${r.employeeName} gets an email.`,
    );
  }

  protected decideExpense(c: ExpenseApprovalItem, decision: Decision): void {
    const next =
      c.needsFinanceApproval && c.step === 'Manager'
        ? 'It goes to finance for the second approval.'
        : `${c.employeeName} gets an email.`;
    this.run(c.id, this.api.decideExpense(c.id, decision, c.version), 'Approved', next);
  }

  protected pay(c: ExpenseApprovalItem): void {
    this.run(
      c.id,
      this.api.reimburse(c.id, c.version),
      'Marked as paid',
      `${c.employeeName} gets an email.`,
    );
  }

  private run(id: string, call: Observable<unknown>, summary: string, detail: string): void {
    this.busyId.set(id);
    call.subscribe({
      next: () => {
        this.busyId.set(null);
        this.toast.add({ severity: 'success', summary, detail });
        this.load();
      },
      error: (err) => {
        this.busyId.set(null);
        this.toast.add({ severity: 'error', summary: 'Not saved', detail: problemMessage(err) });
        this.load();
      },
    });
  }
}
