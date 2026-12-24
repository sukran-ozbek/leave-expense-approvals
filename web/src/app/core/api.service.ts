import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import {
  ApprovalQueue,
  CreateExpenseItem,
  CreateLeave,
  DashboardData,
  Decision,
  Department,
  EmailMessage,
  ExpenseClaim,
  ExpensePolicy,
  ExpenseSummary,
  LeaveBalance,
  LeavePreview,
  LeaveRequest,
  PagedResult,
  Receipt,
  RequestRow,
  TableQuery,
  TeamCalendar,
} from './models';

function params(values: object): HttpParams {
  let p = new HttpParams();
  for (const [key, value] of Object.entries(values)) {
    if (value !== null && value !== undefined && value !== '') {
      p = p.set(key, String(value));
    }
  }
  return p;
}

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);

  // Leave
  balance(year?: number): Observable<LeaveBalance> {
    return this.http.get<LeaveBalance>('/api/leave/balance', { params: params({ year }) });
  }
  previewLeave(start: string, end: string, halfDay: boolean): Observable<LeavePreview> {
    return this.http.get<LeavePreview>('/api/leave/preview', {
      params: params({ start, end, halfDay }),
    });
  }
  myLeave(): Observable<LeaveRequest[]> {
    return this.http.get<LeaveRequest[]>('/api/leave/mine');
  }
  requestLeave(body: CreateLeave): Observable<LeaveRequest> {
    return this.http.post<LeaveRequest>('/api/leave', body);
  }
  cancelLeave(id: string): Observable<LeaveRequest> {
    return this.http.post<LeaveRequest>(`/api/leave/${id}/cancel`, {});
  }

  // Expenses
  policy(): Observable<ExpensePolicy> {
    return this.http.get<ExpensePolicy>('/api/expenses/policy');
  }
  myExpenses(): Observable<ExpenseSummary[]> {
    return this.http.get<ExpenseSummary[]>('/api/expenses/mine');
  }
  expense(id: string): Observable<ExpenseClaim> {
    return this.http.get<ExpenseClaim>(`/api/expenses/${id}`);
  }
  submitExpense(title: string, items: CreateExpenseItem[]): Observable<ExpenseClaim> {
    return this.http.post<ExpenseClaim>('/api/expenses', { title, items });
  }
  cancelExpense(id: string): Observable<ExpenseClaim> {
    return this.http.post<ExpenseClaim>(`/api/expenses/${id}/cancel`, {});
  }
  reimburse(id: string, version: number): Observable<ExpenseClaim> {
    return this.http.post<ExpenseClaim>(`/api/expenses/${id}/reimburse`, { version });
  }
  uploadReceipt(file: File): Observable<Receipt> {
    const form = new FormData();
    form.append('file', file, file.name);
    return this.http.post<Receipt>('/api/receipts', form);
  }
  /** Receipts need the bearer token, so they're fetched as a blob instead of opened by a plain link. */
  receipt(id: string): Observable<Blob> {
    return this.http.get(`/api/receipts/${id}`, { responseType: 'blob' });
  }

  // Approvals
  approvals(): Observable<ApprovalQueue> {
    return this.http.get<ApprovalQueue>('/api/approvals');
  }
  decideLeave(id: string, decision: Decision, version: number, note?: string): Observable<unknown> {
    return this.http.post(`/api/approvals/leave/${id}`, { decision, version, note: note || null });
  }
  decideExpense(
    id: string,
    decision: Decision,
    version: number,
    note?: string,
  ): Observable<unknown> {
    return this.http.post(`/api/approvals/expenses/${id}`, {
      decision,
      version,
      note: note || null,
    });
  }

  // Team
  departments(): Observable<Department[]> {
    return this.http.get<Department[]>('/api/departments');
  }
  calendar(month: string, departmentId?: string | null): Observable<TeamCalendar> {
    return this.http.get<TeamCalendar>('/api/team/calendar', {
      params: params({ month, departmentId }),
    });
  }

  // Dashboard
  dashboard(from: string, to: string, departmentId?: string | null): Observable<DashboardData> {
    return this.http.get<DashboardData>('/api/dashboard', {
      params: params({ from, to, departmentId }),
    });
  }
  requests(q: TableQuery): Observable<PagedResult<RequestRow>> {
    return this.http.get<PagedResult<RequestRow>>('/api/dashboard/requests', { params: params(q) });
  }
  requestsCsv(q: TableQuery): Observable<Blob> {
    return this.http.get('/api/dashboard/requests.csv', {
      params: params(q),
      responseType: 'blob',
    });
  }

  // Admin
  emails(): Observable<EmailMessage[]> {
    return this.http.get<EmailMessage[]>('/api/admin/emails', { params: params({ take: 100 }) });
  }
}

/** Saves a blob as a file in the browser. */
export function saveBlob(blob: Blob, fileName: string): void {
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = fileName;
  a.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

/** Opens a blob (a receipt) in a new tab. */
export function openBlob(blob: Blob): void {
  const url = URL.createObjectURL(blob);
  window.open(url, '_blank', 'noopener');
  setTimeout(() => URL.revokeObjectURL(url), 60_000);
}
