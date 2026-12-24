import { parseDay, toIsoDay } from './format';
import { CalendarEntry, TeamCalendar } from './models';

export interface GridDay {
  iso: string;
  day: number;
  weekday: string;
  weekend: boolean;
  holiday: string | null;
  today: boolean;
}

export interface GridCell {
  label: string;
  pending: boolean;
  half: boolean;
  /** Short class for colour: annual, sick, unpaid or away. */
  kind: 'annual' | 'sick' | 'unpaid' | 'away';
}

export interface GridRow {
  id: string;
  name: string;
  jobTitle: string;
  isMe: boolean;
  cells: (GridCell | null)[];
  daysAway: number;
}

const weekday = new Intl.DateTimeFormat('en-GB', { weekday: 'narrow' });

export function kindOf(label: string): GridCell['kind'] {
  return label.startsWith('Annual')
    ? 'annual'
    : label.startsWith('Sick')
      ? 'sick'
      : label.startsWith('Unpaid')
        ? 'unpaid'
        : 'away';
}

/** Turns the API's month into a people × days grid. Weekends and holidays get no cell, since nobody works then. */
export function buildGrid(
  cal: TeamCalendar,
  todayIso = toIsoDay(new Date()),
): { days: GridDay[]; rows: GridRow[] } {
  const holidays = new Map(cal.holidays.map((h) => [h.date, h.name]));
  const days: GridDay[] = [];
  for (let d = parseDay(cal.from); toIsoDay(d) <= cal.to; d.setDate(d.getDate() + 1)) {
    const iso = toIsoDay(d);
    const dow = d.getDay();
    days.push({
      iso,
      day: d.getDate(),
      weekday: weekday.format(d),
      weekend: dow === 0 || dow === 6,
      holiday: holidays.get(iso) ?? null,
      today: iso === todayIso,
    });
  }

  const rows = cal.people.map((p) => {
    let away = 0;
    const cells = days.map((day) => {
      if (day.weekend || day.holiday) {
        return null;
      }
      const e: CalendarEntry | undefined = p.entries.find(
        (x) => x.startDate <= day.iso && x.endDate >= day.iso,
      );
      if (!e) {
        return null;
      }
      if (e.status === 'Approved') {
        away += e.halfDay ? 0.5 : 1;
      }
      return {
        label: e.label,
        pending: e.status === 'Pending',
        half: e.halfDay,
        kind: kindOf(e.label),
      } satisfies GridCell;
    });
    return { id: p.id, name: p.name, jobTitle: p.jobTitle, isMe: p.isMe, cells, daysAway: away };
  });

  return { days, rows };
}

export function shiftMonth(month: string, delta: number): string {
  const [y, m] = month.split('-').map(Number);
  const d = new Date(y, m - 1 + delta, 1);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}`;
}

export function monthTitle(month: string): string {
  const [y, m] = month.split('-').map(Number);
  return new Date(y, m - 1, 1).toLocaleDateString('en-GB', { month: 'long', year: 'numeric' });
}
