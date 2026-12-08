/**
 * Site Settings (Tareas 10, 11, 12)
 * Covers Subdomain/Publish, Custom Domains + DNS/HTTPS, Media (Blobs),
 * Forms & Leads, WhatsApp Config, and SEO (metadata + warnings + sitemap.xml + robots.txt).
 */

import { Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { TextareaModule } from 'primeng/textarea';
import { TabsModule } from 'primeng/tabs';
import { TagModule } from 'primeng/tag';
import { TableModule } from 'primeng/table';
import { CheckboxModule } from 'primeng/checkbox';
import { MessageModule } from 'primeng/message';
import { MessageService } from 'primeng/api';
import { BuildyApiService } from '../../../core/services/buildy-api.service';
import { AuthService } from '../../../core/auth/auth.service';
import {
  DomainVerificationResultDto,
  LeadDto,
  MediaFileDto,
  PERMISSIONS,
  PageDto,
  WebsiteDto,
  WhatsAppConfigDto
} from '../../../core/models';
import { validateMediaFile } from '../../../core/utils/sanitizer.util';
import {
  PageSeoDraft,
  SEO_LIMITS,
  SeoWarning,
  analyzeSeo,
  draftFromPage,
  hasBlockingErrors,
  keywordsToList,
  normalizeSlug
} from '../../../core/utils/seo-warnings';

@Component({
  selector: 'app-site-settings',
  standalone: true,
  imports: [
    FormsModule,
    ButtonModule,
    InputTextModule,
    TextareaModule,
    TabsModule,
    TagModule,
    TableModule,
    CheckboxModule,
    MessageModule
  ],
  template: `
    @if (website()) {
      <div class="page-header">
        <div>
          <h1 class="page-title">Configuración · {{ website()!.name }}</h1>
          <p class="page-subtitle">Publicación, dominio propio, medios, formularios/leads, WhatsApp y SEO</p>
        </div>
        <div class="header-actions">
          <p-button label="Abrir Constructor" icon="pi pi-pencil" [outlined]="true" (onClick)="goBuilder()" />
          @if (website()!.status === 'published') {
            <p-button label="Despublicar" severity="warn" (onClick)="unpublish()" />
          } @else {
            <p-button label="Publicar sitio" icon="pi pi-globe" severity="success" (onClick)="publish()" />
          }
        </div>
      </div>

      <p-tabs value="0">
        <p-tablist>
          <p-tab value="0">Publicación y Dominios</p-tab>
          <p-tab value="1">Medios ({{ media().length }})</p-tab>
          <p-tab value="2">Leads ({{ leads().length }})</p-tab>
          <p-tab value="3">WhatsApp</p-tab>
          <p-tab value="4">SEO y Sitemap</p-tab>
        </p-tablist>

        <p-tabpanels>
          <p-tabpanel value="0">
            <div class="settings-grid">
              <section class="surface-card">
                <h2>Subdominio gratuito</h2>
                <p class="muted">Tu sitio se publica en <strong>{{ website()!.slug }}.buildy.local</strong></p>
                <div class="status-row">
                  <span>Estado:</span>
                  <p-tag [value]="website()!.status" [severity]="website()!.status === 'published' ? 'success' : 'secondary'" />
                </div>
                @if (website()!.publishedUrl) {
                  <p>URL pública: <a [href]="'/w/' + website()!.slug">{{ website()!.publishedUrl }}</a></p>
                }
              </section>

              <section class="surface-card">
                <h2>Dominio propio y HTTPS</h2>
                @if (!canManageDomains()) {
                  <p-message severity="info">Tu rol actual no tiene permiso domains.manage.</p-message>
                } @else {
                  <div class="domain-row">
                    <input pInputText [(ngModel)]="customDomainInput" placeholder="www.tunegocio.com" />
                    <p-button label="Conectar" (onClick)="connectDomain()" [disabled]="!customDomainInput.trim()" />
                  </div>
                  @if (website()!.customDomain) {
                    <div class="dns-box">
                      <div><strong>Dominio:</strong> {{ website()!.customDomain }}</div>
                      <div><strong>Estado DNS:</strong> <p-tag [value]="website()!.customDomainStatus || 'pending'" /></div>
                      <div><strong>SSL/HTTPS:</strong> <p-tag [value]="website()!.sslStatus || 'pending'" severity="info" /></div>
                      @if (domainVerification()) {
                        <div class="dns-record">
                          Agrega un registro <code>{{ domainVerification()!.verificationRecord.type }}</code>:
                          <code>{{ domainVerification()!.verificationRecord.name }}</code> =
                          <code>{{ domainVerification()!.verificationRecord.value }}</code>
                        </div>
                      }
                      <p-button label="Verificar DNS ahora" icon="pi pi-check-circle" size="small" (onClick)="verifyDomain()" />
                    </div>
                  }
                }
              </section>
            </div>
          </p-tabpanel>

          <p-tabpanel value="1">
            <section class="surface-card">
              <div class="upload-bar">
                <div>
                  <h2>Biblioteca de Medios (Azure Blob Storage)</h2>
                  <p class="muted">Formatos permitidos: JPG, PNG, WebP, GIF · Máximo 5 MB</p>
                </div>
                <label class="upload-btn">
                  <i class="pi pi-upload"></i> Subir imagen
                  <input type="file" accept="image/jpeg,image/png,image/webp,image/gif" (change)="onFileSelected($event)" hidden />
                </label>
              </div>
              <div class="media-grid">
                @for (item of media(); track item.id) {
                  <div class="media-card">
                    <img [src]="item.thumbnailUrl || item.url" [alt]="item.alt || item.originalName" />
                    <div class="media-info">
                      <div class="media-name">{{ item.originalName }}</div>
                      <div class="media-meta">{{ (item.size / 1024).toFixed(0) }} KB · {{ item.mimeType }}</div>
                      <p-button icon="pi pi-trash" severity="danger" [text]="true" size="small" (onClick)="deleteMedia(item)" />
                    </div>
                  </div>
                }
              </div>
            </section>
          </p-tabpanel>

          <p-tabpanel value="2">
            <section class="surface-card">
              <h2>Leads capturados del sitio</h2>
              <p-table [value]="leads()">
                <ng-template #header>
                  <tr>
                    <th>Fecha</th>
                    <th>Origen</th>
                    <th>Datos</th>
                    <th>Estado</th>
                  </tr>
                </ng-template>
                <ng-template #body let-lead>
                  <tr>
                    <td>{{ lead.createdAt.slice(0, 10) }}</td>
                    <td><p-tag [value]="lead.source" severity="info" /></td>
                    <td>{{ formatLeadData(lead.data) }}</td>
                    <td><p-tag [value]="lead.status" severity="success" /></td>
                  </tr>
                </ng-template>
              </p-table>
            </section>
          </p-tabpanel>

          <p-tabpanel value="3">
            @if (whatsapp()) {
              <section class="surface-card wa-panel">
                <h2>Botón de WhatsApp del negocio</h2>
                <div class="field">
                  <label>Número WhatsApp (con código de país)</label>
                  <input pInputText [(ngModel)]="whatsapp()!.phoneNumber" placeholder="51999123456" />
                </div>
                <div class="field">
                  <label>Mensaje prellenado</label>
                  <input pInputText [(ngModel)]="whatsapp()!.defaultMessage" />
                </div>
                <div class="field">
                  <label>Texto del botón</label>
                  <input pInputText [(ngModel)]="whatsapp()!.buttonText" />
                </div>
                <label class="check-row">
                  <p-checkbox [(ngModel)]="whatsapp()!.isActive" [binary]="true" />
                  <span>Mostrar botón flotante de WhatsApp en el sitio publicado</span>
                </label>
                <p-button label="Guardar WhatsApp" icon="pi pi-check" (onClick)="saveWhatsApp()" />
              </section>
            }
          </p-tabpanel>

          <p-tabpanel value="4">
            <div class="seo-layout">
              <section class="surface-card">
                <h2>Diagnóstico y Advertencias SEO ({{ seoWarnings().length }})</h2>
                @for (w of seoWarnings(); track $index) {
                  <p-message [severity]="messageSeverity(w.severity)" styleClass="mb-2 w-full">{{ w.pageTitle }}: {{ w.message }}</p-message>
                } @empty {
                  <p-message severity="success">Todas las páginas tienen metadatos SEO válidos.</p-message>
                }
                <p class="hint">Los cambios de SEO se ven en el sitio público después de volver a publicar.</p>

                <h3 class="mt-4">SEO por página</h3>
                @for (page of pages(); track page.id) {
                  @let draft = seoDraft(page);
                  <div class="seo-page-card">
                    <div class="seo-page-head">
                      <strong>{{ page.title }}</strong>
                      <span>{{ page.isHome ? '/' : '/' + page.slug }}</span>
                    </div>
                    @if (!page.isHome) {
                      <div class="field">
                        <label [for]="'slug-' + page.id">URL de la página</label>
                        <input pInputText [id]="'slug-' + page.id" [ngModel]="draft.slug" (ngModelChange)="patchSeoDraft(page, { slug: $event })" maxlength="63" />
                      </div>
                    }
                    <div class="field">
                      <label [for]="'seo-title-' + page.id">Título SEO <small>({{ draft.seoTitle.length }}/{{ limits.recommendedTitleMax }})</small></label>
                      <input pInputText [id]="'seo-title-' + page.id" [ngModel]="draft.seoTitle" (ngModelChange)="patchSeoDraft(page, { seoTitle: $event })" [maxlength]="limits.maxTitle" />
                    </div>
                    <div class="field">
                      <label [for]="'seo-desc-' + page.id">Meta descripción <small>({{ draft.seoDescription.length }}/{{ limits.recommendedDescriptionMax }})</small></label>
                      <textarea pTextarea [id]="'seo-desc-' + page.id" [ngModel]="draft.seoDescription" (ngModelChange)="patchSeoDraft(page, { seoDescription: $event })" rows="2" [maxlength]="limits.maxDescription"></textarea>
                    </div>
                    <div class="field">
                      <label [for]="'seo-kw-' + page.id">Palabras clave (separadas por coma)</label>
                      <input pInputText [id]="'seo-kw-' + page.id" [ngModel]="draft.keywords" (ngModelChange)="patchSeoDraft(page, { keywords: $event })" [maxlength]="limits.maxKeywords" />
                    </div>
                    <div class="field">
                      <label [for]="'seo-og-' + page.id">Imagen para redes sociales (https o ruta del sitio)</label>
                      <input pInputText [id]="'seo-og-' + page.id" [ngModel]="draft.ogImageUrl" (ngModelChange)="patchSeoDraft(page, { ogImageUrl: $event })" maxlength="500" />
                    </div>
                    <label class="check-row">
                      <p-checkbox [ngModel]="draft.noIndex" (ngModelChange)="patchSeoDraft(page, { noIndex: $event })" [binary]="true" />
                      <span>Ocultar de buscadores (noindex)</span>
                    </label>
                    @for (w of pageWarnings(page.id); track $index) {
                      <small class="seo-inline" [class.seo-error]="w.severity === 'error'">{{ w.message }}</small>
                    }
                    <p-button
                      label="Guardar SEO de página"
                      size="small"
                      [disabled]="seoSaving() === page.id || pageHasErrors(page.id)"
                      (onClick)="savePageSeo(page)" />
                  </div>
                }
              </section>

              <section class="surface-card">
                <h2>Archivos SEO generados</h2>
                <h3>sitemap.xml</h3>
                <pre class="code-preview">{{ sitemapXml() }}</pre>
                <h3>robots.txt</h3>
                <pre class="code-preview">{{ robotsTxt() }}</pre>
              </section>
            </div>
          </p-tabpanel>
        </p-tabpanels>
      </p-tabs>
    }
  `,
  styles: [`
    .header-actions { display: flex; gap: 0.65rem; }
    .settings-grid, .seo-layout { display: grid; grid-template-columns: 1fr 1fr; gap: 1.25rem; }
    h2 { margin: 0 0 0.75rem; font-size: 1.1rem; }
    h3 { margin: 1rem 0 0.5rem; font-size: 0.95rem; }
    .muted { color: #64748b; font-size: 0.875rem; }
    .status-row { display: flex; align-items: center; gap: 0.5rem; margin: 0.75rem 0; }
    .domain-row { display: flex; gap: 0.5rem; margin-bottom: 1rem; }
    .domain-row input { flex: 1; }
    .dns-box { display: flex; flex-direction: column; gap: 0.5rem; padding: 0.85rem; background: #f8fafc; border-radius: 0.5rem; }
    .dns-record { font-size: 0.82rem; word-break: break-all; }
    .upload-bar { display: flex; justify-content: space-between; align-items: center; flex-wrap: wrap; gap: 1rem; margin-bottom: 1rem; }
    .upload-btn {
      display: inline-flex;
      align-items: center;
      gap: 0.45rem;
      padding: 0.55rem 1rem;
      border-radius: 0.5rem;
      background: #4f46e5;
      color: #fff;
      font-weight: 600;
      cursor: pointer;
    }
    .media-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(200px, 1fr)); gap: 1rem; }
    .media-card { border: 1px solid #e2e8f0; border-radius: 0.5rem; overflow: hidden; }
    .media-card img { width: 100%; height: 130px; object-fit: cover; display: block; }
    .media-info { padding: 0.65rem; }
    .media-name { font-weight: 600; font-size: 0.85rem; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .media-meta { font-size: 0.75rem; color: #64748b; }
    .wa-panel { max-width: 560px; display: flex; flex-direction: column; gap: 0.9rem; }
    .field { display: flex; flex-direction: column; gap: 0.3rem; }
    .field label { font-size: 0.82rem; font-weight: 600; }
    .check-row { display: flex; align-items: center; gap: 0.5rem; font-size: 0.875rem; cursor: pointer; }
    .seo-page-card { border: 1px solid #e2e8f0; border-radius: 0.5rem; padding: 0.85rem; display: flex; flex-direction: column; gap: 0.65rem; margin-bottom: 0.75rem; }
    .seo-page-head { display: flex; justify-content: space-between; font-size: 0.9rem; }
    .seo-inline { font-size: 0.78rem; color: #b45309; }
    .seo-inline.seo-error { color: #b91c1c; font-weight: 600; }
    .hint { font-size: 0.8rem; color: #64748b; margin: 0.5rem 0 0; }
    .code-preview { background: #0f172a; color: #e2e8f0; padding: 0.85rem; border-radius: 0.5rem; font-size: 0.78rem; overflow-x: auto; }
    .mb-2 { margin-bottom: 0.5rem; display: block; }
    .w-full { width: 100%; }
    @media (max-width: 900px) {
      .settings-grid, .seo-layout { grid-template-columns: 1fr; }
    }
  `]
})
export class SiteSettingsComponent implements OnInit {
  private readonly api = inject(BuildyApiService);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly msg = inject(MessageService);

  readonly siteId = input.required<string>();
  readonly website = signal<WebsiteDto | null>(null);
  readonly pages = signal<PageDto[]>([]);
  readonly media = signal<MediaFileDto[]>([]);
  readonly leads = signal<LeadDto[]>([]);
  readonly whatsapp = signal<WhatsAppConfigDto | null>(null);
  readonly domainVerification = signal<DomainVerificationResultDto | null>(null);

  customDomainInput = '';

  readonly canManageDomains = computed(() => this.auth.hasPermission(PERMISSIONS.DOMAINS_MANAGE));
  readonly limits = SEO_LIMITS;
  /** Unsaved SEO edits by page id; warnings follow them while typing. */
  readonly seoDrafts = signal<Record<string, PageSeoDraft>>({});
  readonly seoSaving = signal<string | null>(null);
  readonly seoWarnings = computed(() => analyzeSeo(this.pages(), this.seoDrafts()));

  /** Primary host: verified custom domain, otherwise the free subdomain (same as the API). */
  private readonly primaryBaseUrl = computed(() => {
    const site = this.website();
    if (!site) return '';
    if (site.customDomain && site.customDomainStatus === 'verified') return `https://${site.customDomain}`;
    if (site.publishedUrl) return site.publishedUrl.replace(/\/+$/, '');
    return `https://${site.slug}.buildy.local`;
  });

  /** Preview of the sitemap.xml the API serves for the published site (indexable pages only). */
  readonly sitemapXml = computed(() => {
    const baseUrl = this.primaryBaseUrl();
    if (!baseUrl) return '';
    const urls = this.pages()
      .filter(p => !p.seo?.noIndex)
      .map(p => `  <url><loc>${baseUrl}/${p.isHome ? '' : p.slug}</loc></url>`)
      .join('\n');
    return `<?xml version="1.0" encoding="UTF-8"?>\n<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">\n${urls}\n</urlset>`;
  });

  readonly robotsTxt = computed(() => {
    const baseUrl = this.primaryBaseUrl();
    if (!baseUrl) return '';
    return `User-agent: *\nAllow: /\nDisallow: /api/\n\nSitemap: ${baseUrl}/sitemap.xml`;
  });

  seoDraft(page: PageDto): PageSeoDraft {
    return this.seoDrafts()[page.id] ?? draftFromPage(page);
  }

  patchSeoDraft(page: PageDto, patch: Partial<PageSeoDraft>): void {
    this.seoDrafts.update(drafts => ({ ...drafts, [page.id]: { ...this.seoDraft(page), ...patch } }));
  }

  pageWarnings(pageId: string): SeoWarning[] {
    return this.seoWarnings().filter(w => w.pageId === pageId);
  }

  pageHasErrors(pageId: string): boolean {
    return hasBlockingErrors(this.seoWarnings(), pageId);
  }

  messageSeverity(severity: SeoWarning['severity']): 'error' | 'warn' | 'info' {
    return severity === 'warning' ? 'warn' : severity;
  }

  ngOnInit(): void {
    const id = this.siteId();
    this.api.getWebsite(id).subscribe(w => {
      this.website.set(w);
      this.customDomainInput = w.customDomain ?? '';
    });
    this.api.getPages(id).subscribe(res => this.pages.set(res.items));
    this.api.getMedia(id).subscribe(res => this.media.set(res.items));
    this.api.getLeads(id).subscribe(res => this.leads.set(res.items));
    this.api.getWhatsAppConfig(id).subscribe(wa => this.whatsapp.set(wa));
  }

  goBuilder(): void {
    this.router.navigate(['/builder', this.siteId()]);
  }

  publish(): void {
    this.api.publishWebsite(this.siteId()).subscribe(w => {
      this.website.set(w);
      this.msg.add({ severity: 'success', summary: 'Publicado', detail: w.publishedUrl });
    });
  }

  unpublish(): void {
    this.api.unpublishWebsite(this.siteId()).subscribe(w => {
      this.website.set(w);
      this.msg.add({ severity: 'info', summary: 'Despublicado', detail: 'El sitio está en borrador.' });
    });
  }

  connectDomain(): void {
    this.api.connectDomain(this.siteId(), { customDomain: this.customDomainInput }).subscribe(res => {
      this.domainVerification.set(res);
      this.api.getWebsite(this.siteId()).subscribe(w => this.website.set(w));
      this.msg.add({ severity: 'info', summary: 'Dominio conectado', detail: 'Configura el registro DNS para verificarlo.' });
    });
  }

  verifyDomain(): void {
    this.api.verifyDomain(this.siteId()).subscribe(res => {
      this.domainVerification.set(res);
      this.api.getWebsite(this.siteId()).subscribe(w => this.website.set(w));
      this.msg.add({ severity: 'success', summary: 'Dominio verificado', detail: 'HTTPS activo.' });
    });
  }

  onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    const err = validateMediaFile(file);
    if (err) {
      this.msg.add({ severity: 'error', summary: 'Archivo inválido', detail: err });
      return;
    }
    this.api.uploadMedia(file, this.siteId()).subscribe(uploaded => {
      this.media.update(list => [uploaded, ...list]);
      this.msg.add({ severity: 'success', summary: 'Imagen subida', detail: uploaded.originalName });
    });
  }

  deleteMedia(item: MediaFileDto): void {
    this.api.deleteMedia(item.id).subscribe(() => {
      this.media.update(list => list.filter(m => m.id !== item.id));
    });
  }

  saveWhatsApp(): void {
    const wa = this.whatsapp();
    if (!wa) return;
    this.api
      .updateWhatsAppConfig(this.siteId(), {
        phoneNumber: wa.phoneNumber,
        defaultMessage: wa.defaultMessage,
        buttonText: wa.buttonText,
        isActive: wa.isActive
      })
      .subscribe(updated => {
        this.whatsapp.set(updated);
        this.msg.add({ severity: 'success', summary: 'WhatsApp guardado', detail: 'Botón actualizado.' });
      });
  }

  savePageSeo(page: PageDto): void {
    if (this.pageHasErrors(page.id)) {
      return;
    }

    const draft = this.seoDraft(page);
    this.seoSaving.set(page.id);
    this.api
      .updatePage(page.id, {
        ...(page.isHome ? {} : { slug: normalizeSlug(draft.slug) }),
        seo: {
          title: draft.seoTitle.trim(),
          description: draft.seoDescription.trim(),
          keywords: keywordsToList(draft.keywords),
          noIndex: draft.noIndex,
          ogImageUrl: draft.ogImageUrl.trim()
        }
      })
      .subscribe({
        next: updated => {
          this.pages.update(list => list.map(p => (p.id === updated.id ? updated : p)));
          this.seoDrafts.update(({ [page.id]: _saved, ...rest }) => rest);
          this.seoSaving.set(null);
          this.msg.add({ severity: 'success', summary: 'SEO actualizado', detail: `${updated.title}. Publica de nuevo para verlo en el sitio.` });
        },
        error: () => this.seoSaving.set(null)
      });
  }

  formatLeadData(data: Record<string, unknown>): string {
    return Object.entries(data)
      .map(([k, v]) => `${k}: ${String(v)}`)
      .join(' · ');
  }
}
