import { DatePipe } from '@angular/common';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButton } from '@angular/material/button';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormField, MatLabel, MatPrefix, MatSuffix } from '@angular/material/form-field';
import { MatIcon } from '@angular/material/icon';
import { MatInput } from '@angular/material/input';
import { MatPaginator, PageEvent } from '@angular/material/paginator';
import { MatProgressBar } from '@angular/material/progress-bar';
import { MatOption, MatSelect } from '@angular/material/select';
import { MatSort, MatSortHeader, Sort } from '@angular/material/sort';
import { MatTableModule } from '@angular/material/table';
import { RouterLink } from '@angular/router';
import { debounceTime, Subject } from 'rxjs';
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
import { ChartComponent } from '../ui/chart';
import { StatusChip, Tone } from '../ui/status-chip';

export const COLUMNS = [
  'employee',
  'request',
  'period',
  'amount',
  'status',
  'submittedAtUtc',
  'approvalHours',
];

@Component({
  selector: 'app-dashboard',
  imports: [
    FormsModule,
    RouterLink,
    DatePipe,
    MatButton,
    MatDatepickerModule,
    MatFormField,
    MatLabel,
    MatPrefix,
    MatSuffix,
    MatIcon,
    MatInput,
    MatPaginator,
    MatProgressBar,
    MatSelect,
    MatOption,
    MatSort,
    MatSortHeader,
    MatTableModule,
    ChartComponent,
    StatusChip,
  ],
  styleUrl: './dashboard.css',
  templateUrl: './dashboard.html',
})
export class DashboardPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);

  protected from: Date | null = defaultRange()[0];
  protected to: Date | null = defaultRange()[1];
  protected departmentId: string | null = null;
  protected kind: string | null = null;
  protected status: string | null = null;
  protected search = '';

  protected readonly columns = COLUMNS;
  protected readonly data = signal<DashboardData | null>(null);
  protected readonly departments = signal<Department[]>([]);
  protected readonly rows = signal<RequestRow[]>([]);
  protected readonly total = signal(0);
  protected readonly pageIndex = signal(0);
  protected readonly pageSize = signal(10);
  protected readonly loadingTable = signal(false);
  protected readonly showData = signal<Record<string, boolean>>({});
  private sort: Sort = { active: 'submittedAtUtc', direction: 'desc' };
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
    this.loadTable();
  }

  protected toggleData(key: string): void {
    this.showData.update((s) => ({ ...s, [key]: !s[key] }));
  }

  /** The range picker fires once per end; reload only when both ends are set. */
  protected onRange(): void {
    if (this.from && this.to) {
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

  protected onSort(s: Sort): void {
    this.sort = s;
    this.reloadTable();
  }

  protected onPage(e: PageEvent): void {
    this.pageIndex.set(e.pageIndex);
    this.pageSize.set(e.pageSize);
    this.loadTable();
  }

  protected exportCsv(): void {
    const q = this.query();
    this.api
      .requestsCsv(q)
      .subscribe((blob) => saveBlob(blob, `requests-${q.from}-to-${q.to}.csv`));
  }

  protected tone(status: string): Tone {
    switch (status) {
      case 'Approved':
        return 'info';
      case 'Reimbursed':
        return 'success';
      case 'Rejected':
        return 'danger';
      case 'Cancelled':
        return 'neutral';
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
    this.pageIndex.set(0);
    this.loadTable();
  }

  private loadTable(): void {
    this.loadingTable.set(true);
    this.api.requests(this.query()).subscribe({
      next: (page) => {
        this.rows.set(page.items);
        this.total.set(page.total);
        this.loadingTable.set(false);
      },
      error: () => this.loadingTable.set(false),
    });
  }

  private loadDashboard(): void {
    const [from, to] = this.dates();
    this.api.dashboard(from, to, this.departmentId).subscribe((d) => this.data.set(d));
  }

  private dates(): [string, string] {
    const [defFrom, defTo] = defaultRange();
    const a = this.from ?? defFrom;
    return [toIsoDay(a), toIsoDay(this.to ?? a ?? defTo)];
  }

  query(): TableQuery {
    const [from, to] = this.dates();
    const field = this.sort.direction ? this.sort.active : null;
    return {
      from,
      to,
      departmentId: this.departmentId,
      kind: this.kind,
      status: this.status,
      search: this.search.trim() || null,
      sort: !field || field === 'submittedAtUtc' ? null : field,
      desc: field ? this.sort.direction === 'desc' : true,
      page: this.pageIndex() + 1,
      pageSize: this.pageSize(),
    };
  }
}

/** The last six months, ending today. */
export function defaultRange(today = new Date()): [Date, Date] {
  const from = new Date(today.getFullYear(), today.getMonth() - 5, 1);
  const to = new Date(today.getFullYear(), today.getMonth(), today.getDate());
  return [from, to];
}
