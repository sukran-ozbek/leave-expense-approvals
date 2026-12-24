import { HttpErrorResponse } from '@angular/common/http';
import { ExpenseStatus, LeaveStatus, LeaveType } from './models';

type Severity = 'success' | 'info' | 'warn' | 'danger' | 'secondary' | 'contrast';

/** Dates from the API are ISO strings (yyyy-MM-dd); parse them as local calendar days, not UTC instants. */
export function parseDay(iso: string): Date {
  const [y, m, d] = iso.split('-').map(Number);
  return new Date(y, m - 1, d);
}

export function toIsoDay(d: Date): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
}

const dayFormat = new Intl.DateTimeFormat('en-GB', {
  weekday: 'short',
  day: 'numeric',
  month: 'short',
});
const dayYearFormat = new Intl.DateTimeFormat('en-GB', {
  day: 'numeric',
  month: 'short',
  year: 'numeric',
});

export function formatDay(iso: string): string {
  return dayFormat.format(parseDay(iso));
}

export function formatDayYear(iso: string): string {
  return dayYearFormat.format(parseDay(iso));
}

export function formatPeriod(start: string, end: string, halfDay = false): string {
  if (start === end) {
    return halfDay ? `${formatDay(start)} (half day)` : formatDay(start);
  }
  return `${formatDay(start)} – ${formatDay(end)}`;
}

export function formatDays(days: number): string {
  const n = Number.isInteger(days) ? String(days) : days.toFixed(1);
  return days === 1 ? '1 day' : `${n} days`;
}

export function formatMoney(amount: number | null | undefined, currency = 'EUR'): string {
  if (amount === null || amount === undefined) {
    return '–';
  }
  return new Intl.NumberFormat('en-GB', {
    style: 'currency',
    currency,
    maximumFractionDigits: 2,
  }).format(amount);
}

/** "3 h", "2 d 4 h": waiting times on approval cards. */
export function formatHours(hours: number | null | undefined): string {
  if (hours === null || hours === undefined) {
    return '–';
  }
  if (hours < 1) {
    return `${Math.max(1, Math.round(hours * 60))} min`;
  }
  if (hours < 24) {
    return `${Math.round(hours)} h`;
  }
  const d = Math.floor(hours / 24);
  const h = Math.round(hours - d * 24);
  return h === 0 ? `${d} d` : `${d} d ${h} h`;
}

export function leaveTypeLabel(t: LeaveType): string {
  return t === 'Annual' ? 'Annual leave' : t === 'Sick' ? 'Sick leave' : 'Unpaid leave';
}

export function leaveStatusSeverity(s: LeaveStatus): Severity {
  return s === 'Approved'
    ? 'success'
    : s === 'Pending'
      ? 'warn'
      : s === 'Rejected'
        ? 'danger'
        : 'secondary';
}

export function expenseStatusLabel(s: ExpenseStatus): string {
  switch (s) {
    case 'Submitted':
      return 'With manager';
    case 'AwaitingFinance':
      return 'With finance';
    case 'Approved':
      return 'Approved, to be paid';
    case 'Reimbursed':
      return 'Paid';
    case 'Rejected':
      return 'Declined';
    default:
      return 'Withdrawn';
  }
}

export function expenseStatusSeverity(s: ExpenseStatus): Severity {
  switch (s) {
    case 'Submitted':
    case 'AwaitingFinance':
      return 'warn';
    case 'Approved':
      return 'info';
    case 'Reimbursed':
      return 'success';
    case 'Rejected':
      return 'danger';
    default:
      return 'secondary';
  }
}

/** The API sends ProblemDetails; show its title, the first field error, or a plain fallback. */
export function problemMessage(err: unknown): string {
  if (err instanceof HttpErrorResponse) {
    if (err.status === 0) {
      return 'The server can’t be reached. Check your connection and try again.';
    }
    if (err.status === 403) {
      return err.error?.title ?? 'You don’t have access to this.';
    }
    const body = err.error;
    if (body && typeof body === 'object') {
      const errors = body.errors as Record<string, string[]> | undefined;
      const first = errors ? Object.values(errors).flat()[0] : undefined;
      return first ?? body.title ?? 'Something went wrong.';
    }
  }
  return 'Something went wrong. Please try again.';
}
