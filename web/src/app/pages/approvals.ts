import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MessageService } from 'primeng/api';
import { Button } from 'primeng/button';
import { Dialog } from 'primeng/dialog';
import { Tab, TabList, TabPanel, TabPanels, Tabs } from 'primeng/tabs';
import { Tag } from 'primeng/tag';
import { Textarea } from 'primeng/textarea';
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

interface Pending {
  kind: 'leave' | 'expense';
  id: string;
  version: number;
  decision: Decision;
  title: string;
}

@Component({
  selector: 'app-approvals',
  imports: [
    FormsModule,
    RouterLink,
    Button,
    Dialog,
    Tabs,
    TabList,
    Tab,
    TabPanels,
    TabPanel,
    Tag,
    Textarea,
  ],
  styles: `
    h1 {
      margin: 0 0 0.25rem;
      font-size: 1.5rem;
    }
    .lead {
      margin: 0 0 1rem;
      color: var(--p-text-muted-color);
    }
    .cards {
      display: flex;
      flex-direction: column;
      gap: 0.75rem;
      padding-top: 0.5rem;
    }
    .card {
      background: #fff;
      border: 1px solid var(--p-content-border-color);
      border-radius: 0.75rem;
      padding: 1rem;
      display: grid;
      grid-template-columns: 1fr auto;
      gap: 0.75rem;
    }
    .card h3 {
      margin: 0 0 0.25rem;
      font-size: 1rem;
    }
    .meta {
      color: var(--p-text-muted-color);
      font-size: 0.9rem;
    }
    .facts {
      display: flex;
      flex-wrap: wrap;
      gap: 0.4rem 1.2rem;
      margin-top: 0.5rem;
      font-size: 0.9rem;
    }
    .facts .warn {
      color: var(--p-orange-700);
    }
    .actions {
      display: flex;
      gap: 0.5rem;
      align-items: flex-start;
      flex-wrap: wrap;
      justify-content: flex-end;
    }
    .note {
      font-style: italic;
      margin-top: 0.4rem;
    }
    .empty {
      padding: 2rem 0;
      text-align: center;
      color: var(--p-text-muted-color);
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

    <p-tabs [value]="tab()" (valueChange)="tab.set($any($event))">
      <p-tablist>
        <p-tab value="leave">Leave ({{ queue()?.leave?.length ?? 0 }})</p-tab>
        <p-tab value="expenses">Expenses ({{ queue()?.expenses?.length ?? 0 }})</p-tab>
        @if (showPayments()) {
          <p-tab value="pay">To pay ({{ queue()?.toReimburse?.length ?? 0 }})</p-tab>
        }
      </p-tablist>
      <p-tabpanels>
        <p-tabpanel value="leave">
          <div class="cards">
            @for (r of queue()?.leave ?? []; track r.id) {
              <article class="card" [attr.aria-label]="r.employeeName + ', ' + label(r.type)">
                <div>
                  <h3>{{ r.employeeName }} · {{ label(r.type) }}</h3>
                  <div class="meta">{{ r.department }} · asked {{ hours(r.waitingHours) }} ago</div>
                  <div class="facts">
                    <span
                      ><i class="pi pi-calendar" aria-hidden="true"></i> {{ period(r) }} ({{
                        days(r.days)
                      }})</span
                    >
                    @if (r.annualDaysLeftAfter !== null) {
                      <span [class.warn]="r.annualDaysLeftAfter < 3"
                        >{{ days(r.annualDaysLeftAfter) }} left after this</span
                      >
                    }
                    @if (r.alsoAway.length) {
                      <span class="warn"
                        ><i class="pi pi-users" aria-hidden="true"></i> Also away:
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
                    <p-tag value="Waiting over 3 days" severity="warn" />
                  }
                  <p-button
                    label="Decline"
                    severity="secondary"
                    [outlined]="true"
                    (onClick)="ask('leave', r, 'Reject')"
                  />
                  <p-button
                    label="Approve"
                    icon="pi pi-check"
                    (onClick)="decideLeave(r, 'Approve')"
                    [loading]="busyId() === r.id"
                  />
                </div>
              </article>
            } @empty {
              <p class="empty">No leave requests waiting. Nice.</p>
            }
          </div>
        </p-tabpanel>

        <p-tabpanel value="expenses">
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
                      <span class="warn"
                        ><i class="pi pi-exclamation-triangle" aria-hidden="true"></i> Over policy
                        on some items</span
                      >
                    }
                  </div>
                </div>
                <div class="actions">
                  @if (c.escalated) {
                    <p-tag value="Waiting over 3 days" severity="warn" />
                  }
                  <p-button
                    label="Details"
                    severity="secondary"
                    [text]="true"
                    [routerLink]="['/expenses', c.id]"
                  />
                  <p-button
                    label="Decline"
                    severity="secondary"
                    [outlined]="true"
                    (onClick)="ask('expense', c, 'Reject')"
                  />
                  <p-button
                    label="Approve"
                    icon="pi pi-check"
                    (onClick)="decideExpense(c, 'Approve')"
                    [loading]="busyId() === c.id"
                  />
                </div>
              </article>
            } @empty {
              <p class="empty">No claims waiting.</p>
            }
          </div>
        </p-tabpanel>

        @if (showPayments()) {
          <p-tabpanel value="pay">
            <div class="cards">
              @for (c of queue()?.toReimburse ?? []; track c.id) {
                <article class="card">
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
                    <p-button
                      label="Details"
                      severity="secondary"
                      [text]="true"
                      [routerLink]="['/expenses', c.id]"
                    />
                    <p-button
                      label="Mark as paid"
                      icon="pi pi-wallet"
                      (onClick)="pay(c)"
                      [loading]="busyId() === c.id"
                    />
                  </div>
                </article>
              } @empty {
                <p class="empty">Nothing to pay out.</p>
              }
            </div>
          </p-tabpanel>
        }
      </p-tabpanels>
    </p-tabs>

    <p-dialog
      [header]="'Decline: ' + (pending()?.title ?? '')"
      [visible]="pending() !== null"
      (visibleChange)="!$event && pending.set(null)"
      [modal]="true"
      [style]="{ width: '28rem' }"
    >
      <label for="note" style="font-weight: 600; display: block; margin-bottom: 0.4rem"
        >Reason (they'll see this)</label
      >
      <textarea
        pTextarea
        id="note"
        rows="3"
        class="w-full"
        [(ngModel)]="note"
        maxlength="500"
      ></textarea>
      <ng-template #footer>
        <p-button label="Back" severity="secondary" [text]="true" (onClick)="pending.set(null)" />
        <p-button
          label="Decline"
          severity="danger"
          [disabled]="!note.trim()"
          (onClick)="confirmDecline()"
        />
      </ng-template>
    </p-dialog>
  `,
})
export class ApprovalsPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly toast = inject(MessageService);

  protected readonly queue = signal<ApprovalQueue | null>(null);
  protected readonly tab = signal<string>('leave');
  protected readonly busyId = signal<string | null>(null);
  protected readonly pending = signal<Pending | null>(null);
  protected note = '';

  protected readonly showPayments = computed(() => (this.queue()?.toReimburse.length ?? 0) > 0);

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
  }

  protected confirmDecline(): void {
    const p = this.pending();
    if (!p) {
      return;
    }
    this.pending.set(null);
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

  private run(
    id: string,
    call: ReturnType<ApiService['decideLeave']>,
    summary: string,
    detail: string,
  ): void {
    this.busyId.set(id);
    call.subscribe({
      next: () => {
        this.busyId.set(null);
        this.toast.add({ severity: 'success', summary, detail });
        this.load();
      },
      error: (err) => {
        this.busyId.set(null);
        this.toast.add({
          severity: 'error',
          summary: 'Not saved',
          detail: problemMessage(err),
          life: 6000,
        });
        this.load();
      },
    });
  }
}
