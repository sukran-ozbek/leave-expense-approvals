import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Button } from 'primeng/button';
import { Select } from 'primeng/select';
import { ApiService } from '../core/api.service';
import { AuthService } from '../core/auth.service';
import { buildGrid, monthTitle, shiftMonth } from '../core/calendar-grid';
import { toIsoDay } from '../core/format';
import { Department, TeamCalendar } from '../core/models';

@Component({
  selector: 'app-calendar',
  imports: [FormsModule, Button, Select],
  styles: `
    .head {
      display: flex;
      align-items: center;
      gap: 0.75rem;
      flex-wrap: wrap;
      margin-bottom: 1rem;
    }
    h1 {
      margin: 0;
      font-size: 1.5rem;
      flex: 1;
    }
    .month {
      font-weight: 600;
      min-width: 10rem;
      text-align: center;
    }
    .scroll {
      overflow-x: auto;
      background: #fff;
      border: 1px solid var(--p-content-border-color);
      border-radius: 0.75rem;
    }
    table {
      border-collapse: collapse;
      font-size: 0.8rem;
    }
    th,
    td {
      border-bottom: 1px solid var(--p-content-border-color);
      padding: 0;
      text-align: center;
    }
    th.name,
    td.name {
      text-align: left;
      padding: 0.4rem 0.75rem;
      position: sticky;
      left: 0;
      background: #fff;
      min-width: 190px;
      z-index: 1;
    }
    td.name small {
      display: block;
      color: var(--p-text-muted-color);
    }
    th.day {
      width: 26px;
      min-width: 26px;
      padding: 0.3rem 0;
      font-weight: 500;
      color: var(--p-text-muted-color);
    }
    th.day b {
      display: block;
      color: var(--p-text-color);
    }
    .off {
      background: #f1f5f9;
    }
    .today {
      box-shadow: inset 0 -3px 0 var(--p-primary-500);
    }
    td.cell {
      height: 34px;
    }
    .chip {
      display: block;
      height: 20px;
      margin: 0 1px;
      border-radius: 4px;
    }
    .annual {
      background: #257de0;
    }
    .sick {
      background: #f47230;
    }
    .unpaid {
      background: #00b894;
    }
    .away {
      background: #94a3b8;
    }
    .pending {
      background: repeating-linear-gradient(45deg, #c7d2fe, #c7d2fe 3px, #fff 3px, #fff 6px);
      border: 1px solid #6366f1;
    }
    .half {
      width: 50%;
    }
    tr.me td.name {
      font-weight: 700;
    }
    .legend {
      display: flex;
      gap: 1rem;
      flex-wrap: wrap;
      font-size: 0.85rem;
      margin-top: 0.75rem;
      color: var(--p-text-muted-color);
    }
    .legend span {
      display: inline-flex;
      align-items: center;
      gap: 0.35rem;
    }
    .legend i {
      display: inline-block;
      width: 14px;
      height: 14px;
      border-radius: 3px;
    }
    .total {
      padding: 0 0.6rem;
      color: var(--p-text-muted-color);
      white-space: nowrap;
    }
  `,
  template: `
    <div class="head">
      <h1>Team calendar · {{ cal()?.department }}</h1>
      @if (isAdmin()) {
        <p-select
          [options]="departments()"
          optionLabel="name"
          optionValue="id"
          [ngModel]="departmentId()"
          (ngModelChange)="pickDepartment($event)"
          placeholder="Department"
          ariaLabel="Department"
        />
      }
      <p-button
        icon="pi pi-chevron-left"
        [text]="true"
        severity="secondary"
        ariaLabel="Previous month"
        (onClick)="go(-1)"
      />
      <span class="month">{{ title() }}</span>
      <p-button
        icon="pi pi-chevron-right"
        [text]="true"
        severity="secondary"
        ariaLabel="Next month"
        (onClick)="go(1)"
      />
    </div>

    @if (grid(); as g) {
      <div class="scroll">
        <table>
          <thead>
            <tr>
              <th class="name" scope="col">Person</th>
              @for (d of g.days; track d.iso) {
                <th
                  class="day"
                  scope="col"
                  [class.off]="d.weekend || d.holiday"
                  [class.today]="d.today"
                  [attr.title]="d.holiday"
                >
                  {{ d.weekday }}<b>{{ d.day }}</b>
                </th>
              }
              <th class="total" scope="col">Days off</th>
            </tr>
          </thead>
          <tbody>
            @for (r of g.rows; track r.id) {
              <tr [class.me]="r.isMe">
                <td class="name">
                  {{ r.name }}
                  @if (r.isMe) {
                    (you)
                  }
                  <small>{{ r.jobTitle }}</small>
                </td>
                @for (c of r.cells; track $index; let i = $index) {
                  <td class="cell" [class.off]="g.days[i].weekend || g.days[i].holiday">
                    @if (c) {
                      <span
                        class="chip"
                        [class]="c.pending ? 'chip pending' : 'chip ' + c.kind"
                        [class.half]="c.half"
                        [attr.title]="c.label + (c.pending ? ' (pending)' : '')"
                        [attr.aria-label]="
                          r.name +
                          ', ' +
                          g.days[i].iso +
                          ': ' +
                          c.label +
                          (c.pending ? ', pending' : '')
                        "
                      ></span>
                    }
                  </td>
                }
                <td class="total">{{ r.daysAway }}</td>
              </tr>
            }
          </tbody>
        </table>
      </div>
      <div class="legend">
        <span><i class="annual"></i> Annual leave</span>
        <span><i class="sick"></i> Sick leave</span>
        <span><i class="unpaid"></i> Unpaid leave</span>
        <span><i class="away"></i> Away (details are private)</span>
        <span><i class="pending"></i> Pending</span>
        <span><i class="off" style="border: 1px solid #cbd5e1"></i> Weekend or public holiday</span>
      </div>
    }
  `,
})
export class CalendarPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);

  protected readonly cal = signal<TeamCalendar | null>(null);
  protected readonly departments = signal<Department[]>([]);
  protected readonly departmentId = signal<string | null>(null);
  private readonly month = signal(toIsoDay(new Date()).slice(0, 7));

  protected readonly isAdmin = computed(() => this.auth.hasRole('Admin'));
  protected readonly grid = computed(() => {
    const c = this.cal();
    return c ? buildGrid(c) : null;
  });
  protected readonly title = computed(() => monthTitle(this.month()));

  ngOnInit(): void {
    if (this.isAdmin()) {
      this.api.departments().subscribe((d) => this.departments.set(d));
    }
    this.load();
  }

  protected go(delta: number): void {
    this.month.set(shiftMonth(this.month(), delta));
    this.load();
  }

  protected pickDepartment(id: string): void {
    this.departmentId.set(id);
    this.load();
  }

  private load(): void {
    this.api.calendar(this.month(), this.departmentId()).subscribe((c) => {
      this.cal.set(c);
      this.departmentId.set(c.departmentId);
    });
  }
}
