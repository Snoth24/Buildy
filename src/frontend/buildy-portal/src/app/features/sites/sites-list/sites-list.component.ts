import { Component, OnInit, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { TagModule } from 'primeng/tag';
import { ConfirmationService, MessageService } from 'primeng/api';
import { BuildyApiService } from '../../../core/services/buildy-api.service';
import { AuthService } from '../../../core/auth/auth.service';
import { PERMISSIONS, WebsiteDto } from '../../../core/models';

@Component({
  selector: 'app-sites-list',
  standalone: true,
  imports: [ButtonModule, TagModule],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Mis Sitios Web</h1>
        <p class="page-subtitle">Administra borradores, publicaciones, dominios y leads de tu negocio</p>
      </div>
      <div class="actions">
        <p-button label="Crear con Laby AI" icon="pi pi-sparkles" severity="help" [outlined]="true" (onClick)="go('/sites/create-ai')" />
        <p-button label="Nuevo sitio" icon="pi pi-plus" (onClick)="go('/sites/create')" />
      </div>
    </div>

    <div class="sites-grid">
      @for (site of websites(); track site.id) {
        <article class="surface-card site-card">
          <div class="site-head">
            <div>
              <h2>{{ site.name }}</h2>
              <div class="site-slug">{{ site.slug }}.buildy.local</div>
            </div>
            <p-tag
              [value]="site.status === 'published' ? 'Publicado' : site.status === 'unpublished' ? 'Despublicado' : 'Borrador'"
              [severity]="site.status === 'published' ? 'success' : 'secondary'"
            />
          </div>

          <p class="site-desc">{{ site.description || 'Sin descripción' }}</p>

          <div class="site-meta">
            <span><i class="pi pi-file"></i> {{ site.pagesCount ?? site.pages.length }} página(s)</span>
            @if (site.customDomain) {
              <span><i class="pi pi-globe"></i> {{ site.customDomain }} ({{ site.customDomainStatus }})</span>
            }
          </div>

          <div class="card-actions">
            <p-button label="Constructor" icon="pi pi-pencil" size="small" (onClick)="go('/builder/' + site.id)" />
            <p-button label="Configurar" icon="pi pi-cog" size="small" severity="secondary" [outlined]="true" (onClick)="go('/sites/' + site.id + '/settings')" />
            <p-button label="Ver" icon="pi pi-external-link" size="small" severity="secondary" [text]="true" (onClick)="go('/w/' + site.slug)" />
            @if (canPublish()) {
              @if (site.status === 'published') {
                <p-button label="Despublicar" size="small" severity="warn" [text]="true" (onClick)="unpublish(site)" />
              } @else {
                <p-button label="Publicar" size="small" severity="success" [text]="true" (onClick)="publish(site)" />
              }
            }
            <p-button icon="pi pi-copy" size="small" severity="secondary" [text]="true" title="Duplicar" (onClick)="duplicate(site)" />
            @if (canDelete()) {
              <p-button icon="pi pi-trash" size="small" severity="danger" [text]="true" title="Eliminar" (onClick)="confirmDelete(site)" />
            }
          </div>
        </article>
      } @empty {
        <div class="surface-card empty-box">
          <p>Todavía no tienes sitios web creados.</p>
          <p-button label="Elegir una plantilla" icon="pi pi-th-large" (onClick)="go('/sites/create')" />
        </div>
      }
    </div>
  `,
  styles: [`
    .actions { display: flex; gap: 0.65rem; flex-wrap: wrap; }
    .sites-grid {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(340px, 1fr));
      gap: 1.25rem;
    }
    .site-card { display: flex; flex-direction: column; gap: 0.85rem; }
    .site-head { display: flex; justify-content: space-between; align-items: flex-start; gap: 0.75rem; }
    .site-head h2 { margin: 0; font-size: 1.15rem; }
    .site-slug { font-size: 0.82rem; color: #4f46e5; margin-top: 0.15rem; }
    .site-desc { margin: 0; color: #475569; font-size: 0.9rem; min-height: 2.4em; }
    .site-meta { display: flex; flex-wrap: wrap; gap: 1rem; font-size: 0.82rem; color: #64748b; }
    .site-meta i { margin-right: 0.25rem; }
    .card-actions { display: flex; flex-wrap: wrap; gap: 0.4rem; padding-top: 0.5rem; border-top: 1px solid #f1f5f9; }
    .empty-box { text-align: center; padding: 2.5rem; }
  `]
})
export class SitesListComponent implements OnInit {
  private readonly api = inject(BuildyApiService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly msg = inject(MessageService);
  private readonly confirm = inject(ConfirmationService);

  readonly websites = signal<WebsiteDto[]>([]);

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.api.getWebsites().subscribe(res => this.websites.set(res.items));
  }

  canPublish(): boolean {
    return this.auth.hasPermission(PERMISSIONS.SITES_PUBLISH);
  }

  canDelete(): boolean {
    return this.auth.hasPermission(PERMISSIONS.SITES_DELETE);
  }

  go(path: string): void {
    this.router.navigate([path]);
  }

  publish(site: WebsiteDto): void {
    this.api.publishWebsite(site.id).subscribe(updated => {
      this.websites.update(list => list.map(w => (w.id === updated.id ? updated : w)));
      this.msg.add({ severity: 'success', summary: 'Sitio publicado', detail: `Disponible en ${updated.publishedUrl}` });
    });
  }

  unpublish(site: WebsiteDto): void {
    this.api.unpublishWebsite(site.id).subscribe(updated => {
      this.websites.update(list => list.map(w => (w.id === updated.id ? updated : w)));
      this.msg.add({ severity: 'info', summary: 'Sitio despublicado', detail: `${updated.name} volvió a borrador.` });
    });
  }

  duplicate(site: WebsiteDto): void {
    const suffix = Date.now().toString().slice(-4);
    this.api
      .cloneWebsite(site.id, {
        name: `${site.name} (Copia)`,
        slug: `${site.slug}-${suffix}`
      })
      .subscribe(created => {
        this.websites.update(list => [created, ...list]);
        this.msg.add({ severity: 'success', summary: 'Sitio duplicado', detail: `Se creó ${created.name}.` });
      });
  }

  confirmDelete(site: WebsiteDto): void {
    this.confirm.confirm({
      message: `¿Seguro que deseas eliminar "${site.name}"?`,
      header: 'Confirmar eliminación',
      icon: 'pi pi-exclamation-triangle',
      accept: () => {
        this.api.deleteWebsite(site.id).subscribe(() => {
          this.websites.update(list => list.filter(w => w.id !== site.id));
          this.msg.add({ severity: 'success', summary: 'Eliminado', detail: 'Sitio eliminado.' });
        });
      }
    });
  }
}
