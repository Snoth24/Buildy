import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { PlatformSessionService } from '../core/platform-session.service';
import { PlatformLoginComponent, safeReturnUrl } from './platform-login.component';

describe('PlatformLoginComponent (SA-09)', () => {
  let login: ReturnType<typeof vi.fn>;
  let navigate: ReturnType<typeof vi.spyOn>;

  beforeEach(async () => {
    login = vi.fn();
    await TestBed.configureTestingModule({
      imports: [PlatformLoginComponent],
      providers: [provideRouter([]), { provide: PlatformSessionService, useValue: { login, lastEnd: () => 'expired' } }]
    }).compileComponents();
    navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
  });

  function render(returnUrl?: string) {
    const fixture = TestBed.createComponent(PlatformLoginComponent);
    if (returnUrl) fixture.componentRef.setInput('returnUrl', returnUrl);
    fixture.detectChanges();
    return { fixture, cmp: fixture.componentInstance, el: fixture.nativeElement as HTMLElement };
  }

  it('signs in and returns to the requested platform page', () => {
    login.mockReturnValue(of({}));
    const { cmp, el } = render('/platform-admin/users?user=1');
    expect(el.querySelector('[data-testid="login-ended"]')?.textContent).toContain('expiró');

    cmp.email = 'op@buildy.app';
    cmp.password = 'secret';
    cmp.code = '123456';
    cmp.submit();

    expect(login).toHaveBeenCalledWith({ email: 'op@buildy.app', password: 'secret', twoFactorCode: '123456' });
    expect(navigate).toHaveBeenCalledWith('/platform-admin/users?user=1');
    expect(cmp.password).toBe('');
  });

  it('gives one message for wrong credentials or no platform access, and clears the password', () => {
    login.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 401 })));
    const { cmp, fixture, el } = render();
    cmp.email = 'tenant-owner@shop.com';
    cmp.password = 'secret';
    cmp.submit();
    fixture.detectChanges();

    expect(el.querySelector('[data-testid="login-error"]')?.textContent).toContain('Credenciales inválidas o sin acceso de plataforma');
    expect(cmp.password).toBe('');
    expect(navigate).not.toHaveBeenCalled();

    login.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 429 })));
    cmp.password = 'again';
    cmp.submit();
    expect(cmp.error()).toContain('Demasiados intentos');
  });

  it('only returns to /platform-admin pages (no open redirect)', () => {
    expect(safeReturnUrl('https://evil.example/x')).toBe('/platform-admin');
    expect(safeReturnUrl('//evil.example')).toBe('/platform-admin');
    expect(safeReturnUrl('/dashboard')).toBe('/platform-admin');
    expect(safeReturnUrl('/platform-admin/login')).toBe('/platform-admin');
    expect(safeReturnUrl('/platform-adminx')).toBe('/platform-admin');
    expect(safeReturnUrl('/platform-admin/audit')).toBe('/platform-admin/audit');
  });
});
