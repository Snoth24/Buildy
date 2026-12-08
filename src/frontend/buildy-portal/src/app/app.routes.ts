import { Routes } from '@angular/router';
import { authGuard } from './core/guards/auth.guard';

export const routes: Routes = [
  {
    path: 'auth',
    loadChildren: () => import('./features/auth/auth.routes').then(m => m.AUTH_ROUTES)
  },
  {
    path: 'w/:slug',
    loadComponent: () =>
      import('./features/sites/public-site/public-site.component').then(m => m.PublicSiteComponent)
  },
  {
    path: 'builder/:siteId',
    canActivate: [authGuard],
    loadChildren: () => import('./features/builder/builder.routes').then(m => m.BUILDER_ROUTES)
  },
  {
    // Platform administration (SA-06+). Its own login and session (platform operator token): the
    // tenant session is neither required nor used. The API authorizes every call.
    path: 'platform-admin',
    loadChildren: () =>
      import('./features/platform-admin/platform-admin.routes').then(m => m.PLATFORM_ADMIN_ROUTES)
  },
  {
    path: '',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./layout/portal-shell/portal-shell.component').then(m => m.PortalShellComponent),
    children: [
      {
        path: 'dashboard',
        loadChildren: () =>
          import('./features/dashboard/dashboard.routes').then(m => m.DASHBOARD_ROUTES)
      },
      {
        path: 'sites',
        loadChildren: () => import('./features/sites/sites.routes').then(m => m.SITES_ROUTES)
      },
      {
        path: 'billing',
        loadChildren: () => import('./features/billing/billing.routes').then(m => m.BILLING_ROUTES)
      },
      {
        path: 'profile',
        loadComponent: () =>
          import('./features/auth/profile/profile.component').then(m => m.ProfileComponent)
      },
      { path: '', pathMatch: 'full', redirectTo: 'dashboard' }
    ]
  },
  { path: '**', redirectTo: 'dashboard' }
];
