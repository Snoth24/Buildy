import { Component, OnInit, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { ProgressBarModule } from 'primeng/progressbar';
import { TagModule } from 'primeng/tag';
import { BuildyApiService } from '../../core/services/buildy-api.service';
import { DashboardStatsDto, WebsiteDto } from '../../core/models';

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [ButtonModule, ProgressBarModule, TagModule],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Panel principal</h1>
        <p class="page-subtitle">Resumen de tus sitios publicados, leads capturados y consumo del plan</p>
      </div>
      <div class="header-actions">
        <p-button
          label="Crear con Laby AI"
          icon="pi pi-sparkles"
          severity="help"
          [outlined]="true"
          (onClick)="go('/sites/create-ai')"
        />
        <p-button
          label="Crear desde plantilla"
          icon="pi pi-plus"
          (onClick)="go('/sites/create')"
        />
      </div>
    </div>

    @if (stats()) {
      <div class="kpi-grid">
        <div class="surface-card kpi-card">
          <div class="kpi-label">Sitios creados</div>
          <div class="kpi-value">{{ stats()!.websites.total }}</div>
          <div class="kpi-sub">{{ stats()!.websites.published }} publicados · {{ stats()!.websites.draft }} borradores</div>
        </div>
        <div class="surface-card kpi-card">
          <div class="kpi-label">Leads capturados</div>
          <div class="kpi-value">{{ stats()!.leads.total }}</div>
          <div class="kpi-sub">{{ stats()!.leads.new }} nuevos pendientes</div>
        </div>
        <div class="surface-card kpi-card">
          <div class="kpi-label">Almacenamiento usado</div>
          <div class="kpi-value">{{ stats()!.storage.usedMb }} MB</div>
          <div class="kpi-sub">de {{ stats()!.storage.limitMb }} MB disponibles</div>
        </div>
        <div class="surface-card kpi-card">
          <div class="kpi-label">Plan {{ stats()!.subscription.planDisplayName }}</div>
          <div class="kpi-value">{{ stats()!.aiUsage.creditsUsed }} / {{ stats()!.aiUsage.creditsLimit }}</div>
          <div class="kpi-sub">Generaciones Laby AI usadas este mes</div>
        </div>
      </div>

      <div class="dashboard-cols">
        <section class="surface-card">
          <div class="section-head">
            <h2>Tus sitios web</h2>
            <p-button label="Ver todos" [text]="true" size="small" (onClick)="go('/sites')" />
          </div>
          <div class="sites-mini-list">
            @for (site of websites(); track site.id) {
              <div class="site-mini-row">
                <div>
                  <div class="site-name">{{ site.name }}</div>
                  <div class="site-url">{{ site.publishedUrl || (site.slug + '.buildy.local (borrador)') }}</div>
                </div>
                <div class="site-row-actions">
                  <p-tag
                    [value]="site.status === 'published' ? 'Publicado' : 'Borrador'"
                    [severity]="site.status === 'published' ? 'success' : 'secondary'"
                  />
                  <p-button
                    label="Editar"
                    icon="pi pi-pencil"
                    size="small"
                    [outlined]="true"
                    (onClick)="go('/builder/' + site.id)"
                  />
                </div>
              </div>
            } @empty {
              <p class="empty-note">Aún no has creado ningún sitio. Inicia con una plantilla o Laby AI.</p>
            }
          </div>
        </section>

        <section class="surface-card">
          <h2>Cuotas del plan</h2>
          <div class="quota-list">
            <div class="quota-item">
              <div class="quota-row">
                <span>Sitios web</span>
                <span>{{ stats()!.subscription.usage.websites.current }} / {{ stats()!.subscription.usage.websites.limit }}</span>
              </div>
              <p-progressbar [value]="stats()!.subscription.usage.websites.percentage" [showValue]="false" />
            </div>
            <div class="quota-item">
              <div class="quota-row">
                <span>Almacenamiento</span>
                <span>{{ stats()!.subscription.usage.storage.current }} / {{ stats()!.subscription.usage.storage.limit }} MB</span>
              </div>
              <p-progressbar [value]="stats()!.subscription.usage.storage.percentage" [showValue]="false" />
            </div>
            <div class="quota-item">
              <div class="quota-row">
                <span>Leads mensuales</span>
                <span>{{ stats()!.subscription.usage.leads.current }} / {{ stats()!.subscription.usage.leads.limit }}</span>
              </div>
              <p-progressbar [value]="stats()!.subscription.usage.leads.percentage" [showValue]="false" />
            </div>
            <div class="quota-item">
              <div class="quota-row">
                <span>Créditos Laby AI</span>
                <span>{{ stats()!.subscription.usage.aiCredits.current }} / {{ stats()!.subscription.usage.aiCredits.limit }}</span>
              </div>
              <p-progressbar [value]="stats()!.subscription.usage.aiCredits.percentage" [showValue]="false" />
            </div>
          </div>
        </section>
      </div>
    }
  `,
  styles: [`
    .header-actions { display: flex; gap: 0.65rem; flex-wrap: wrap; }
    .kpi-grid {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(220px, 1fr));
      gap: 1rem;
      margin-bottom: 1.5rem;
    }
    .kpi-label { font-size: 0.85rem; color: #64748b; }
    .kpi-value { font-size: 1.85rem; font-weight: 800; margin: 0.25rem 0; }
    .kpi-sub { font-size: 0.8rem; color: #64748b; }
    .dashboard-cols {
      display: grid;
      grid-template-columns: 1.4fr 1fr;
      gap: 1.25rem;
    }
    .section-head {
      display: flex;
      justify-content: space-between;
      align-items: center;
      margin-bottom: 0.75rem;
    }
    .section-head h2, section h2 { margin: 0 0 0.75rem; font-size: 1.1rem; }
    .section-head h2 { margin-bottom: 0; }
    .sites-mini-list { display: flex; flex-direction: column; gap: 0.75rem; }
    .site-mini-row {
      display: flex;
      justify-content: space-between;
      align-items: center;
      gap: 1rem;
      padding: 0.75rem;
      border: 1px solid #e2e8f0;
      border-radius: 0.625rem;
    }
    .site-name { font-weight: 600; }
    .site-url { font-size: 0.8rem; color: #64748b; }
    .site-row-actions { display: flex; align-items: center; gap: 0.5rem; }
    .quota-list { display: flex; flex-direction: column; gap: 1rem; }
    .quota-row { display: flex; justify-content: space-between; font-size: 0.875rem; margin-bottom: 0.35rem; }
    .empty-note { color: #64748b; font-size: 0.9rem; }
    @media (max-width: 900px) {
      .dashboard-cols { grid-template-columns: 1fr; }
    }
  `]
})
export class DashboardComponent implements OnInit {
  private readonly api = inject(BuildyApiService);
  private readonly router = inject(Router);

  readonly stats = signal<DashboardStatsDto | null>(null);
  readonly websites = signal<WebsiteDto[]>([]);

  ngOnInit(): void {
    this.api.getDashboardStats().subscribe(s => this.stats.set(s));
    this.api.getWebsites().subscribe(res => this.websites.set(res.items));
  }

  go(path: string): void {
    this.router.navigate([path]);
  }
}
