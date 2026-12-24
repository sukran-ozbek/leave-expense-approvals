import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { MessageService } from 'primeng/api';
import { providePrimeNG } from 'primeng/config';
import { CalendarPage } from './calendar';
import { DashboardPage } from './dashboard';
import { ExpenseFormPage } from './expense-form';
import { LeavePage } from './leave';

/** Renders each page against canned API answers, to catch template and wiring errors that a build can't. */
describe('pages render with API data', () => {
  let http: HttpTestingController;

  beforeEach(async () => {
    sessionStorage.setItem(
      'cleardesk.session',
      JSON.stringify({
        token: 't',
        expiresAtUtc: new Date(Date.now() + 60_000).toISOString(),
        user: {
          id: 'u1',
          email: 'priya@kestrel.example',
          fullName: 'Priya Nair',
          role: 'Admin',
          jobTitle: 'Head of People',
          department: 'People & Operations',
          managerName: null,
        },
      }),
    );
    await TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        providePrimeNG({ theme: 'none' }),
        MessageService,
      ],
    }).compileComponents();
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    http.verify();
    sessionStorage.clear();
  });

  it('leave page shows the balance and requests', async () => {
    const fixture = TestBed.createComponent(LeavePage);
    fixture.detectChanges();
    http
      .expectOne((r) => r.url === '/api/leave/balance')
      .flush({ year: 2026, entitlement: 25, approved: 12, pending: 5, available: 8 });
    http.expectOne('/api/leave/mine').flush([
      {
        id: 'a',
        type: 'Annual',
        startDate: '2027-01-14',
        endDate: '2027-01-20',
        halfDay: false,
        days: 5,
        reason: null,
        status: 'Pending',
        decidedBy: null,
        decisionNote: null,
        createdAtUtc: '',
        decidedAtUtc: null,
        canCancel: true,
        version: 0,
      },
    ]);
    await fixture.whenStable();
    fixture.detectChanges();
    const text = (fixture.nativeElement as HTMLElement).textContent!;
    expect(text).toContain('Left to request');
    expect(text).toContain('(5 pending)');
    expect(text).toContain('Annual leave · Thu 14 Jan – Wed 20 Jan');
  });

  it('expense form flags a missing receipt before sending', async () => {
    const fixture = TestBed.createComponent(ExpenseFormPage);
    fixture.detectChanges();
    http.expectOne('/api/expenses/policy').flush({
      currency: 'EUR',
      financeApprovalThreshold: 500,
      receiptRequiredAbove: 25,
      categoryLimits: { Meals: 60 },
      maxAgeDays: 90,
    });
    await fixture.whenStable();
    const page = fixture.componentInstance as unknown as {
      title: string;
      items: () => { amount: number | null; description: string }[];
      touch: () => void;
      submit: () => void;
    };
    page.title = 'Taxi';
    page.items()[0].amount = 40;
    page.items()[0].description = 'Taxi to airport';
    page.touch();
    page.submit();
    fixture.detectChanges();
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain(
      'Item 1: attach the receipt.',
    );
  });

  it('calendar page draws people and days', async () => {
    const fixture = TestBed.createComponent(CalendarPage);
    fixture.detectChanges();
    http.expectOne('/api/departments').flush([{ id: 'd1', name: 'Engineering', headcount: 13 }]);
    http
      .expectOne((r) => r.url === '/api/team/calendar')
      .flush({
        month: '2026-12',
        from: '2026-12-01',
        to: '2026-12-31',
        departmentId: 'd1',
        department: 'Engineering',
        holidays: [],
        people: [
          {
            id: 'p',
            name: 'Mei Chen',
            jobTitle: 'QA',
            isMe: false,
            entries: [
              {
                startDate: '2026-12-07',
                endDate: '2026-12-07',
                halfDay: false,
                label: 'Sick leave',
                status: 'Approved',
              },
            ],
          },
        ],
      });
    await fixture.whenStable();
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelectorAll('th.day')).toHaveLength(31);
    expect(el.querySelector('.chip.sick')?.getAttribute('aria-label')).toBe(
      'Mei Chen, 2026-12-07: Sick leave',
    );
  });

  it('dashboard shows tiles, data tables and the request table', async () => {
    const fixture = TestBed.createComponent(DashboardPage);
    fixture.detectChanges();
    http.expectOne('/api/departments').flush([]);
    http
      .expectOne((r) => r.url === '/api/dashboard')
      .flush({
        from: '2026-07-01',
        to: '2026-12-24',
        scope: 'Company',
        includesLeave: true,
        includesExpenses: true,
        currency: 'EUR',
        headcount: 41,
        kpis: {
          pendingApprovals: 2,
          oldestPendingHours: 80,
          averageApprovalHours: 16.3,
          medianApprovalHours: 7.7,
          approvalRate: 95,
          leaveDaysTaken: 274,
          sickAbsenceRate: 0.6,
          expenseSpend: 21814,
          expenseClaims: 102,
          averageClaim: 234.56,
          overPolicyRate: 17.6,
          awaitingPayment: 2272.61,
        },
        leaveByMonth: [{ month: '2026-12', annual: 44, sick: 11, unpaid: 1 }],
        spendByCategory: [{ name: 'Travel', amount: 9045.53 }],
        spendByDepartment: [{ name: 'Sales', amount: 11280.81 }],
        approvalTimeByMonth: [{ month: '2026-12', leaveHours: 22.5, expenseHours: 15.1 }],
      });
    await fixture.whenStable();
    fixture.detectChanges();
    const page = fixture.componentInstance as unknown as { toggleData: (k: string) => void };
    page.toggleData('cat');
    fixture.detectChanges();
    await fixture.whenStable();
    for (const req of http.match((r) => r.url === '/api/dashboard/requests')) {
      req.flush({
        items: [
          {
            kind: 'Expense',
            id: 'e',
            employee: 'Sofia Rossi',
            department: 'Sales',
            summary: 'Customer visits, Hamburg',
            period: '2026-12-12',
            days: null,
            amount: 1044.8,
            status: 'AwaitingFinance',
            submittedAtUtc: '2026-12-22T10:00:00Z',
            decidedAtUtc: null,
            approvalHours: null,
            overPolicy: true,
          },
        ],
        total: 1,
        pageNumber: 1,
        pageSize: 10,
      });
    }
    await fixture.whenStable();
    fixture.detectChanges();
    const text = (fixture.nativeElement as HTMLElement).textContent!;
    expect(text).toContain('Sick absence rate');
    expect(text).toContain('€21,814.00');
    expect(text).toContain('€9,045.53');
    expect(text).toContain('Sofia Rossi');
    expect(text).toContain('With finance');
  });
});
