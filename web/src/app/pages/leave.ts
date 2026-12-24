import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MessageService } from 'primeng/api';
import { Button } from 'primeng/button';
import { Card } from 'primeng/card';
import { Checkbox } from 'primeng/checkbox';
import { DatePicker } from 'primeng/datepicker';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { Tag } from 'primeng/tag';
import { Textarea } from 'primeng/textarea';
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

@Component({
  selector: 'app-leave',
  imports: [FormsModule, Button, Card, Checkbox, DatePicker, Message, Select, Tag, Textarea],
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
      border: 1px solid var(--p-content-border-color);
      border-radius: 0.75rem;
      padding: 0.9rem 1rem;
    }
    .stat span {
      display: block;
      font-size: 0.8rem;
      color: var(--p-text-muted-color);
    }
    .stat strong {
      font-size: 1.6rem;
    }
    form {
      display: flex;
      flex-direction: column;
      gap: 0.9rem;
    }
    label {
      font-weight: 600;
      font-size: 0.9rem;
      display: block;
      margin-bottom: 0.3rem;
    }
    .row {
      display: flex;
      align-items: center;
      gap: 0.5rem;
    }
    .preview {
      background: var(--p-primary-50);
      border-radius: 0.5rem;
      padding: 0.6rem 0.8rem;
      font-size: 0.9rem;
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
      border: 1px solid var(--p-content-border-color);
      border-radius: 0.75rem;
      padding: 0.8rem 1rem;
    }
    .req .what {
      flex: 1;
      min-width: 0;
    }
    .req small {
      display: block;
      color: var(--p-text-muted-color);
      margin-top: 0.15rem;
    }
    h1 {
      margin: 0 0 1rem;
      font-size: 1.5rem;
    }
    h2 {
      font-size: 1.05rem;
      margin: 0 0 0.75rem;
    }
    @media (max-width: 900px) {
      .grid {
        grid-template-columns: 1fr;
      }
      .stats {
        grid-template-columns: 1fr 1fr 1fr;
      }
    }
  `,
  template: `
    <h1>My leave</h1>
    @if (balance(); as b) {
      <div class="stats" aria-label="Annual leave {{ b.year }}">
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
      <p-card>
        <h2>Request time off</h2>
        <form (ngSubmit)="submit()">
          <div>
            <label for="type">Type</label>
            <p-select
              inputId="type"
              name="type"
              [options]="types"
              optionLabel="label"
              optionValue="value"
              [(ngModel)]="type"
              (onChange)="refreshPreview()"
              class="w-full"
            />
          </div>
          <div>
            <label for="dates">Dates</label>
            <p-datepicker
              inputId="dates"
              name="dates"
              selectionMode="range"
              [(ngModel)]="range"
              (onSelect)="refreshPreview()"
              [minDate]="minDate()"
              [showIcon]="true"
              dateFormat="d M yy"
              [firstDayOfWeek]="1"
              [readonlyInput]="true"
              class="w-full"
              placeholder="Pick the first and last day"
            />
          </div>
          @if (singleDay()) {
            <div class="row">
              <p-checkbox
                inputId="half"
                name="half"
                [binary]="true"
                [(ngModel)]="halfDay"
                (onChange)="refreshPreview()"
              />
              <label for="half" style="margin: 0; font-weight: 400">Half day</label>
            </div>
          }
          <div>
            <label for="reason">Note for your manager <small>(optional)</small></label>
            <textarea
              pTextarea
              id="reason"
              name="reason"
              rows="2"
              maxlength="500"
              [(ngModel)]="reason"
              class="w-full"
            ></textarea>
          </div>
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
            <p-message severity="info" size="small"
              >Sick leave is recorded straight away and your manager is told. It doesn't use your
              annual leave.</p-message
            >
          }
          @if (error()) {
            <p-message severity="error">{{ error()! }}</p-message>
          }
          <p-button
            type="submit"
            [label]="type === 'Sick' ? 'Record sick leave' : 'Send request'"
            [loading]="busy()"
            [disabled]="!range?.[1] && !range?.[0]"
          />
        </form>
      </p-card>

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
              <p-tag [value]="r.status" [severity]="severity(r.status)" />
              @if (r.canCancel) {
                <p-button
                  label="Cancel"
                  size="small"
                  severity="secondary"
                  [outlined]="true"
                  (onClick)="cancel(r)"
                />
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
  private readonly toast = inject(MessageService);

  protected readonly types: { label: string; value: LeaveType }[] = [
    { label: 'Annual leave', value: 'Annual' },
    { label: 'Sick leave', value: 'Sick' },
    { label: 'Unpaid leave', value: 'Unpaid' },
  ];

  protected type: LeaveType = 'Annual';
  protected range: (Date | null)[] | null = null;
  protected halfDay = false;
  protected reason = '';

  protected readonly balance = signal<LeaveBalance | null>(null);
  protected readonly requests = signal<LeaveRequest[]>([]);
  protected readonly preview = signal<LeavePreview | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  private readonly rangeVersion = signal(0);

  protected readonly singleDay = computed(() => {
    this.rangeVersion();
    const [a, b] = this.range ?? [];
    return !!a && (!b || a.getTime() === b.getTime());
  });

  /** Sick leave can be recorded up to 14 days back; the rest starts today or later. */
  protected readonly minDate = computed(() => {
    this.rangeVersion();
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
    const [a, b] = this.range ?? [];
    if (!a) {
      return null;
    }
    return { start: toIsoDay(a), end: toIsoDay(b ?? a) };
  }

  protected refreshPreview(): void {
    this.rangeVersion.update((v) => v + 1);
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
          this.range = null;
          this.reason = '';
          this.halfDay = false;
          this.preview.set(null);
          this.rangeVersion.update((v) => v + 1);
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
