import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';

describe('AuthService and the interceptor', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  async function signIn(): Promise<AuthService> {
    const auth = TestBed.inject(AuthService);
    const done = auth.login('lena@kestrel.example', 'demo1234');
    const req = http.expectOne('/api/auth/login');
    expect(req.request.headers.has('Authorization')).toBe(false);
    req.flush({
      token: 'tok-123',
      expiresAtUtc: new Date(Date.now() + 3_600_000).toISOString(),
      user: {
        id: 'u1',
        email: 'lena@kestrel.example',
        fullName: 'Lena Hoffmann',
        role: 'Manager',
        jobTitle: 'Lead',
        department: 'Engineering',
        managerName: null,
      },
    });
    await done;
    return auth;
  }

  it('stores the session and exposes the role', async () => {
    const auth = await signIn();
    expect(auth.isSignedIn()).toBe(true);
    expect(auth.hasRole('Manager', 'Admin')).toBe(true);
    expect(auth.hasRole('Finance')).toBe(false);
    expect(sessionStorage.getItem('cleardesk.session')).toContain('tok-123');
  });

  it('adds the token to API calls only', async () => {
    await signIn();
    const client = TestBed.inject(HttpClient);
    client.get('/api/leave/mine').subscribe();
    client.get('https://example.com/other').subscribe();
    expect(http.expectOne('/api/leave/mine').request.headers.get('Authorization')).toBe(
      'Bearer tok-123',
    );
    expect(http.expectOne('https://example.com/other').request.headers.has('Authorization')).toBe(
      false,
    );
  });

  it('signs out and goes to the login page on 401', async () => {
    const auth = await signIn();
    const router = TestBed.inject(Router);
    const nav = vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
    TestBed.inject(HttpClient)
      .get('/api/leave/mine')
      .subscribe({ error: () => undefined });
    http.expectOne('/api/leave/mine').flush(null, { status: 401, statusText: 'Unauthorized' });
    expect(auth.isSignedIn()).toBe(false);
    expect(nav).toHaveBeenCalledWith('/login');
  });

  it('ignores an expired stored session', () => {
    sessionStorage.setItem(
      'cleardesk.session',
      JSON.stringify({ token: 'old', expiresAtUtc: '2020-01-01T00:00:00Z', user: {} }),
    );
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    expect(TestBed.inject(AuthService).isSignedIn()).toBe(false);
  });
});
