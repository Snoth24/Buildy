import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { PLATFORM_ROLES } from '../core/platform-permissions';
import { PlatformSessionService } from '../core/platform-session.service';
import { fakePlatformSession } from '../core/testing/fake-platform-session';
import { PlatformShellComponent } from './platform-shell.component';

describe('PlatformShellComponent (SA-09)', () => {
  let session: ReturnType<typeof fakePlatformSession>;

  beforeEach(async () => {
    session = fakePlatformSession([PLATFORM_ROLES.support]);
    await TestBed.configureTestingModule({
      imports: [PlatformShellComponent],
      providers: [provideRouter([]), { provide: PlatformSessionService, useValue: session }]
    }).compileComponents();
  });

  function nav(el: HTMLElement): string[] {
    return [...el.querySelectorAll('[data-testid^="nav-"]')].map(a => a.getAttribute('data-testid')!.slice(4));
  }

  it('shows only the sections of the operator roles', () => {
    const fixture = TestBed.createComponent(PlatformShellComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;

    expect(nav(el)).toEqual(['usage', 'tenants', 'users', 'audit']); // support: no billing
    expect(el.querySelector('[data-testid="shell-roles"]')?.textContent).toContain('Soporte');

    session.roles.set([PLATFORM_ROLES.billing]);
    fixture.detectChanges();
    expect(nav(el)).toEqual(['usage', 'tenants', 'billing', 'audit']); // billing: no users

    session.roles.set([PLATFORM_ROLES.superAdmin]);
    fixture.detectChanges();
    expect(nav(el)).toEqual(['usage', 'tenants', 'users', 'billing', 'audit']);
  });

  it('logs out', () => {
    const fixture = TestBed.createComponent(PlatformShellComponent);
    fixture.detectChanges();
    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('[data-testid="shell-logout"]')!.click();
    expect(session.ended).toEqual(['logout']);
  });
});
