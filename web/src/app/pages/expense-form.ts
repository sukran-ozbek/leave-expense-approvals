import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButton, MatIconButton } from '@angular/material/button';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormField, MatLabel, MatPrefix, MatSuffix } from '@angular/material/form-field';
import { MatIcon } from '@angular/material/icon';
import { MatInput } from '@angular/material/input';
import { MatOption, MatSelect } from '@angular/material/select';
import { Router, RouterLink } from '@angular/router';
import { ApiService } from '../core/api.service';
import { DraftItem, draftProblems, draftTotal, itemHints } from '../core/expense-rules';
import { formatMoney, problemMessage, toIsoDay } from '../core/format';
import { ExpenseCategory, ExpensePolicy } from '../core/models';
import { Notice } from '../ui/notice';
import { ToastService } from '../ui/toast.service';

const CATEGORIES: ExpenseCategory[] = [
  'Travel',
  'Accommodation',
  'Meals',
  'Equipment',
  'Training',
  'Other',
];

@Component({
  selector: 'app-expense-form',
  imports: [
    FormsModule,
    RouterLink,
    MatButton,
    MatIconButton,
    MatDatepickerModule,
    MatFormField,
    MatLabel,
    MatPrefix,
    MatSuffix,
    MatIcon,
    MatInput,
    MatSelect,
    MatOption,
    Notice,
  ],
  styles: `
    h1 {
      margin: 0 0 1rem;
      font-size: 1.5rem;
      font-weight: 600;
    }
    .item {
      display: grid;
      grid-template-columns: 170px 170px 140px 1fr auto;
      gap: 0 0.6rem;
      align-items: start;
      padding: 0.9rem 0 0.4rem;
      border-bottom: 1px solid var(--app-border);
    }
    .item > button {
      margin-top: 0.3rem;
    }
    .receipt {
      grid-column: 1 / -1;
      display: flex;
      gap: 0.75rem;
      align-items: center;
      flex-wrap: wrap;
      font-size: 0.9rem;
      margin: -0.5rem 0 0.5rem;
    }
    .ok {
      color: #15803d;
    }
    .footer {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 1rem;
      margin-top: 1rem;
      flex-wrap: wrap;
    }
    .total {
      font-size: 1.2rem;
    }
    .policy {
      font-size: 0.85rem;
      color: var(--app-muted);
      margin: -0.5rem 0 0.25rem;
    }
    .file {
      font-size: 0.85rem;
    }
    .problems {
      margin: 0;
      padding-left: 1.1rem;
    }
    .hidden-input {
      position: absolute;
      width: 1px;
      height: 1px;
      opacity: 0;
    }
    @media (max-width: 900px) {
      .item {
        grid-template-columns: 1fr 1fr;
      }
    }
  `,
  template: `
    <h1>New expense claim</h1>
    <section class="panel">
      <mat-form-field appearance="outline" class="w-full">
        <mat-label>Title</mat-label>
        <input
          matInput
          [(ngModel)]="title"
          (ngModelChange)="touch()"
          maxlength="120"
          placeholder="For example: Customer visit, Hamburg"
        />
      </mat-form-field>
      @if (policy(); as p) {
        <p class="policy">
          Receipts are needed for items over {{ money(p.receiptRequiredAbove) }}. Claims of
          {{ money(p.financeApprovalThreshold) }} or more get a second approval from finance. Items
          up to {{ p.maxAgeDays }} days old.
        </p>
      }

      @for (item of items(); track $index; let i = $index) {
        <div class="item" [attr.aria-label]="'Item ' + (i + 1)" role="group">
          <mat-form-field appearance="outline">
            <mat-label>Date</mat-label>
            <input
              matInput
              [matDatepicker]="dp"
              [(ngModel)]="item.date"
              (dateChange)="touch()"
              [max]="today"
              [min]="oldest()"
            />
            <mat-datepicker-toggle matIconSuffix [for]="dp" />
            <mat-datepicker #dp />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>Category</mat-label>
            <mat-select [(ngModel)]="item.category" (selectionChange)="touch()">
              @for (c of categories; track c) {
                <mat-option [value]="c">{{ c }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>Amount</mat-label>
            <span matTextPrefix>{{ symbol() }}&nbsp;</span>
            <input
              matInput
              type="number"
              inputmode="decimal"
              min="0"
              max="10000"
              step="0.01"
              [ngModel]="item.amount"
              (ngModelChange)="onAmount(item, $event)"
            />
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>What was it?</mat-label>
            <input
              matInput
              [(ngModel)]="item.description"
              (ngModelChange)="touch()"
              maxlength="200"
              placeholder="Train to Munich"
            />
          </mat-form-field>
          <button
            mat-icon-button
            [attr.aria-label]="'Remove item ' + (i + 1)"
            (click)="remove(i)"
            [disabled]="items().length === 1"
          >
            <mat-icon>delete</mat-icon>
          </button>
          <div class="receipt">
            @if (item.receiptName) {
              <span class="ok"
                ><mat-icon class="inline" aria-hidden="true">attach_file</mat-icon>
                {{ item.receiptName }}</span
              >
              <button mat-button (click)="item.receiptId = null; item.receiptName = null; touch()">
                Remove receipt
              </button>
            } @else {
              <input
                class="hidden-input"
                type="file"
                #file
                [id]="'file' + i"
                accept="application/pdf,image/jpeg,image/png"
                (change)="upload(item, $event)"
              />
              <button
                mat-stroked-button
                type="button"
                (click)="file.click()"
                [disabled]="item.uploading"
              >
                <mat-icon>upload_file</mat-icon>
                {{ item.uploading ? 'Uploading…' : 'Attach receipt' }}
              </button>
              <span class="file muted">PDF, JPG or PNG, up to 5 MB</span>
            }
            @if (hints(item).needsReceipt) {
              <span class="warn-text"
                ><mat-icon class="inline" aria-hidden="true">attach_file</mat-icon> This amount
                needs a receipt</span
              >
            }
            @if (hints(item).overLimitBy; as over) {
              <span class="warn-text"
                ><mat-icon class="inline" aria-hidden="true">warning</mat-icon>
                {{ money(over) }} over the {{ item.category.toLowerCase() }} limit. You can still
                submit; your manager will see it.</span
              >
            }
          </div>
        </div>
      }

      <button mat-stroked-button class="mt-3" (click)="add()" [disabled]="items().length >= 30">
        <mat-icon>add</mat-icon> Add item
      </button>

      @if (showProblems() && problems().length) {
        <app-notice tone="warn" class="mt-3" style="display: block">
          <ul class="problems">
            @for (p of problems(); track p) {
              <li>{{ p }}</li>
            }
          </ul>
        </app-notice>
      }
      @if (error()) {
        <app-notice tone="error" class="mt-3" style="display: block">{{ error() }}</app-notice>
      }

      <div class="footer">
        <span class="total"
          >Total <strong>{{ money(total()) }}</strong>
          @if (policy() && total() >= policy()!.financeApprovalThreshold) {
            <small class="muted"> · needs finance approval too</small>
          }
        </span>
        <span>
          <a mat-button routerLink="/expenses">Back</a>
          <button mat-flat-button (click)="submit()" [disabled]="busy()">
            <mat-icon>send</mat-icon> Submit claim
          </button>
        </span>
      </div>
    </section>
  `,
})
export class ExpenseFormPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);

  protected readonly categories = CATEGORIES;
  protected readonly today = new Date();
  protected title = '';
  protected readonly items = signal<DraftItem[]>([this.blank()]);
  protected readonly policy = signal<ExpensePolicy | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly showProblems = signal(false);
  private readonly version = signal(0);

  protected readonly currency = computed(() => this.policy()?.currency ?? 'EUR');
  protected readonly symbol = computed(
    () =>
      new Intl.NumberFormat('en-GB', { style: 'currency', currency: this.currency() })
        .formatToParts(0)
        .find((p) => p.type === 'currency')?.value ?? this.currency(),
  );
  protected readonly oldest = computed(() => {
    const d = new Date();
    d.setDate(d.getDate() - (this.policy()?.maxAgeDays ?? 90));
    return d;
  });
  protected readonly total = computed(() => {
    this.version();
    return draftTotal(this.items());
  });
  protected readonly problems = computed(() => {
    this.version();
    return draftProblems(this.title, this.items(), this.policy());
  });

  protected money(n: number): string {
    return formatMoney(n, this.currency());
  }

  ngOnInit(): void {
    this.api.policy().subscribe((p) => this.policy.set(p));
  }

  protected hints(item: DraftItem) {
    return itemHints(item, this.policy());
  }

  protected touch(): void {
    this.version.update((v) => v + 1);
  }

  protected onAmount(item: DraftItem, value: unknown): void {
    const n =
      typeof value === 'number' ? value : value === '' || value === null ? NaN : Number(value);
    item.amount = Number.isFinite(n) ? n : null;
    this.touch();
  }

  protected add(): void {
    this.items.update((list) => [...list, this.blank()]);
  }

  protected remove(i: number): void {
    this.items.update((list) => list.filter((_, idx) => idx !== i));
  }

  protected upload(item: DraftItem, event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) {
      return;
    }
    if (file.size > 5 * 1024 * 1024) {
      this.toast.add({
        severity: 'warn',
        summary: 'File too large',
        detail: 'Receipts can be up to 5 MB.',
      });
      input.value = '';
      return;
    }
    item.uploading = true;
    this.touch();
    this.api.uploadReceipt(file).subscribe({
      next: (r) => {
        item.uploading = false;
        item.receiptId = r.id;
        item.receiptName = r.fileName;
        this.touch();
      },
      error: (err) => {
        item.uploading = false;
        input.value = '';
        this.touch();
        this.toast.add({
          severity: 'error',
          summary: 'Upload failed',
          detail: problemMessage(err),
        });
      },
    });
  }

  protected submit(): void {
    this.showProblems.set(true);
    this.error.set(null);
    if (this.problems().length) {
      return;
    }
    this.busy.set(true);
    const items = this.items().map((i) => ({
      date: toIsoDay(i.date!),
      category: i.category,
      amount: i.amount!,
      description: i.description.trim(),
      receiptId: i.receiptId,
    }));
    this.api.submitExpense(this.title.trim(), items).subscribe({
      next: (claim) => {
        this.busy.set(false);
        this.toast.add({
          severity: 'success',
          summary: 'Claim submitted',
          detail: 'Your manager gets an email and can approve it in ClearDesk.',
        });
        void this.router.navigate(['/expenses', claim.id]);
      },
      error: (err) => {
        this.busy.set(false);
        this.error.set(problemMessage(err));
      },
    });
  }

  private blank(): DraftItem {
    return {
      date: new Date(),
      category: 'Travel',
      amount: null,
      description: '',
      receiptId: null,
      receiptName: null,
      uploading: false,
    };
  }
}
