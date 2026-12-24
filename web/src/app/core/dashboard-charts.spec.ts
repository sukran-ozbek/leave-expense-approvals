import {
  amountBarChart,
  approvalTimeChart,
  kpiTiles,
  leaveChart,
  SERIES,
} from './dashboard-charts';
import { DashboardData } from './models';

const data = (over: Partial<DashboardData> = {}): DashboardData => ({
  from: '2026-10-01',
  to: '2026-11-30',
  scope: 'Your team',
  includesLeave: true,
  includesExpenses: true,
  currency: 'EUR',
  headcount: 12,
  kpis: {
    pendingApprovals: 5,
    oldestPendingHours: 30,
    averageApprovalHours: 15.2,
    medianApprovalHours: 7.4,
    approvalRate: 93,
    leaveDaysTaken: 66,
    sickAbsenceRate: 1,
    expenseSpend: 2569.31,
    expenseClaims: 21,
    averageClaim: 142.74,
    overPolicyRate: 23.8,
    awaitingPayment: 207.61,
  },
  leaveByMonth: [
    { month: '2026-10', annual: 10, sick: 2, unpaid: 0 },
    { month: '2026-11', annual: 8, sick: 1, unpaid: 1 },
  ],
  spendByCategory: [{ name: 'Travel', amount: 900 }],
  spendByDepartment: [{ name: 'Engineering', amount: 900 }],
  approvalTimeByMonth: [
    { month: '2026-10', leaveHours: 12, expenseHours: null },
    { month: '2026-11', leaveHours: 14, expenseHours: 20 },
  ],
  ...over,
});

describe('dashboard charts', () => {
  it('builds tiles for both leave and expenses', () => {
    const tiles = kpiTiles(data());
    expect(tiles.map((t) => t.label)).toEqual([
      'Waiting for you',
      'Average approval time',
      'Leave days taken',
      'Sick absence rate',
      'Approved spend',
      'Claims over policy',
      'Approved, not yet paid',
    ]);
    expect(tiles[1].value).toBe('15 h');
    expect(tiles[4].value).toBe('€2,569.31');
  });

  it('hides leave tiles for finance', () => {
    const labels = kpiTiles(data({ includesLeave: false })).map((t) => t.label);
    expect(labels).not.toContain('Sick absence rate');
    expect(labels).toContain('Approved spend');
  });

  it('keeps leave types on fixed colours', () => {
    const c = leaveChart(data());
    expect(c.data.datasets.map((d) => [d.label, d.backgroundColor])).toEqual([
      ['Annual', SERIES.blue],
      ['Sick', SERIES.orange],
      ['Unpaid', SERIES.aqua],
    ]);
    expect(c.data.datasets[0].data).toEqual([10, 8]);
  });

  it('draws one line per included kind and hides the legend for one', () => {
    expect(approvalTimeChart(data()).data.datasets).toHaveLength(2);
    const financeOnly = approvalTimeChart(data({ includesLeave: false }));
    expect(financeOnly.data.datasets).toHaveLength(1);
    expect(financeOnly.data.datasets[0].borderColor).toBe(SERIES.orange);
    expect(financeOnly.options.plugins.legend.display).toBe(false);
  });

  it('uses a single colour and money tooltips for spend bars', () => {
    const c = amountBarChart([{ name: 'Travel', amount: 900 }], 'Spend', 'EUR');
    expect(c.options.indexAxis).toBe('y');
    expect(c.options.plugins.tooltip.callbacks.label({ parsed: { x: 900 } })).toBe(' €900.00');
  });
});
