import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { MessageService } from 'primeng/api';
import { Button } from 'primeng/button';
import { Card } from 'primeng/card';
import { DatePicker } from 'primeng/datepicker';
import { InputNumber } from 'primeng/inputnumber';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { ApiService } from '../core/api.service';
import { DraftItem, draftProblems, draftTotal, itemHints } from '../core/expense-rules';
import { formatMoney, problemMessage, toIsoDay } from '../core/format';
import { ExpenseCategory, ExpensePolicy } from '../core/models';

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
    Button,
    Card,
    DatePicker,
    InputNumber,
    InputText,
    Message,
    Select,
  ],
  styles: `
    h1 {
      margin: 0 0 1rem;
      font-size: 1.5rem;
    }
    label {
      font-weight: 600;
      font-size: 0.85rem;
      display: block;
      margin-bottom: 0.3rem;
    }
    .item {
      display: grid;
      grid-template-columns: 150px 170px 130px 1fr auto;
      gap: 0.6rem;
      align-items: end;
      padding: 0.9rem 0;
      border-bottom: 1px solid var(--p-content-border-color);
    }
    .receipt {
      grid-column: 1 / -1;
      display: flex;
      gap: 0.75rem;
      align-items: center;
      flex-wrap: wrap;
      font-size: 0.9rem;
    }
    .hint {
      font-size: 0.85rem;
    }
    .warn {
      color: var(--p-orange-700);
    }
    .ok {
      color: var(--p-green-700);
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
      color: var(--p-text-muted-color);
      margin: 0.25rem 0 0.75rem;
    }
    input[type='file'] {
      font-size: 0.85rem;
    }
    .problems {
      margin: 0.5rem 0 0;
      padding-left: 1.1rem;
    }
    @media (max-width: 900px) {
      .item {
        grid-template-columns: 1fr 1fr;
      }
    }
  `,
  template: `
    <h1>New expense claim</h1>
    <p-card>
      <div>
        <label for="title">Title</label>
        <input
          pInputText
          id="title"
          [(ngModel)]="title"
          maxlength="120"
          placeholder="For example: Customer visit, Hamburg"
          class="w-full"
        />
      </div>
      @if (policy(); as p) {
        <p class="policy">
          Receipts are needed for items over {{ money(p.receiptRequiredAbove) }}. Claims of
          {{ money(p.financeApprovalThreshold) }} or more get a second approval from finance. Items
          up to {{ p.maxAgeDays }} days old.
        </p>
      }

      @for (item of items(); track $index; let i = $index) {
        <div class="item">
          <div>
            <label [for]="'date' + i">Date</label>
            <p-datepicker
              [inputId]="'date' + i"
              [(ngModel)]="item.date"
              [maxDate]="today"
              [minDate]="oldest()"
              dateFormat="d M yy"
              [firstDayOfWeek]="1"
              appendTo="body"
              class="w-full"
              (onSelect)="touch()"
            />
          </div>
          <div>
            <label [for]="'cat' + i">Category</label>
            <p-select
              [inputId]="'cat' + i"
              [options]="categories"
              [(ngModel)]="item.category"
              (onChange)="touch()"
              appendTo="body"
              class="w-full"
            />
          </div>
          <div>
            <label [for]="'amount' + i">Amount</label>
            <p-inputnumber
              [inputId]="'amount' + i"
              [(ngModel)]="item.amount"
              mode="currency"
              [currency]="currency()"
              locale="en-GB"
              [min]="0"
              [max]="10000"
              (onInput)="onAmount(item, $event.value)"
              class="w-full"
            />
          </div>
          <div>
            <label [for]="'desc' + i">What was it?</label>
            <input
              pInputText
              [id]="'desc' + i"
              [(ngModel)]="item.description"
              maxlength="200"
              placeholder="Train to Munich"
              class="w-full"
            />
          </div>
          <p-button
            icon="pi pi-trash"
            severity="secondary"
            [text]="true"
            [ariaLabel]="'Remove item ' + (i + 1)"
            (onClick)="remove(i)"
            [disabled]="items().length === 1"
          />
          <div class="receipt">
            @if (item.receiptName) {
              <span class="ok"
                ><i class="pi pi-paperclip" aria-hidden="true"></i> {{ item.receiptName }}</span
              >
              <p-button
                label="Remove receipt"
                size="small"
                [text]="true"
                (onClick)="item.receiptId = null; item.receiptName = null; touch()"
              />
            } @else {
              <label class="hint" [for]="'file' + i" style="margin: 0"
                >Receipt (PDF, JPG or PNG, up to 5 MB)</label
              >
              <input
                type="file"
                [id]="'file' + i"
                accept="application/pdf,image/jpeg,image/png"
                (change)="upload(item, $event)"
                [disabled]="item.uploading"
              />
              @if (item.uploading) {
                <span class="hint">Uploading…</span>
              }
            }
            @if (hints(item).needsReceipt) {
              <span class="hint warn"
                ><i class="pi pi-paperclip" aria-hidden="true"></i> This amount needs a
                receipt</span
              >
            }
            @if (hints(item).overLimitBy; as over) {
              <span class="hint warn"
                ><i class="pi pi-exclamation-triangle" aria-hidden="true"></i>
                {{ money(over) }} over the {{ item.category.toLowerCase() }} limit. You can still
                submit; your manager will see it.</span
              >
            }
          </div>
        </div>
      }

      <p-button
        label="Add item"
        icon="pi pi-plus"
        severity="secondary"
        [outlined]="true"
        (onClick)="add()"
        styleClass="mt-3"
        [disabled]="items().length >= 30"
      />

      @if (showProblems() && problems().length) {
        <p-message severity="warn" class="mt-3">
          <ul class="problems">
            @for (p of problems(); track p) {
              <li>{{ p }}</li>
            }
          </ul>
        </p-message>
      }
      @if (error()) {
        <p-message severity="error" class="mt-3">{{ error()! }}</p-message>
      }

      <div class="footer">
        <span class="total"
          >Total <strong>{{ money(total()) }}</strong>
          @if (policy() && total() >= policy()!.financeApprovalThreshold) {
            <small class="hint"> · needs finance approval too</small>
          }
        </span>
        <span>
          <p-button label="Back" severity="secondary" [text]="true" routerLink="/expenses" />
          <p-button
            label="Submit claim"
            icon="pi pi-send"
            [loading]="busy()"
            (onClick)="submit()"
          />
        </span>
      </div>
    </p-card>
  `,
})
export class ExpenseFormPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  private readonly toast = inject(MessageService);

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
    item.amount = typeof value === 'number' ? value : null;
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
