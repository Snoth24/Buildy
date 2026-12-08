import { Routes } from '@angular/router';
import {
  PLATFORM_SECTIONS,
  platformGuestGuard,
  platformLandingGuard,
  platformSectionGuard,
  platformSessionGuard
} from './core/platform.guards';

/**
 * /platform-admin — platform administration, separate from the tenant portal: its own login
 * (platform operator token, never the tenant session), its own shell, and sections shown by the
 * operator's platform roles. Guards only shape navigation; the API authorizes every call.
 */
const anyOf = (path: string) => PLATFORM_SECTIONS.find(section => section.path === path)!.anyOf;

export const PLATFORM_ADMIN_ROUTES: Routes = [
  {
    path: 'login',
    canActivate: [platformGuestGuard],
    title: 'Plataforma · Acceso',
    loadComponent: () => import('./login/platform-login.component').then(m => m.PlatformLoginComponent)
  },
  {
    path: '',
    canActivate: [platformSessionGuard],
    canActivateChild: [platformSessionGuard],
    loadComponent: () => import('./shell/platform-shell.component').then(m => m.PlatformShellComponent),
    children: [
      {
        path: 'usage',
        canActivate: [platformSectionGuard(anyOf('usage'))],
        title: 'Plataforma · Uso',
        loadComponent: () => import('./usage/platform-usage.component').then(m => m.PlatformUsageComponent)
      },
      {
        path: 'tenants',
        canActivate: [platformSectionGuard(anyOf('tenants'))],
        title: 'Plataforma · Tenants',
        loadComponent: () => import('./tenants/platform-tenants.component').then(m => m.PlatformTenantsComponent)
      },
      {
        path: 'users',
        canActivate: [platformSectionGuard(anyOf('users'))],
        title: 'Plataforma · Usuarios',
        loadComponent: () => import('./users/platform-users.component').then(m => m.PlatformUsersComponent)
      },
      {
        path: 'billing',
        canActivate: [platformSectionGuard(anyOf('billing'))],
        title: 'Plataforma · Suscripciones y pagos',
        loadComponent: () => import('./billing/platform-billing.component').then(m => m.PlatformBillingComponent)
      },
      {
        path: 'audit',
        canActivate: [platformSectionGuard(anyOf('audit'))],
        title: 'Plataforma · Auditoría',
        loadComponent: () => import('./audit/platform-audit.component').then(m => m.PlatformAuditComponent)
      },
      {
        path: 'no-access',
        title: 'Plataforma',
        loadComponent: () => import('./shell/platform-no-access.component').then(m => m.PlatformNoAccessComponent)
      },
      { path: '', pathMatch: 'full', canActivate: [platformLandingGuard], children: [] },
      { path: '**', redirectTo: '' }
    ]
  }
];
