import { Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { TagModule } from 'primeng/tag';
import { ProgressBarModule } from 'primeng/progressbar';
import { AuthService } from '../../core/auth/auth.service';
import { TenantService } from '../../core/services/tenant.service';
import { LoadingService } from '../../core/services/loading.service';
import { PERMISSIONS } from '../../core/models';

interface NavItem {
  label: string;
  icon: string;
  route: string;
  permission?: string;
}

@Component({
  selector: 'app-portal-shell',
  standalone: true,
  imports: [
    RouterOutlet,
    RouterLink,
    RouterLinkActive,
    ButtonModule,
    TagModule,
    ProgressBarModule
  ],
  template: `
    <div class="portal-layout">
      <aside class="portal-sidebar" [class.open]="mobileNavOpen()">
        <div class="brand">
          <div class="brand-logo">B</div>
          <div>
            <div class="brand-name">Buildy</div>
            <div class="brand-sub">Buildy Sites</div>
          </div>
        </div>

        @if (tenant()) {
          <div class="tenant-box">
            <div class="tenant-label">Espacio de trabajo</div>
            <div class="tenant-name">{{ tenant()!.name }}</div>
            <p-tag [value]="'Plan ' + tenant()!.plan.displayName" severity="info" />
          </div>
        }

        <nav class="nav-list">
          @for (item of visibleNavItems(); track item.route) {
            <a
              [routerLink]="item.route"
              routerLinkActive="active"
              class="nav-item"
              (click)="mobileNavOpen.set(false)"
            >
              <i [class]="item.icon"></i>
              <span>{{ item.label }}</span>
            </a>
          }
        </nav>

        <div class="sidebar-footer">
          @if (user()) {
            <div class="user-info">
              <div class="user-avatar">{{ userInitials() }}</div>
              <div class="user-meta">
                <div class="user-name">{{ user()!.displayName }}</div>
                <div class="user-email">{{ user()!.email }}</div>
              </div>
            </div>
          }
          <p-button
            label="Cerrar sesión"
            icon="pi pi-sign-out"
            severity="secondary"
            [text]="true"
            size="small"
            styleClass="w-full"
            (onClick)="logout()"
          />
        </div>
      </aside>

      <div class="portal-main">
        <header class="portal-topbar">
          <button
            type="button"
            class="mobile-toggle"
            (click)="mobileNavOpen.set(!mobileNavOpen())"
            aria-label="Abrir menú"
          >
            <i class="pi pi-bars"></i>
          </button>

          <div class="topbar-actions">
            <p-button
              label="Crear con Laby AI"
              icon="pi pi-sparkles"
              severity="help"
              size="small"
              [outlined]="true"
              (onClick)="go('/sites/create-ai')"
            />
            <p-button
              label="Nuevo sitio"
              icon="pi pi-plus"
              size="small"
              (onClick)="go('/sites/create')"
            />
          </div>
        </header>

        @if (loadingService.isLoading()) {
          <p-progressbar mode="indeterminate" [style]="{ height: '3px' }" />
        }

        <main class="portal-content">
          <router-outlet />
        </main>
      </div>
    </div>
  `,
  styles: [`
    .portal-layout {
      display: flex;
      min-height: 100vh;
    }
    .portal-sidebar {
      width: 260px;
      background: #0f172a;
      color: #e2e8f0;
      display: flex;
      flex-direction: column;
      padding: 1.25rem 1rem;
      flex-shrink: 0;
    }
    .brand {
      display: flex;
      align-items: center;
      gap: 0.75rem;
      margin-bottom: 1.25rem;
    }
    .brand-logo {
      width: 38px;
      height: 38px;
      border-radius: 10px;
      background: linear-gradient(135deg, #4f46e5, #06b6d4);
      color: #fff;
      font-weight: 800;
      font-size: 1.2rem;
      display: grid;
      place-items: center;
    }
    .brand-name {
      font-weight: 700;
      font-size: 1.1rem;
      color: #fff;
    }
    .brand-sub {
      font-size: 0.75rem;
      color: #94a3b8;
    }
    .tenant-box {
      background: rgba(255, 255, 255, 0.06);
      border-radius: 0.625rem;
      padding: 0.75rem;
      margin-bottom: 1.25rem;
    }
    .tenant-label {
      font-size: 0.7rem;
      text-transform: uppercase;
      letter-spacing: 0.05em;
      color: #94a3b8;
    }
    .tenant-name {
      font-weight: 600;
      margin: 0.2rem 0 0.45rem;
      color: #fff;
    }
    .nav-list {
      display: flex;
      flex-direction: column;
      gap: 0.25rem;
      flex: 1;
    }
    .nav-item {
      display: flex;
      align-items: center;
      gap: 0.75rem;
      padding: 0.65rem 0.85rem;
      border-radius: 0.5rem;
      text-decoration: none;
      color: #cbd5e1;
      font-size: 0.925rem;
      transition: background 0.15s, color 0.15s;
    }
    .nav-item:hover {
      background: rgba(255, 255, 255, 0.08);
      color: #fff;
    }
    .nav-item.active {
      background: #4f46e5;
      color: #fff;
      font-weight: 600;
    }
    .sidebar-footer {
      border-top: 1px solid rgba(255, 255, 255, 0.1);
      padding-top: 1rem;
      margin-top: 1rem;
    }
    .user-info {
      display: flex;
      align-items: center;
      gap: 0.65rem;
      margin-bottom: 0.65rem;
    }
    .user-avatar {
      width: 34px;
      height: 34px;
      border-radius: 999px;
      background: #334155;
      color: #fff;
      display: grid;
      place-items: center;
      font-weight: 600;
      font-size: 0.8rem;
      flex-shrink: 0;
    }
    .user-meta {
      min-width: 0;
    }
    .user-name {
      font-size: 0.875rem;
      font-weight: 600;
      color: #fff;
      white-space: nowrap;
      overflow: hidden;
      text-overflow: ellipsis;
    }
    .user-email {
      font-size: 0.75rem;
      color: #94a3b8;
      white-space: nowrap;
      overflow: hidden;
      text-overflow: ellipsis;
    }
    .portal-main {
      flex: 1;
      display: flex;
      flex-direction: column;
      min-width: 0;
    }
    .portal-topbar {
      height: 60px;
      background: #fff;
      border-bottom: 1px solid #e2e8f0;
      padding: 0 1.5rem;
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 1rem;
    }
    .mobile-toggle {
      display: none;
      background: none;
      border: 1px solid #cbd5e1;
      border-radius: 0.375rem;
      padding: 0.45rem 0.65rem;
      cursor: pointer;
    }
    .topbar-actions {
      display: flex;
      align-items: center;
      gap: 0.65rem;
      margin-left: auto;
    }
    .portal-content {
      padding: 1.5rem;
      max-width: 1380px;
      width: 100%;
      margin: 0 auto;
    }
    @media (max-width: 900px) {
      .portal-sidebar {
        position: fixed;
        inset: 0 auto 0 0;
        z-index: 50;
        transform: translateX(-100%);
        transition: transform 0.2s ease;
      }
      .portal-sidebar.open {
        transform: translateX(0);
      }
      .mobile-toggle {
        display: inline-flex;
      }
    }
  `]
})
export class PortalShellComponent {
  private readonly authService = inject(AuthService);
  private readonly tenantService = inject(TenantService);
  private readonly router = inject(Router);
  readonly loadingService = inject(LoadingService);

  readonly user = this.authService.user;
  readonly tenant = this.tenantService.currentTenant;
  readonly mobileNavOpen = signal(false);

  private readonly navItems: NavItem[] = [
    { label: 'Dashboard', icon: 'pi pi-home', route: '/dashboard' },
    { label: 'Mis Sitios', icon: 'pi pi-globe', route: '/sites', permission: PERMISSIONS.SITES_READ },
    { label: 'Plantillas', icon: 'pi pi-th-large', route: '/sites/templates', permission: PERMISSIONS.SITES_READ },
    { label: 'Crear con Laby AI', icon: 'pi pi-sparkles', route: '/sites/create-ai', permission: PERMISSIONS.AI_USE },
    { label: 'Planes y Facturación', icon: 'pi pi-credit-card', route: '/billing' },
    { label: 'Mi Perfil', icon: 'pi pi-user', route: '/profile' }
  ];

  readonly visibleNavItems = computed(() =>
    this.navItems.filter(item => !item.permission || this.authService.hasPermission(item.permission))
  );

  readonly userInitials = computed(() => {
    const u = this.user();
    if (!u?.displayName) return 'B';
    const parts = u.displayName.trim().split(/\s+/);
    return parts.slice(0, 2).map(p => p[0]).join('').toUpperCase() || 'B';
  });

  go(path: string): void {
    this.router.navigate([path]);
  }

  logout(): void {
    this.authService.logout();
  }
}
