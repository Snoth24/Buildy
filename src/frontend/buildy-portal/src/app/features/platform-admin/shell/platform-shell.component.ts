/**
 * /platform-admin shell: a separate layout from the tenant portal (dark header with a
 * "Plataforma" badge so an operator never confuses it with a customer's portal), the sections
 * the operator's roles can open, the roles and when the session ends, and logout.
 */

import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { PLATFORM_SECTIONS } from '../core/platform.guards';
import { ROLE_LABELS } from '../core/platform-permissions';
import { PlatformSessionService } from '../core/platform-session.service';

@Component({
  selector: 'app-platform-shell',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, RouterLinkActive, RouterOutlet],
  template: `
    <header class="top">
      <a class="brand" routerLink="/platform-admin"><span class="badge">Plataforma</span> Buildy · Administración</a>
      <div class="who">
        <span data-testid="shell-roles">{{ roleLabels() }}</span>
        @if (session.expiresAt(); as exp) { <span class="exp">Sesión hasta {{ exp | date: 'shortTime' }}</span> }
        <button type="button" class="logout" (click)="logout()" data-testid="shell-logout">Cerrar sesión</button>
      </div>
    </header>
    <div class="body">
      <nav aria-label="Secciones de la plataforma" class="side">
        @for (s of sections(); track s.path) {
          <a [routerLink]="['/platform-admin', s.path]" routerLinkActive="on" [attr.data-testid]="'nav-' + s.path">
            <i [class]="s.icon" aria-hidden="true"></i> {{ s.label }}
          </a>
        }
      </nav>
      <main class="content"><router-outlet /></main>
    </div>
  `,
  styles: [`
    :host { display: flex; flex-direction: column; min-height: 100vh; background: #f8fafc; }
    .top { display: flex; justify-content: space-between; align-items: center; gap: 1rem; padding: 0.6rem 1.25rem; background: #0f172a; color: #e2e8f0; }
    .brand { color: #fff; text-decoration: none; font-weight: 600; display: flex; align-items: center; gap: 0.5rem; }
    .badge { background: #f59e0b; color: #0f172a; border-radius: 0.3rem; padding: 0.1rem 0.45rem; font-size: 0.7rem; text-transform: uppercase; letter-spacing: 0.05em; }
    .who { display: flex; align-items: center; gap: 0.9rem; font-size: 0.8rem; }
    .exp { color: #94a3b8; }
    .logout { border: 1px solid #475569; background: none; color: #e2e8f0; border-radius: 0.35rem; padding: 0.25rem 0.6rem; cursor: pointer; font: inherit; }
    .body { display: flex; flex: 1; min-height: 0; }
    .side { width: 220px; flex-shrink: 0; padding: 1rem 0.6rem; border-right: 1px solid #e2e8f0; background: #fff; display: flex; flex-direction: column; gap: 0.2rem; }
    .side a { display: flex; gap: 0.55rem; align-items: center; padding: 0.5rem 0.7rem; border-radius: 0.4rem; color: #334155; text-decoration: none; font-size: 0.88rem; }
    .side a:hover { background: #f1f5f9; }
    .side a.on { background: #eef2ff; color: #4338ca; font-weight: 600; }
    .content { flex: 1; min-width: 0; overflow: auto; }
    @media (max-width: 760px) {
      .body { flex-direction: column; }
      .side { width: auto; flex-direction: row; overflow-x: auto; border-right: none; border-bottom: 1px solid #e2e8f0; }
      .exp { display: none; }
    }
  `]
})
export class PlatformShellComponent {
  protected readonly session = inject(PlatformSessionService);

  readonly sections = computed(() => {
    this.session.permissions();
    return PLATFORM_SECTIONS.filter(section => this.session.hasAny(section.anyOf));
  });
  readonly roleLabels = computed(() => this.session.roles().map(role => ROLE_LABELS[role.toLowerCase()] ?? role).join(', '));

  logout(): void {
    this.session.end('logout');
  }
}
