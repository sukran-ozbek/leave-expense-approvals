import { Component, input } from '@angular/core';

export type Tone = 'success' | 'info' | 'warn' | 'danger' | 'neutral';

/** A small status label. The text always says the state; the colour only supports it. */
@Component({
  selector: 'app-status',
  template: `<span class="chip" [class]="'chip ' + tone()">{{ label() }}</span>`,
  styles: `
    .chip {
      display: inline-block;
      padding: 0.15rem 0.55rem;
      border-radius: 1rem;
      font-size: 0.78rem;
      font-weight: 600;
      white-space: nowrap;
      line-height: 1.4;
    }
    .success {
      background: #dcfce7;
      color: #166534;
    }
    .info {
      background: #e0f2fe;
      color: #075985;
    }
    .warn {
      background: #fef3c7;
      color: #92400e;
    }
    .danger {
      background: #fee2e2;
      color: #991b1b;
    }
    .neutral {
      background: #f1f5f9;
      color: #475569;
    }
  `,
})
export class StatusChip {
  readonly label = input.required<string>();
  readonly tone = input<Tone>('neutral');
}
