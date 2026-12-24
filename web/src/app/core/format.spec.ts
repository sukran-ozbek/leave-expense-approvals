import { HttpErrorResponse } from '@angular/common/http';
import {
  expenseStatusLabel,
  formatDays,
  formatHours,
  formatMoney,
  formatPeriod,
  parseDay,
  problemMessage,
  toIsoDay,
} from './format';

describe('format', () => {
  it('parses API dates as local calendar days', () => {
    const d = parseDay('2027-01-04');
    expect(d.getFullYear()).toBe(2027);
    expect(d.getMonth()).toBe(0);
    expect(d.getDate()).toBe(4);
    expect(toIsoDay(d)).toBe('2027-01-04');
  });

  it('formats periods, half days and day counts', () => {
    expect(formatPeriod('2027-01-04', '2027-01-04', true)).toBe('Mon 4 Jan (half day)');
    expect(formatPeriod('2027-01-04', '2027-01-08')).toBe('Mon 4 Jan – Fri 8 Jan');
    expect(formatDays(1)).toBe('1 day');
    expect(formatDays(0.5)).toBe('0.5 days');
    expect(formatDays(5)).toBe('5 days');
  });

  it('formats waiting times for people, not machines', () => {
    expect(formatHours(0.2)).toBe('12 min');
    expect(formatHours(5.4)).toBe('5 h');
    expect(formatHours(24)).toBe('1 d');
    expect(formatHours(30)).toBe('1 d 6 h');
    expect(formatHours(null)).toBe('–');
  });

  it('formats money with the currency', () => {
    expect(formatMoney(1044.8, 'EUR')).toBe('€1,044.80');
    expect(formatMoney(null)).toBe('–');
  });

  it('names expense statuses by what happens next', () => {
    expect(expenseStatusLabel('Submitted')).toBe('With manager');
    expect(expenseStatusLabel('AwaitingFinance')).toBe('With finance');
    expect(expenseStatusLabel('Reimbursed')).toBe('Paid');
  });

  it('reads ProblemDetails from the API', () => {
    const conflict = new HttpErrorResponse({
      status: 409,
      error: { title: 'Someone else changed this request a moment ago.' },
    });
    expect(problemMessage(conflict)).toBe('Someone else changed this request a moment ago.');

    const validation = new HttpErrorResponse({
      status: 400,
      error: {
        title: 'Please check the highlighted fields.',
        errors: { Note: ['Please add a short reason.'] },
      },
    });
    expect(problemMessage(validation)).toBe('Please add a short reason.');

    expect(problemMessage(new HttpErrorResponse({ status: 0 }))).toContain('can’t be reached');
    expect(problemMessage(new Error('x'))).toContain('Something went wrong');
  });
});
