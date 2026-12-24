import { HttpClient } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { LoginResponse, Role, UserInfo } from './models';

const STORAGE_KEY = 'cleardesk.session';

interface Session {
  token: string;
  expiresAtUtc: string;
  user: UserInfo;
}

/**
 * Keeps the JWT in sessionStorage: it survives a reload but not closing the tab.
 * A production version would move it to an httpOnly cookie (see the README).
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly session = signal<Session | null>(this.restore());

  readonly user = computed(() => this.session()?.user ?? null);
  readonly role = computed<Role | undefined>(() => this.session()?.user.role);
  readonly isSignedIn = computed(() => this.session() !== null);

  token(): string | null {
    return this.session()?.token ?? null;
  }

  async login(email: string, password: string): Promise<UserInfo> {
    const res = await firstValueFrom(
      this.http.post<LoginResponse>('/api/auth/login', { email, password }),
    );
    const session: Session = { token: res.token, expiresAtUtc: res.expiresAtUtc, user: res.user };
    sessionStorage.setItem(STORAGE_KEY, JSON.stringify(session));
    this.session.set(session);
    return res.user;
  }

  logout(redirect = true): void {
    sessionStorage.removeItem(STORAGE_KEY);
    this.session.set(null);
    if (redirect) {
      void this.router.navigateByUrl('/login');
    }
  }

  hasRole(...roles: Role[]): boolean {
    const r = this.role();
    return r !== undefined && roles.includes(r);
  }

  private restore(): Session | null {
    try {
      const raw = sessionStorage.getItem(STORAGE_KEY);
      if (!raw) {
        return null;
      }
      const s = JSON.parse(raw) as Session;
      return new Date(s.expiresAtUtc).getTime() > Date.now() ? s : null;
    } catch {
      return null;
    }
  }
}
