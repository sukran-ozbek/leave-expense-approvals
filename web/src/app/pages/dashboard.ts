import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Button } from 'primeng/button';
import { UIChart } from 'primeng/chart';
import { DatePicker } from 'primeng/datepicker';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { TableLazyLoadEvent, TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { Subject, debounceTime } from 'rxjs';
import { ApiService, saveBlob } from '../core/api.service';
import { AuthService } from '../core/auth.service';
import {
  amountBarChart,
  approvalTimeChart,
  kpiTiles,
  leaveChart,
  monthName,
} from '../core/dashboard-charts';
import { formatHours, formatMoney, toIsoDay } from '../core/format';
import { DashboardData, Department, RequestRow, TableQuery } from '../core/models';

@Component({
  selector: 'app-dashboard',
  imports: [
    FormsModule,
    RouterLink,
    DatePipe,
    Button,
    UIChart,
    DatePicker,
    InputText,
    Select,
    TableModule,
    Tag,
  ],
  styleUrl: './dashboard.css',
  templateUrl: './dashboard.html',
})
export class DashboardPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);

  protected range: Date[] = defaultRange();
  protected departmentId: string | null = null;
  protected kind: string | null = null;
  protected status: string | null = null;
  protected search = '';

  protected readonly data = signal<DashboardData | null>(null);
  protected readonly departments = signal<Department[]>([]);
  protected readonly rows = signal<RequestRow[]>([]);
  protected readonly total = signal(0);
  protected readonly loadingTable = signal(false);
  protected readonly showData = signal<Record<string, boolean>>({});
  private lastLazy: TableLazyLoadEvent = { first: 0, rows: 10 };
  private readonly searchChanges = new Subject<string>();

  protected readonly canFilterDepartment = computed(() => this.auth.hasRole('Admin', 'Finance'));
  protected readonly tiles = computed(() => (this.data() ? kpiTiles(this.data()!) : []));
  protected readonly leave = computed(() =>
    this.data()?.includesLeave ? leaveChart(this.data()!) : null,
  );
  protected readonly approvalTime = computed(() =>
    this.data() ? approvalTimeChart(this.data()!) : null,
  );
  protected readonly byCategory = computed(() =>
    this.data()?.includesExpenses
      ? amountBarChart(this.data()!.spendByCategory, 'Spend', this.data()!.currency)
      : null,
  );
  protected readonly byDepartment = computed(() =>
    this.data()?.includesExpenses
      ? amountBarChart(this.data()!.spendByDepartment, 'Spend', this.data()!.currency)
      : null,
  );

  protected readonly kinds = computed(() => {
    const d = this.data();
    const list = [{ label: 'Leave and expenses', value: null as string | null }];
    if (!d || d.includesLeave) list.push({ label: 'Leave', value: 'leave' });
    if (!d || d.includesExpenses) list.push({ label: 'Expenses', value: 'expense' });
    return list;
  });
  protected readonly statuses = [
    { label: 'Any status', value: null },
    { label: 'Waiting', value: 'Pending,Submitted,AwaitingFinance' },
    { label: 'Approved', value: 'Approved' },
    { label: 'Paid', value: 'Reimbursed' },
    { label: 'Declined', value: 'Rejected' },
    { label: 'Cancelled', value: 'Cancelled' },
  ];

  protected readonly money = formatMoney;
  protected readonly hours = formatHours;
  protected readonly monthName = monthName;

  ngOnInit(): void {
    if (this.canFilterDepartment()) {
      this.api.departments().subscribe((d) => this.departments.set(d));
    }
    this.searchChanges.pipe(debounceTime(300)).subscribe(() => this.reloadTable());
    this.loadDashboard();
  }

  protected toggleData(key: string): void {
    this.showData.update((s) => ({ ...s, [key]: !s[key] }));
  }

  protected onRange(): void {
    if (this.range?.[0] && this.range?.[1]) {
      this.loadDashboard();
      this.reloadTable();
    }
  }

  protected onFilter(): void {
    this.loadDashboard();
    this.reloadTable();
  }

  protected onTableFilter(): void {
    this.reloadTable();
  }

  protected onSearch(value: string): void {
    this.searchChanges.next(value);
  }

  protected lazyLoad(event: TableLazyLoadEvent): void {
    this.lastLazy = event;
    this.loadingTable.set(true);
    this.api.requests(this.query(event)).subscribe({
      next: (page) => {
        this.rows.set(page.items);
        this.total.set(page.total);
        this.loadingTable.set(false);
      },
      error: () => this.loadingTable.set(false),
    });
  }

  protected exportCsv(): void {
    const q = this.query(this.lastLazy);
    this.api
      .requestsCsv(q)
      .subscribe((blob) => saveBlob(blob, `requests-${q.from}-to-${q.to}.csv`));
  }

  protected severity(status: string): 'success' | 'info' | 'warn' | 'danger' | 'secondary' {
    switch (status) {
      case 'Approved':
        return 'info';
      case 'Reimbursed':
        return 'success';
      case 'Rejected':
        return 'danger';
      case 'Cancelled':
        return 'secondary';
      default:
        return 'warn';
    }
  }

  protected statusLabel(status: string): string {
    return status === 'AwaitingFinance'
      ? 'With finance'
      : status === 'Submitted'
        ? 'With manager'
        : status === 'Reimbursed'
          ? 'Paid'
          : status === 'Rejected'
            ? 'Declined'
            : status;
  }

  private reloadTable(): void {
    this.lazyLoad({ ...this.lastLazy, first: 0 });
  }

  private loadDashboard(): void {
    const [from, to] = this.dates();
    this.api.dashboard(from, to, this.departmentId).subscribe((d) => this.data.set(d));
  }

  private dates(): [string, string] {
    const [a, b] = this.range;
    return [toIsoDay(a), toIsoDay(b ?? a)];
  }

  private query(e: TableLazyLoadEvent): TableQuery {
    const [from, to] = this.dates();
    const rows = e.rows ?? 10;
    const sortField = typeof e.sortField === 'string' ? e.sortField : null;
    return {
      from,
      to,
      departmentId: this.departmentId,
      kind: this.kind,
      status: this.status,
      search: this.search.trim() || null,
      sort: sortField === 'submittedAtUtc' ? null : sortField,
      desc: sortField ? e.sortOrder === -1 : true,
      page: Math.floor((e.first ?? 0) / rows) + 1,
      pageSize: rows,
    };
  }
}

/** The last six months, ending today. */
export function defaultRange(today = new Date()): Date[] {
  const from = new Date(today.getFullYear(), today.getMonth() - 5, 1);
  const to = new Date(today.getFullYear(), today.getMonth(), today.getDate());
  return [from, to];
}
