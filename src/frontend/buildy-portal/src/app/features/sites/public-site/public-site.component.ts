/**
 * Public / Published Website Renderer (/w/:slug)
 * Displays published pages, handles interactive form submissions (Lead capture),
 * and renders the floating WhatsApp CTA.
 */

import { Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MessageService } from 'primeng/api';
import { BuildyApiService } from '../../../core/services/buildy-api.service';
import { PageDto, WebsiteDto, WhatsAppConfigDto } from '../../../core/models';
import { PublicFormSubmitEvent, SectionRendererComponent } from '../../../shared/section-renderer/section-renderer.component';
import { buildWhatsAppLink } from '../../../core/utils/sanitizer.util';

@Component({
  selector: 'app-public-site',
  standalone: true,
  imports: [RouterLink, SectionRendererComponent],
  template: `
    @if (website()) {
      <div class="pub-shell">
        <header class="pub-nav">
          <div class="pub-nav-inner">
            <strong class="pub-brand">{{ website()!.name }}</strong>
            <nav class="pub-links">
              @for (p of pages(); track p.id) {
                <button
                  type="button"
                  class="pub-link"
                  [class.active]="activePage()?.id === p.id"
                  (click)="activePageId.set(p.id)"
                >
                  {{ p.title }}
                </button>
              }
            </nav>
            <a [routerLink]="['/builder', website()!.id]" class="back-editor">Volver al editor</a>
          </div>
        </header>

        @if (activePage()) {
          <main>
            @for (sec of activePage()!.sections; track sec.id) {
              @if (sec.isVisible) {
                <app-section-renderer
                  [section]="sec"
                  [whatsappConfig]="whatsapp()"
                  (formSubmitted)="onLeadSubmitted($event)"
                />
              }
            }
          </main>
        }

        @if (whatsapp()?.isActive && whatsapp()?.phoneNumber) {
          <a
            class="floating-wa"
            [href]="waUrl()"
            target="_blank"
            rel="noopener noreferrer"
          >
            <i class="pi pi-whatsapp"></i>
            <span>{{ whatsapp()!.buttonText || 'WhatsApp' }}</span>
          </a>
        }
      </div>
    } @else {
      <div class="not-found">
        <h1>Sitio no encontrado</h1>
        <a routerLink="/sites">Volver a Mis Sitios</a>
      </div>
    }
  `,
  styles: [`
    .pub-shell { min-height: 100vh; background: #fff; }
    .pub-nav { background: #fff; border-bottom: 1px solid #e2e8f0; position: sticky; top: 0; z-index: 20; }
    .pub-nav-inner {
      max-width: 1100px;
      margin: 0 auto;
      padding: 0.85rem 1.25rem;
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 1rem;
    }
    .pub-brand { font-size: 1.15rem; }
    .pub-links { display: flex; gap: 0.5rem; flex-wrap: wrap; }
    .pub-link {
      background: none;
      border: none;
      padding: 0.4rem 0.75rem;
      border-radius: 0.375rem;
      cursor: pointer;
      font-family: inherit;
      font-weight: 500;
    }
    .pub-link.active { background: #eef2ff; color: #4f46e5; font-weight: 600; }
    .back-editor { font-size: 0.82rem; color: #64748b; text-decoration: none; }
    .floating-wa {
      position: fixed;
      right: 1.25rem;
      bottom: 1.25rem;
      display: inline-flex;
      align-items: center;
      gap: 0.5rem;
      padding: 0.75rem 1.2rem;
      border-radius: 999px;
      background: #16a34a;
      color: #fff;
      font-weight: 700;
      text-decoration: none;
      box-shadow: 0 8px 20px rgba(22, 163, 74, 0.35);
      z-index: 30;
    }
    .not-found { text-align: center; padding: 4rem 1.5rem; }
  `]
})
export class PublicSiteComponent implements OnInit {
  private readonly api = inject(BuildyApiService);
  private readonly msg = inject(MessageService);

  readonly slug = input.required<string>();
  readonly website = signal<WebsiteDto | null>(null);
  readonly pages = signal<PageDto[]>([]);
  readonly activePageId = signal<string | null>(null);
  readonly whatsapp = signal<WhatsAppConfigDto | null>(null);

  readonly activePage = computed(
    () => this.pages().find(p => p.id === this.activePageId()) ?? this.pages()[0] ?? null
  );

  readonly waUrl = computed(() => {
    const wa = this.whatsapp();
    return wa ? buildWhatsAppLink(wa.phoneNumber, wa.defaultMessage) : '#';
  });

  ngOnInit(): void {
    this.api.getWebsite(this.slug()).subscribe({
      next: site => {
        this.website.set(site);
        this.api.getPages(site.id).subscribe(res => {
          this.pages.set(res.items);
          const home = res.items.find(p => p.isHome) ?? res.items[0];
          if (home) this.activePageId.set(home.id);
        });
        this.api.getWhatsAppConfig(site.id).subscribe(wa => this.whatsapp.set(wa));
      }
    });
  }

  onLeadSubmitted(event: PublicFormSubmitEvent): void {
    const site = this.website();
    const page = this.activePage();
    if (!site) return;
    this.api
      .submitPublicLead({
        websiteId: site.id,
        pageId: page?.id,
        formId: event.sectionId,
        data: event.data,
        source: 'form'
      })
      .subscribe(() => {
        this.msg.add({ severity: 'success', summary: 'Lead registrado', detail: 'Tu solicitud fue enviada.' });
      });
  }
}
