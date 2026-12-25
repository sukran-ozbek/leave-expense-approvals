import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MatSnackBar } from '@angular/material/snack-bar';
import { Notice } from './notice';
import { StatusChip } from './status-chip';
import { ToastService } from './toast.service';

@Component({
  imports: [StatusChip, Notice],
  template: `<app-status label="With finance" tone="warn" /><app-notice tone="error"
      >Couldn’t save</app-notice
    >`,
})
class Host {}

describe('ui building blocks', () => {
  it('status chip shows its text with the tone as a class', () => {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const chip = (fixture.nativeElement as HTMLElement).querySelector('.chip')!;
    expect(chip.textContent).toBe('With finance');
    expect(chip.classList).toContain('warn');
  });

  it('error notices are announced as alerts', () => {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const notice = (fixture.nativeElement as HTMLElement).querySelector('.notice')!;
    expect(notice.getAttribute('role')).toBe('alert');
    expect(notice.textContent).toContain('Couldn’t save');
  });

  it('toasts open a snackbar styled by severity', () => {
    const open = vi.spyOn(TestBed.inject(MatSnackBar), 'open');
    TestBed.inject(ToastService).add({
      severity: 'error',
      summary: 'Not saved',
      detail: 'Someone else changed this request.',
    });
    expect(open).toHaveBeenCalledWith(
      'Not saved. Someone else changed this request.',
      'Close',
      expect.objectContaining({
        panelClass: 'snack-error',
        duration: 6000,
        politeness: 'assertive',
      }),
    );
  });
});
