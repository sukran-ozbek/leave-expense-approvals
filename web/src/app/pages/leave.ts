import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButton } from '@angular/material/button';
import { MatCheckbox } from '@angular/material/checkbox';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormField, MatHint, MatLabel, MatSuffix } from '@angular/material/form-field';
import { MatInput } from '@angular/material/input';
import { MatOption, MatSelect } from '@angular/material/select';
import { ApiService } from '../core/api.service';
import {
  formatDays,
  formatPeriod,
  leaveStatusSeverity,
  leaveTypeLabel,
  problemMessage,
  toIsoDay,
} from '../core/format';
import { LeaveBalance, LeavePreview, LeaveRequest, LeaveType } from '../core/models';
import { Notice } from '../ui/notice';
import { StatusChip } from '../ui/status-chip';
import { ToastService } from '../ui/toast.service';

@Component({
  selector: 'app-leave',
  imports: [
    FormsModule,
    MatButton,
    MatCheckbox,
    MatDatepickerModule,
    MatFormField,
    MatLabel,
    MatHint,
    MatSuffix,
    MatInput,
    MatSelect,
    MatOption,
    Notice,
    StatusChip,
  ],
  styles: `
    .grid {
      display: grid;
      grid-template-columns: minmax(300px, 380px) 1fr;
      gap: 1.25rem;
      align-items: start;
    }
    .stats {
      display: grid;
      grid-template-columns: repeat(3, 1fr);
      gap: 0.75rem;
      margin-bottom: 1.25rem;
    }
    .stat {
      background: #fff;
      border: 1px solid var(--app-border);
      border-radius: 0.75rem;
      padding: 0.9rem 1rem;
    }
    .stat span {
      display: block;
      font-size: 0.8rem;
      color: var(--app-muted);
    }
    .stat strong {
      font-size: 1.6rem;
      font-weight: 600;
    }
    form {
      display: flex;
      flex-direction: column;
      gap: 0.25rem;
    }
    .preview {
      background: var(--app-primary-soft);
      border-radius: 0.5rem;
      padding: 0.6rem 0.8rem;
      font-size: 0.9rem;
      margin-bottom: 0.75rem;
    }
    .list {
      display: flex;
      flex-direction: column;
      gap: 0.6rem;
    }
    .req {
      display: flex;
      align-items: center;
      gap: 1rem;
      background: #fff;
      border: 1px solid var(--app-border);
      border-radius: 0.75rem;
      padding: 0.8rem 1rem;
    }
    .req .what {
      flex: 1;
      min-width: 0;
    }
    .req small {
      display: block;
      color: var(--app-muted);
      margin-top: 0.15rem;
    }
    .half {
      margin: -0.25rem 0 0.5rem;
    }
    h1 {
      margin: 0 0 1rem;
      font-size: 1.5rem;
      font-weight: 600;
    }
    h2 {
      font-size: 1.05rem;
      margin: 0 0 0.75rem;
      font-weight: 600;
    }
    @media (max-width: 900px) {
      .grid {
        grid-template-columns: 1fr;
      }
    }
  `,
  template: `
    <h1>My leave</h1>
    @if (balance(); as b) {
      <div class="stats" [attr.aria-label]="'Annual leave ' + b.year">
        <div class="stat">
          <span>Annual leave {{ b.year }}</span
          ><strong>{{ b.entitlement }}</strong> days
        </div>
        <div class="stat">
          <span>Approved or taken</span><strong>{{ b.approved }}</strong> days
        </div>
        <div class="stat">
          <span>Left to request</span><strong>{{ b.available }}</strong> days
          @if (b.pending > 0) {
            <small> ({{ b.pending }} pending)</small>
          }
        </div>
      </div>
    }
    <div class="grid">
      <section class="panel">
        <h2>Request time off</h2>
        <form (ngSubmit)="submit()">
          <mat-form-field appearance="outline">
            <mat-label>Type</mat-label>
            <mat-select name="type" [(ngModel)]="type" (selectionChange)="refreshPreview()">
              @for (t of types; track t.value) {
                <mat-option [value]="t.value">{{ t.label }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>First and last day</mat-label>
            <mat-date-range-input [rangePicker]="picker" [min]="minDate()">
              <input
                matStartDate
                name="start"
                placeholder="From"
                [(ngModel)]="start"
                (dateChange)="refreshPreview()"
              />
              <input
                matEndDate
                name="end"
                placeholder="To"
                [(ngModel)]="end"
                (dateChange)="refreshPreview()"
              />
            </mat-date-range-input>
            <mat-datepicker-toggle matIconSuffix [for]="picker" />
            <mat-date-range-picker #picker />
            <mat-hint>Pick the same day twice for a single day</mat-hint>
          </mat-form-field>
          @if (singleDay()) {
            <mat-checkbox class="half" name="half" [(ngModel)]="halfDay" (change)="refreshPreview()"
              >Half day</mat-checkbox
            >
          }
          <mat-form-field appearance="outline">
            <mat-label>Note for your manager (optional)</mat-label>
            <textarea
              matInput
              name="reason"
              rows="2"
              maxlength="500"
              [(ngModel)]="reason"
            ></textarea>
          </mat-form-field>
          @if (preview(); as p) {
            <div class="preview" role="status">
              This uses <strong>{{ days(p.days) }}</strong>
              @if (type === 'Annual') {
                of your annual leave
              }
              .
              @if (p.holidaysInRange.length) {
                <br /><small>Public holidays not counted: {{ p.holidaysInRange.join(', ') }}</small>
              }
            </div>
          }
          @if (type === 'Sick') {
            <app-notice class="mb-3"
              >Sick leave is recorded straight away and your manager is told. It doesn't use your
              annual leave.</app-notice
            >
          }
          @if (error()) {
            <app-notice tone="error" class="mb-3">{{ error() }}</app-notice>
          }
          <button mat-flat-button type="submit" [disabled]="busy() || !start">
            {{ type === 'Sick' ? 'Record sick leave' : 'Send request' }}
          </button>
        </form>
      </section>

      <section>
        <h2>Requests</h2>
        <div class="list">
          @for (r of requests(); track r.id) {
            <div class="req">
              <div class="what">
                <strong>{{ label(r.type) }} · {{ period(r) }}</strong>
                <small>
                  {{ days(r.days) }}
                  @if (r.decidedBy) {
                    · {{ r.status === 'Rejected' ? 'Declined' : 'Approved' }} by {{ r.decidedBy }}
                  }
                  @if (r.decisionNote && r.decidedBy) {
                    · “{{ r.decisionNote }}”
                  }
                </small>
              </div>
              <app-status [label]="r.status" [tone]="severity(r.status)" />
              @if (r.canCancel) {
                <button mat-stroked-button (click)="cancel(r)">Cancel</button>
              }
            </div>
          } @empty {
            <p>No requests yet.</p>
          }
        </div>
      </section>
    </div>
  `,
})
export class LeavePage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly toast = inject(ToastService);

  protected readonly types: { label: string; value: LeaveType }[] = [
    { label: 'Annual leave', value: 'Annual' },
    { label: 'Sick leave', value: 'Sick' },
    { label: 'Unpaid leave', value: 'Unpaid' },
  ];

  protected type: LeaveType = 'Annual';
  protected start: Date | null = null;
  protected end: Date | null = null;
  protected halfDay = false;
  protected reason = '';

  protected readonly balance = signal<LeaveBalance | null>(null);
  protected readonly requests = signal<LeaveRequest[]>([]);
  protected readonly preview = signal<LeavePreview | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  private readonly formVersion = signal(0);

  protected readonly singleDay = computed(() => {
    this.formVersion();
    return !!this.start && (!this.end || this.start.getTime() === this.end.getTime());
  });

  /** Sick leave can be recorded up to 14 days back; the rest starts today or later. */
  protected readonly minDate = computed(() => {
    this.formVersion();
    const d = new Date();
    d.setHours(0, 0, 0, 0);
    if (this.type === 'Sick') {
      d.setDate(d.getDate() - 14);
    }
    return d;
  });

  protected readonly label = leaveTypeLabel;
  protected readonly days = formatDays;
  protected readonly severity = leaveStatusSeverity;
  protected period(r: LeaveRequest): string {
    return formatPeriod(r.startDate, r.endDate, r.halfDay);
  }

  ngOnInit(): void {
    this.load();
  }

  private load(): void {
    this.api.balance().subscribe((b) => this.balance.set(b));
    this.api.myLeave().subscribe((r) => this.requests.set(r));
  }

  private dates(): { start: string; end: string } | null {
    if (!this.start) {
      return null;
    }
    return { start: toIsoDay(this.start), end: toIsoDay(this.end ?? this.start) };
  }

  protected refreshPreview(): void {
    this.formVersion.update((v) => v + 1);
    this.error.set(null);
    const d = this.dates();
    if (!d) {
      this.preview.set(null);
      return;
    }
    if (d.start !== d.end) {
      this.halfDay = false;
    }
    this.api.previewLeave(d.start, d.end, this.halfDay).subscribe({
      next: (p) => this.preview.set(p),
      error: () => this.preview.set(null),
    });
  }

  protected submit(): void {
    const d = this.dates();
    if (!d) {
      this.error.set('Pick the dates first.');
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    this.api
      .requestLeave({
        type: this.type,
        startDate: d.start,
        endDate: d.end,
        halfDay: this.halfDay,
        reason: this.reason.trim() || null,
      })
      .subscribe({
        next: (r) => {
          this.busy.set(false);
          this.toast.add({
            severity: 'success',
            summary: r.status === 'Approved' ? 'Sick leave recorded' : 'Request sent',
            detail:
              r.status === 'Approved'
                ? 'Get well soon. Your manager has been told.'
                : 'Your manager gets an email and can decide in ClearDesk.',
          });
          this.start = null;
          this.end = null;
          this.reason = '';
          this.halfDay = false;
          this.preview.set(null);
          this.formVersion.update((v) => v + 1);
          this.load();
        },
        error: (err) => {
          this.busy.set(false);
          this.error.set(problemMessage(err));
        },
      });
  }

  protected cancel(r: LeaveRequest): void {
    this.api.cancelLeave(r.id).subscribe({
      next: () => {
        this.toast.add({
          severity: 'info',
          summary: 'Cancelled',
          detail: `${leaveTypeLabel(r.type)} · ${this.period(r)}`,
        });
        this.load();
      },
      error: (err) =>
        this.toast.add({
          severity: 'error',
          summary: 'Couldn’t cancel',
          detail: problemMessage(err),
        }),
    });
  }
}
