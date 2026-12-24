import { buildGrid, kindOf, monthTitle, shiftMonth } from './calendar-grid';
import { TeamCalendar } from './models';

const cal: TeamCalendar = {
  month: '2026-12',
  from: '2026-12-01',
  to: '2026-12-31',
  departmentId: 'd1',
  department: 'Engineering',
  holidays: [{ date: '2026-12-25', name: 'Christmas Day' }],
  people: [
    {
      id: 'a',
      name: 'Mei Chen',
      jobTitle: 'QA',
      isMe: false,
      entries: [
        {
          startDate: '2026-12-24',
          endDate: '2026-12-28',
          halfDay: false,
          label: 'Annual leave',
          status: 'Approved',
        },
      ],
    },
    {
      id: 'b',
      name: 'Sam Okafor',
      jobTitle: 'Engineer',
      isMe: true,
      entries: [
        {
          startDate: '2026-12-30',
          endDate: '2026-12-30',
          halfDay: true,
          label: 'Away',
          status: 'Pending',
        },
      ],
    },
  ],
};

describe('buildGrid', () => {
  const { days, rows } = buildGrid(cal, '2026-12-10');

  it('has one column per day and marks weekends, holidays and today', () => {
    expect(days).toHaveLength(31);
    expect(days[4].weekend).toBe(true); // Sat 5 Dec
    expect(days[24].holiday).toBe('Christmas Day');
    expect(days[9].today).toBe(true);
  });

  it('fills only working days and counts approved days', () => {
    const mei = rows[0];
    const filled = mei.cells.map((c, i) => (c ? days[i].iso : null)).filter(Boolean);
    // 24 Dec, then 25 (holiday) and 26–27 (weekend) are free, then 28 Dec.
    expect(filled).toEqual(['2026-12-24', '2026-12-28']);
    expect(mei.daysAway).toBe(2);
    expect(mei.cells[23]?.kind).toBe('annual');
  });

  it('shows pending half days but does not count them', () => {
    const sam = rows[1];
    expect(sam.cells[29]).toEqual({ label: 'Away', pending: true, half: true, kind: 'away' });
    expect(sam.daysAway).toBe(0);
  });

  it('moves between months across the year end', () => {
    expect(shiftMonth('2026-12', 1)).toBe('2027-01');
    expect(shiftMonth('2027-01', -1)).toBe('2026-12');
    expect(monthTitle('2027-01')).toBe('January 2027');
    expect(kindOf('Sick leave')).toBe('sick');
  });
});
