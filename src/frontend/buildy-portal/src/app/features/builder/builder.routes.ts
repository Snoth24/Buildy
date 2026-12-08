import { Routes } from '@angular/router';
import type { BuilderComponent } from './builder.component';

/**
 * Lazy routes of the visual builder. Mounted by app.routes.ts (owned by Agente B) at
 * `builder/:siteId`; the siteId param is bound to BuilderComponent.siteId.
 */
export const BUILDER_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () => import('./builder.component').then(m => m.BuilderComponent),
    canDeactivate: [(component: BuilderComponent) => component.canLeave()]
  }
];
