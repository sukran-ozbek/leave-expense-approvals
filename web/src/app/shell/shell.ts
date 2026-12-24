import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Badge } from 'primeng/badge';
import { Button } from 'primeng/button';
import { filter } from 'rxjs';
import { ApiService } from '../core/api.service';
import { AuthService } from '../core/auth.service';
import { canApprove, menuFor } from '../core/nav';

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Button, Badge],
  styleUrl: './shell.css',
  template: `
    <div class="layout" [class.menu-open]="menuOpen()">
      <aside class="side">
        <a class="brand" routerLink="/leave">
          <span class="logo" aria-hidden="true"><i class="pi pi-check-circle"></i></span>
          <span>ClearDesk</span>
        </a>
        <p class="company">Kestrel Labs</p>
        <nav aria-label="Main">
          @for (item of menu(); track item.link) {
            <a [routerLink]="item.link" routerLinkActive="active" (click)="menuOpen.set(false)">
              <i [class]="item.icon" aria-hidden="true"></i>
              <span>{{ item.label }}</span>
              @if (item.badge === 'approvals' && pending() > 0) {
                <p-badge
                  [value]="pending()"
                  severity="danger"
                  [attr.aria-label]="pending() + ' waiting'"
                />
              }
            </a>
          }
        </nav>
        <div class="me">
          <div>
            <strong>{{ auth.user()?.fullName }}</strong>
            <small>{{ auth.user()?.jobTitle }} · {{ roleLabel() }}</small>
          </div>
          <p-button
            icon="pi pi-sign-out"
            [text]="true"
            severity="secondary"
            ariaLabel="Sign out"
            (onClick)="auth.logout()"
          />
        </div>
      </aside>
      <div class="main">
        <header class="top">
          <p-button
            class="burger"
            icon="pi pi-bars"
            [text]="true"
            severity="secondary"
            ariaLabel="Menu"
            (onClick)="menuOpen.set(!menuOpen())"
          />
          <span class="demo">Demo company · all names and numbers are made up</span>
        </header>
        <main class="content">
          <router-outlet />
        </main>
      </div>
    </div>
  `,
})
export class Shell implements OnInit {
  protected readonly auth = inject(AuthService);
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  protected readonly menu = computed(() => menuFor(this.auth.role() ?? 'Employee'));
  protected readonly pending = signal(0);
  protected readonly menuOpen = signal(false);
  protected readonly roleLabel = computed(() => {
    const r = this.auth.role();
    return r === 'Admin' ? 'HR' : r === 'Employee' ? 'Employee' : r;
  });

  ngOnInit(): void {
    this.refreshCount();
    // Keep the approvals badge right after a decision elsewhere in the app.
    this.router.events
      .pipe(filter((e) => e instanceof NavigationEnd))
      .subscribe(() => this.refreshCount());
  }

  private refreshCount(): void {
    if (!canApprove(this.auth.role())) {
      return;
    }
    this.api
      .approvals()
      .subscribe({ next: (q) => this.pending.set(q.count), error: () => undefined });
  }
}
