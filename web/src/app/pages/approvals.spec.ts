import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { MessageService } from 'primeng/api';
import { providePrimeNG } from 'primeng/config';
import { ApprovalQueue } from '../core/models';
import { ApprovalsPage } from './approvals';

const queue = (over: Partial<ApprovalQueue> = {}): ApprovalQueue => ({
  leave: [
    {
      id: 'l1',
      employeeName: 'Aylin Demir',
      department: 'Engineering',
      type: 'Annual',
      startDate: '2027-01-04',
      endDate: '2027-01-05',
      halfDay: false,
      days: 2,
      reason: null,
      createdAtUtc: '2026-12-22T19:00:00Z',
      waitingHours: 30,
      annualDaysLeftAfter: 23,
      alsoAway: ['Jonas Becker'],
      escalated: false,
      version: 0,
    },
  ],
  expenses: [
    {
      id: 'e1',
      employeeName: 'Sam Okafor',
      department: 'Engineering',
      title: 'Client workshop, Munich',
      total: 451.9,
      currency: 'EUR',
      status: 'Submitted',
      step: 'Manager',
      needsFinanceApproval: false,
      hasPolicyWarnings: true,
      itemCount: 3,
      submittedAtUtc: '2026-12-23T05:00:00Z',
      waitingHours: 20,
      escalated: false,
      version: 0,
    },
  ],
  toReimburse: [],
  count: 2,
  ...over,
});

describe('ApprovalsPage', () => {
  let http: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [ApprovalsPage],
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

  afterEach(() => http.verify());

  async function render(q = queue()) {
    const fixture = TestBed.createComponent(ApprovalsPage);
    fixture.detectChanges();
    http.expectOne('/api/approvals').flush(q);
    await fixture.whenStable();
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement };
  }

  it('shows the leave card with balance and who else is away', async () => {
    const { el } = await render();
    const card = el.querySelector('article')!;
    expect(card.textContent).toContain('Aylin Demir · Annual leave');
    expect(card.textContent).toContain('23 days left after this');
    expect(card.textContent).toContain('Also away: Jonas Becker');
    expect(card.textContent).toContain('1 d 6 h');
  });

  it('approves with the version it was shown, then reloads', async () => {
    const { fixture, el } = await render();
    const approve = Array.from(el.querySelectorAll('article button')).find((b) =>
      b.textContent?.includes('Approve'),
    ) as HTMLButtonElement;
    approve.click();
    const req = http.expectOne('/api/approvals/leave/l1');
    expect(req.request.body).toEqual({ decision: 'Approve', version: 0, note: null });
    req.flush({ id: 'l1', status: 'Approved', version: 1 });
    http.expectOne('/api/approvals').flush(queue({ leave: [] }));
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.textContent).toContain('No leave requests waiting');
  });

  it('declining asks for a reason first', async () => {
    const { fixture, el } = await render();
    const decline = Array.from(el.querySelectorAll('article button')).find((b) =>
      b.textContent?.includes('Decline'),
    ) as HTMLButtonElement;
    decline.click();
    fixture.detectChanges();
    await fixture.whenStable();
    const page = fixture.componentInstance as unknown as {
      pending: () => unknown;
      note: string;
      confirmDecline: () => void;
    };
    expect(page.pending()).toMatchObject({ kind: 'leave', id: 'l1', decision: 'Reject' });
    page.note = 'Release week, could you move it?';
    page.confirmDecline();
    const req = http.expectOne('/api/approvals/leave/l1');
    expect(req.request.body).toEqual({
      decision: 'Reject',
      version: 0,
      note: 'Release week, could you move it?',
    });
    req.flush({});
    http.expectOne('/api/approvals').flush(queue());
  });

  it('starts on the expenses tab when there is no leave to decide', async () => {
    const { fixture } = await render(queue({ leave: [] }));
    expect((fixture.componentInstance as unknown as { tab: () => string }).tab()).toBe('expenses');
  });
});
