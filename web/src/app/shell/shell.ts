import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { MatIconButton } from '@angular/material/button';
import { MatIcon } from '@angular/material/icon';
import { MatTooltip } from '@angular/material/tooltip';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';
import { ApiService } from '../core/api.service';
import { AuthService } from '../core/auth.service';
import { canApprove, menuFor } from '../core/nav';

@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, MatIconButton, MatIcon, MatTooltip],
  styleUrl: './shell.css',
  template: `
    <div class="layout" [class.menu-open]="menuOpen()">
      <aside class="side">
        <a class="brand" routerLink="/leave">
          <span class="logo" aria-hidden="true"><mat-icon>task_alt</mat-icon></span>
          <span>ClearDesk</span>
        </a>
        <p class="company">Kestrel Labs</p>
        <nav aria-label="Main">
          @for (item of menu(); track item.link) {
            <a [routerLink]="item.link" routerLinkActive="active" (click)="menuOpen.set(false)">
              <mat-icon aria-hidden="true">{{ item.icon }}</mat-icon>
              <span>{{ item.label }}</span>
              @if (item.badge === 'approvals' && pending() > 0) {
                <span class="count" [attr.aria-label]="pending() + ' waiting'">{{
                  pending()
                }}</span>
              }
            </a>
          }
        </nav>
        <div class="me">
          <div>
            <strong>{{ auth.user()?.fullName }}</strong>
            <small>{{ auth.user()?.jobTitle }} · {{ roleLabel() }}</small>
          </div>
          <button
            mat-icon-button
            aria-label="Sign out"
            matTooltip="Sign out"
            (click)="auth.logout()"
          >
            <mat-icon>logout</mat-icon>
          </button>
        </div>
      </aside>
      <div class="main">
        <header class="top">
          <button
            mat-icon-button
            class="burger"
            aria-label="Menu"
            (click)="menuOpen.set(!menuOpen())"
          >
            <mat-icon>menu</mat-icon>
          </button>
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
    // Keep the approvals count right after a decision elsewhere in the app.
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
