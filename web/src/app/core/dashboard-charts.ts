import { DashboardData, Kpis } from './models';
import { formatHours, formatMoney } from './format';

/**
 * Categorical slots in a fixed order, so a series keeps its colour when a filter removes others.
 * The order is checked for colour-blind separation (blue, orange, aqua as the first three).
 */
export const SERIES = { blue: '#257de0', orange: '#f47230', aqua: '#00b894' } as const;
const TEXT = '#475569';
const GRID = '#e2e8f0';

export interface KpiTile {
  label: string;
  value: string;
  hint?: string;
}

const monthName = (m: string) => {
  const [y, mo] = m.split('-').map(Number);
  return new Date(y, mo - 1, 1).toLocaleDateString('en-GB', { month: 'short', year: '2-digit' });
};

export function kpiTiles(d: DashboardData): KpiTile[] {
  const k: Kpis = d.kpis;
  const pct = (v: number | null) =>
    v === null ? '–' : `${v.toLocaleString('en-GB', { maximumFractionDigits: 1 })}%`;
  const tiles: KpiTile[] = [
    {
      label: 'Waiting for you',
      value: String(k.pendingApprovals),
      hint:
        k.oldestPendingHours !== null
          ? `oldest ${formatHours(k.oldestPendingHours)}`
          : 'nothing waiting',
    },
    {
      label: 'Average approval time',
      value: formatHours(k.averageApprovalHours),
      hint:
        k.medianApprovalHours !== null ? `median ${formatHours(k.medianApprovalHours)}` : undefined,
    },
  ];
  if (d.includesLeave) {
    tiles.push({
      label: 'Leave days taken',
      value: (k.leaveDaysTaken ?? 0).toLocaleString('en-GB'),
      hint: `${d.headcount} people`,
    });
    tiles.push({
      label: 'Sick absence rate',
      value: pct(k.sickAbsenceRate),
      hint: 'of working days',
    });
  }
  if (d.includesExpenses) {
    tiles.push({
      label: 'Approved spend',
      value: formatMoney(k.expenseSpend, d.currency),
      hint:
        k.averageClaim !== null
          ? `avg claim ${formatMoney(k.averageClaim, d.currency)}`
          : undefined,
    });
    tiles.push({
      label: 'Claims over policy',
      value: pct(k.overPolicyRate),
      hint: `${k.expenseClaims ?? 0} claims`,
    });
    tiles.push({
      label: 'Approved, not yet paid',
      value: formatMoney(k.awaitingPayment, d.currency),
    });
  }
  return tiles;
}

const baseOptions = {
  maintainAspectRatio: false,
  interaction: { mode: 'index' as const, intersect: false },
  plugins: {
    legend: {
      position: 'bottom' as const,
      labels: { color: TEXT, usePointStyle: true, boxWidth: 8 },
    },
    tooltip: { padding: 10 },
  },
};

export function leaveChart(d: DashboardData) {
  const bar = {
    borderRadius: 4,
    borderSkipped: 'start' as const,
    borderWidth: 2,
    borderColor: '#ffffff',
    maxBarThickness: 36,
  };
  return {
    data: {
      labels: d.leaveByMonth.map((m) => monthName(m.month)),
      datasets: [
        {
          label: 'Annual',
          data: d.leaveByMonth.map((m) => m.annual),
          backgroundColor: SERIES.blue,
          ...bar,
        },
        {
          label: 'Sick',
          data: d.leaveByMonth.map((m) => m.sick),
          backgroundColor: SERIES.orange,
          ...bar,
        },
        {
          label: 'Unpaid',
          data: d.leaveByMonth.map((m) => m.unpaid),
          backgroundColor: SERIES.aqua,
          ...bar,
        },
      ],
    },
    options: {
      ...baseOptions,
      scales: {
        x: { stacked: true, grid: { display: false }, ticks: { color: TEXT } },
        y: {
          stacked: true,
          beginAtZero: true,
          grid: { color: GRID },
          ticks: { color: TEXT },
          title: { display: true, text: 'Days', color: TEXT },
        },
      },
    },
  };
}

export function approvalTimeChart(d: DashboardData) {
  const datasets = [];
  if (d.includesLeave) {
    datasets.push({
      label: 'Leave',
      data: d.approvalTimeByMonth.map((m) => m.leaveHours),
      borderColor: SERIES.blue,
      backgroundColor: SERIES.blue,
      borderWidth: 2,
      pointRadius: 4,
      pointHoverRadius: 6,
      spanGaps: true,
      tension: 0.25,
    });
  }
  if (d.includesExpenses) {
    datasets.push({
      label: 'Expenses',
      data: d.approvalTimeByMonth.map((m) => m.expenseHours),
      borderColor: SERIES.orange,
      backgroundColor: SERIES.orange,
      borderWidth: 2,
      pointRadius: 4,
      pointHoverRadius: 6,
      spanGaps: true,
      tension: 0.25,
    });
  }
  return {
    data: { labels: d.approvalTimeByMonth.map((m) => monthName(m.month)), datasets },
    options: {
      ...baseOptions,
      plugins: {
        ...baseOptions.plugins,
        legend: { ...baseOptions.plugins.legend, display: datasets.length > 1 },
      },
      scales: {
        x: { grid: { display: false }, ticks: { color: TEXT } },
        y: {
          beginAtZero: true,
          grid: { color: GRID },
          ticks: { color: TEXT },
          title: { display: true, text: 'Hours to decide', color: TEXT },
        },
      },
    },
  };
}

/** One series, so one colour and no legend; horizontal so long category names stay readable. */
export function amountBarChart(
  items: { name: string; amount: number }[],
  label: string,
  currency: string,
) {
  return {
    data: {
      labels: items.map((i) => i.name),
      datasets: [
        {
          label,
          data: items.map((i) => i.amount),
          backgroundColor: SERIES.blue,
          borderRadius: 4,
          borderSkipped: 'start' as const,
          maxBarThickness: 22,
        },
      ],
    },
    options: {
      ...baseOptions,
      indexAxis: 'y' as const,
      interaction: { mode: 'nearest' as const, intersect: false, axis: 'y' as const },
      plugins: {
        legend: { display: false },
        tooltip: {
          callbacks: {
            label: (ctx: { parsed: { x: number | null } }) =>
              ` ${formatMoney(ctx.parsed.x, currency)}`,
          },
        },
      },
      scales: {
        x: { beginAtZero: true, grid: { color: GRID }, ticks: { color: TEXT } },
        y: { grid: { display: false }, ticks: { color: TEXT } },
      },
    },
  };
}

export { monthName };
