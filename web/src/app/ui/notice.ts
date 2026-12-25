import { Component, computed, input } from '@angular/core';
import { MatIcon } from '@angular/material/icon';

/** An inline message box: an error under a form, a hint, an approver's note. */
@Component({
  selector: 'app-notice',
  imports: [MatIcon],
  template: `
    <div
      class="notice"
      [class]="'notice ' + tone()"
      [attr.role]="tone() === 'error' ? 'alert' : 'status'"
    >
      <mat-icon aria-hidden="true">{{ icon() }}</mat-icon>
      <div class="body"><ng-content /></div>
    </div>
  `,
  styles: `
    .notice {
      display: flex;
      gap: 0.6rem;
      align-items: flex-start;
      padding: 0.65rem 0.85rem;
      border-radius: 0.5rem;
      font-size: 0.9rem;
      border: 1px solid transparent;
    }
    .notice mat-icon {
      flex: none;
      font-size: 1.25rem;
      width: 1.25rem;
      height: 1.25rem;
    }
    .body {
      flex: 1;
      min-width: 0;
    }
    .info {
      background: #eff6ff;
      border-color: #bfdbfe;
      color: #1e3a8a;
    }
    .warn {
      background: #fffbeb;
      border-color: #fde68a;
      color: #78350f;
    }
    .error {
      background: #fef2f2;
      border-color: #fecaca;
      color: #7f1d1d;
    }
  `,
})
export class Notice {
  readonly tone = input<'info' | 'warn' | 'error'>('info');
  protected readonly icon = computed(() =>
    this.tone() === 'error' ? 'error' : this.tone() === 'warn' ? 'warning' : 'info',
  );
}
