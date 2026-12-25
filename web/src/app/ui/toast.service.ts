import { inject, Injectable } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';

export type ToastSeverity = 'success' | 'error' | 'info' | 'warn';

export interface Toast {
  severity: ToastSeverity;
  summary: string;
  detail?: string;
  life?: number;
}

/** Short confirmations and errors after an action, shown as a Material snackbar. */
@Injectable({ providedIn: 'root' })
export class ToastService {
  private readonly snackBar = inject(MatSnackBar);

  add(t: Toast): void {
    const text = t.detail ? `${t.summary}. ${t.detail}` : t.summary;
    this.snackBar.open(text, 'Close', {
      duration: t.life ?? (t.severity === 'error' ? 6000 : 4000),
      horizontalPosition: 'right',
      verticalPosition: 'top',
      panelClass: `snack-${t.severity}`,
      politeness: t.severity === 'error' ? 'assertive' : 'polite',
    });
  }
}
