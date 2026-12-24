import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { providePrimeNG } from 'primeng/config';
import { LoginPage } from './login';

describe('LoginPage', () => {
  let http: HttpTestingController;

  beforeEach(async () => {
    sessionStorage.clear();
    await TestBed.configureTestingModule({
      imports: [LoginPage],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        providePrimeNG({ theme: 'none' }),
      ],
    }).compileComponents();
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('lists the four demo accounts', () => {
    const fixture = TestBed.createComponent(LoginPage);
    fixture.detectChanges();
    const accounts = (fixture.nativeElement as HTMLElement).querySelectorAll('.account');
    expect(accounts).toHaveLength(4);
    expect(accounts[1].textContent).toContain('Lena Hoffmann');
  });

  it('signs a manager in and opens approvals', async () => {
    const fixture = TestBed.createComponent(LoginPage);
    fixture.detectChanges();
    const nav = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    (
      (fixture.nativeElement as HTMLElement).querySelectorAll('.account')[1] as HTMLButtonElement
    ).click();
    const req = http.expectOne('/api/auth/login');
    expect(req.request.body).toEqual({ email: 'lena@kestrel.example', password: 'demo1234' });
    req.flush({
      token: 't',
      expiresAtUtc: new Date(Date.now() + 60_000).toISOString(),
      user: {
        id: 'u',
        email: 'lena@kestrel.example',
        fullName: 'Lena Hoffmann',
        role: 'Manager',
        jobTitle: '',
        department: '',
        managerName: null,
      },
    });
    await fixture.whenStable();
    expect(nav).toHaveBeenCalledWith('/approvals');
  });

  it('shows the API message when the password is wrong', async () => {
    const fixture = TestBed.createComponent(LoginPage);
    fixture.detectChanges();
    const page = fixture.componentInstance as unknown as {
      email: string;
      password: string;
      submit: () => Promise<void>;
    };
    page.email = 'sam@kestrel.example';
    page.password = 'wrong';
    const done = page.submit();
    http
      .expectOne('/api/auth/login')
      .flush(
        { title: 'Email or password is incorrect.' },
        { status: 401, statusText: 'Unauthorized' },
      );
    await done;
    fixture.detectChanges();
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain(
      'Email or password is incorrect.',
    );
  });
});
