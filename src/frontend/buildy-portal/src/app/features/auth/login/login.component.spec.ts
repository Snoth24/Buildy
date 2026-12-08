import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { provideRouter } from '@angular/router';
import { MessageService } from 'primeng/api';
import { throwError } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { LoginComponent, isTenantSuspended } from './login.component';

describe('LoginComponent — suspended tenant (SA-03 request)', () => {
  let error: HttpErrorResponse;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [LoginComponent],
      providers: [
        provideNoopAnimations(),
        provideRouter([]),
        MessageService,
        { provide: AuthService, useValue: { login: () => throwError(() => error) } }
      ]
    }).compileComponents();
  });

  it('says the account is suspended only for 403 identity.tenant_suspended', () => {
    const fixture = TestBed.createComponent(LoginComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;

    error = new HttpErrorResponse({ status: 403, error: { title: 'identity.tenant_suspended' } });
    fixture.componentInstance.submit();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="login-suspended"]')?.textContent).toContain('Cuenta suspendida, contacta a soporte');

    error = new HttpErrorResponse({ status: 401 });
    fixture.componentInstance.submit();
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="login-suspended"]')).toBeNull();

    expect(isTenantSuspended(new HttpErrorResponse({ status: 403, error: { title: 'other' } }))).toBe(false);
  });
});
