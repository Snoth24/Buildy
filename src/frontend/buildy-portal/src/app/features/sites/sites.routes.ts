import { Routes } from '@angular/router';

export const SITES_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () => import('./sites-list/sites-list.component').then(m => m.SitesListComponent)
  },
  {
    path: 'templates',
    loadComponent: () =>
      import('./templates-gallery/templates-gallery.component').then(m => m.TemplatesGalleryComponent)
  },
  {
    path: 'create',
    loadComponent: () => import('./create-site/create-site.component').then(m => m.CreateSiteComponent)
  },
  {
    path: 'create-ai',
    loadComponent: () =>
      import('./create-ai-site/create-ai-site.component').then(m => m.CreateAiSiteComponent)
  },
  {
    path: ':siteId/settings',
    loadComponent: () =>
      import('./site-settings/site-settings.component').then(m => m.SiteSettingsComponent)
  }
];
