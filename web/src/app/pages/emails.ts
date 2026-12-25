import { DatePipe } from '@angular/common';
import { Component, inject, OnInit, signal } from '@angular/core';
import { ApiService } from '../core/api.service';
import { EmailMessage } from '../core/models';
import { Notice } from '../ui/notice';
import { StatusChip } from '../ui/status-chip';

@Component({
  selector: 'app-emails',
  imports: [DatePipe, Notice, StatusChip],
  styles: `
    h1 {
      margin: 0 0 0.75rem;
      font-size: 1.5rem;
      font-weight: 600;
    }
    .list {
      display: flex;
      flex-direction: column;
      gap: 0.5rem;
      margin-top: 1rem;
    }
    details {
      background: #fff;
      border: 1px solid var(--app-border);
      border-radius: 0.6rem;
      padding: 0.7rem 1rem;
    }
    summary {
      cursor: pointer;
      display: flex;
      gap: 0.75rem;
      align-items: center;
      flex-wrap: wrap;
    }
    summary .subject {
      flex: 1;
      font-weight: 600;
    }
    summary small {
      color: var(--app-muted);
    }
    pre {
      white-space: pre-wrap;
      font-family: inherit;
      margin: 0.75rem 0 0;
    }
  `,
  template: `
    <h1>Emails sent</h1>
    <app-notice
      >Demo mode: no SMTP server is set up, so messages are written here and to the log instead of
      being sent. Add SMTP settings to send them for real.</app-notice
    >
    <div class="list">
      @for (m of emails(); track m.id) {
        <details>
          <summary>
            <span class="subject">{{ m.subject }}</span>
            <small>to {{ m.to }} · {{ m.createdAtUtc | date: 'd MMM, HH:mm' }}</small>
            <app-status
              [label]="m.state === 'LoggedOnly' ? 'Logged only' : m.state"
              [tone]="m.state === 'Failed' ? 'danger' : m.state === 'Sent' ? 'success' : 'neutral'"
            />
          </summary>
          <pre>{{ m.body }}</pre>
          @if (m.lastError) {
            <app-notice tone="error">{{ m.lastError }}</app-notice>
          }
        </details>
      } @empty {
        <p>No emails yet.</p>
      }
    </div>
  `,
})
export class EmailsPage implements OnInit {
  private readonly api = inject(ApiService);
  protected readonly emails = signal<EmailMessage[]>([]);

  ngOnInit(): void {
    this.api.emails().subscribe((e) => this.emails.set(e));
  }
}
