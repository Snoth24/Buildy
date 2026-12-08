/**
 * Crear con Laby AI (Tarea 13 - parte B)
 * Calls POST /api/ai/site-drafts, lets user inspect & edit pages, texts, SEO, and colors,
 * and creates the site ONLY upon explicit approval via POST /api/sites/from-ai-proposal.
 */

import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { TextareaModule } from 'primeng/textarea';
import { SelectModule } from 'primeng/select';
import { TagModule } from 'primeng/tag';
import { MessageService } from 'primeng/api';
import { BuildyApiService } from '../../../core/services/buildy-api.service';
import { AiSiteDraftProposal, AiUsageDto } from '../../../core/models';

@Component({
  selector: 'app-create-ai-site',
  standalone: true,
  imports: [FormsModule, ButtonModule, InputTextModule, TextareaModule, SelectModule, TagModule],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Crear con Laby AI</h1>
        <p class="page-subtitle">Describe tu negocio y revisa la propuesta antes de crear tu sitio en borrador</p>
      </div>
      @if (usage()) {
        <p-tag [value]="'Créditos disponibles: ' + usage()!.remaining + ' / ' + usage()!.maximum" severity="info" />
      }
    </div>

    <div class="ai-layout">
      <section class="surface-card">
        <h2>1. Cuéntale a Laby AI sobre tu negocio</h2>
        <div class="form-stack">
          <div class="field">
            <label for="desc">Descripción de tu negocio</label>
            <textarea
              id="desc"
              pTextarea
              [(ngModel)]="businessDescription"
              rows="4"
              placeholder="Ej. Tengo una clínica veterinaria en Lima con consultas, vacunas, peluquería y atención de urgencias por WhatsApp."
            ></textarea>
          </div>

          <div class="two-col">
            <div class="field">
              <label for="tone">Tono de comunicación</label>
              <p-select
                inputId="tone"
                [(ngModel)]="tone"
                [options]="toneOptions"
                optionLabel="label"
                optionValue="value"
              />
            </div>
            <div class="field">
              <label for="lang">Idioma</label>
              <p-select
                inputId="lang"
                [(ngModel)]="language"
                [options]="languageOptions"
                optionLabel="label"
                optionValue="value"
              />
            </div>
          </div>

          <p-button
            label="Generar propuesta con Laby AI"
            icon="pi pi-sparkles"
            [loading]="generating()"
            [disabled]="!businessDescription.trim() || generating()"
            (onClick)="generateProposal()"
          />
        </div>
      </section>

      @if (proposal()) {
        <section class="surface-card proposal-panel">
          <div class="proposal-head">
            <div>
              <h2>2. Revisa y ajusta la propuesta (no guardada aún)</h2>
              <p class="muted">{{ proposal()!.designNotes }}</p>
            </div>
            <p-tag [value]="proposal()!.businessType" severity="success" />
          </div>

          <div class="two-col">
            <div class="field">
              <label for="siteName">Nombre del sitio</label>
              <input id="siteName" pInputText [(ngModel)]="approvedName" />
            </div>
            <div class="field">
              <label for="siteSlug">Subdominio</label>
              <input id="siteSlug" pInputText [(ngModel)]="approvedSlug" />
            </div>
          </div>

          <div class="palette-row">
            <span>Paleta sugerida:</span>
            <label class="color-chip">
              Primario
              <input type="color" [(ngModel)]="proposal()!.palette.primary" />
            </label>
            <label class="color-chip">
              Secundario
              <input type="color" [(ngModel)]="proposal()!.palette.secondary" />
            </label>
            <label class="color-chip">
              Acento
              <input type="color" [(ngModel)]="proposal()!.palette.accent" />
            </label>
          </div>

          <div class="seo-edit">
            <h3>SEO Global Propuesto</h3>
            <div class="field">
              <label>Título SEO</label>
              <input pInputText [(ngModel)]="proposal()!.seo.title" />
            </div>
            <div class="field">
              <label>Meta descripción</label>
              <textarea pTextarea [(ngModel)]="proposal()!.seo.description" rows="2"></textarea>
            </div>
          </div>

          <div class="pages-preview">
            <h3>Páginas y secciones editables ({{ proposal()!.pages.length }})</h3>
            @for (page of proposal()!.pages; track page.slug; let pIdx = $index) {
              <div class="page-box">
                <div class="page-box-head">
                  <strong>{{ page.title }}</strong>
                  <span class="muted">/{{ page.slug || 'inicio' }}</span>
                </div>
                @for (sec of page.sections; track $index) {
                  <div class="sec-edit-row">
                    <p-tag [value]="sec.type" severity="secondary" />
                    <input pInputText [(ngModel)]="sec.title" placeholder="Título de sección" />
                    <input pInputText [(ngModel)]="sec.body" placeholder="Contenido" />
                  </div>
                }
              </div>
            }
          </div>

          <div class="approve-bar">
            <p-button
              label="Regenerar"
              icon="pi pi-refresh"
              severity="secondary"
              [outlined]="true"
              (onClick)="generateProposal()"
            />
            <p-button
              label="Aprobar y crear sitio en borrador"
              icon="pi pi-check"
              severity="success"
              [loading]="approving()"
              [disabled]="!approvedName.trim() || !approvedSlug.trim() || approving()"
              (onClick)="approveAndCreate()"
            />
          </div>
        </section>
      }
    </div>
  `,
  styles: [`
    .ai-layout { display: flex; flex-direction: column; gap: 1.25rem; }
    h2, h3 { margin: 0 0 0.75rem; }
    h2 { font-size: 1.15rem; }
    h3 { font-size: 1rem; }
    .form-stack { display: flex; flex-direction: column; gap: 1rem; }
    .two-col { display: grid; grid-template-columns: 1fr 1fr; gap: 0.75rem; }
    .field { display: flex; flex-direction: column; gap: 0.35rem; }
    .field label { font-size: 0.85rem; font-weight: 600; }
    .proposal-head { display: flex; justify-content: space-between; align-items: flex-start; gap: 1rem; margin-bottom: 1rem; }
    .muted { color: #64748b; font-size: 0.875rem; margin: 0; }
    .palette-row { display: flex; flex-wrap: wrap; align-items: center; gap: 1rem; margin: 1rem 0; }
    .color-chip { display: inline-flex; align-items: center; gap: 0.4rem; font-size: 0.85rem; font-weight: 600; }
    .seo-edit { display: flex; flex-direction: column; gap: 0.65rem; margin: 1rem 0; padding: 1rem; background: #f8fafc; border-radius: 0.625rem; }
    .pages-preview { display: flex; flex-direction: column; gap: 0.75rem; }
    .page-box { border: 1px solid #e2e8f0; border-radius: 0.625rem; padding: 0.85rem; display: flex; flex-direction: column; gap: 0.6rem; }
    .page-box-head { display: flex; justify-content: space-between; }
    .sec-edit-row { display: grid; grid-template-columns: 110px 1fr 1.5fr; gap: 0.5rem; align-items: center; }
    .approve-bar { display: flex; justify-content: flex-end; gap: 0.75rem; margin-top: 1.25rem; }
    @media (max-width: 768px) {
      .two-col, .sec-edit-row { grid-template-columns: 1fr; }
    }
  `]
})
export class CreateAiSiteComponent implements OnInit {
  private readonly api = inject(BuildyApiService);
  private readonly router = inject(Router);
  private readonly msg = inject(MessageService);

  businessDescription = '';
  tone = 'profesional';
  language = 'es';
  approvedName = '';
  approvedSlug = '';

  readonly toneOptions = [
    { label: 'Profesional y confiable', value: 'profesional' },
    { label: 'Cercano y amigable', value: 'cercano' },
    { label: 'Moderno y directo', value: 'moderno' }
  ];
  readonly languageOptions = [
    { label: 'Español', value: 'es' },
    { label: 'Inglés', value: 'en' }
  ];

  readonly usage = signal<AiUsageDto | null>(null);
  readonly proposal = signal<AiSiteDraftProposal | null>(null);
  readonly generating = signal(false);
  readonly approving = signal(false);

  ngOnInit(): void {
    this.api.getAiUsage().subscribe(u => this.usage.set(u));
  }

  generateProposal(): void {
    if (!this.businessDescription.trim()) return;
    this.generating.set(true);
    this.api
      .generateAiSiteDraft({
        businessDescription: this.businessDescription,
        tone: this.tone,
        language: this.language
      })
      .subscribe({
        next: prop => {
          this.proposal.set(prop);
          this.approvedName = prop.businessName;
          this.approvedSlug = prop.businessName
            .toLowerCase()
            .normalize('NFD')
            .replace(/[\u0300-\u036f]/g, '')
            .replace(/[^a-z0-9]+/g, '-')
            .replace(/^-+|-+$/g, '');
          this.generating.set(false);
          this.api.getAiUsage().subscribe(u => this.usage.set(u));
        },
        error: () => this.generating.set(false)
      });
  }

  approveAndCreate(): void {
    const prop = this.proposal();
    if (!prop) return;
    this.approving.set(true);
    this.api
      .createFromAiProposal({
        proposal: prop,
        siteName: this.approvedName,
        slug: this.approvedSlug
      })
      .subscribe({
        next: site => {
          this.approving.set(false);
          this.msg.add({
            severity: 'success',
            summary: 'Borrador creado con Laby AI',
            detail: `${site.name} guardado. Ahora puedes ajustarlo en el constructor.`
          });
          this.router.navigate(['/builder', site.id]);
        },
        error: () => this.approving.set(false)
      });
  }
}
