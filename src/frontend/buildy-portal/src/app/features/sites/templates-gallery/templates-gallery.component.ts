import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { TagModule } from 'primeng/tag';
import { InputTextModule } from 'primeng/inputtext';
import { DialogModule } from 'primeng/dialog';
import { BuildyApiService } from '../../../core/services/buildy-api.service';
import { SectionDto, TemplateCategory, TemplateDto, TemplatePageDto } from '../../../core/models';
import { SectionRendererComponent } from '../../../shared/section-renderer/section-renderer.component';

interface CategoryFilter {
  label: string;
  value: TemplateCategory | 'all';
}

const CATEGORY_FILTERS: CategoryFilter[] = [
  { label: 'Todas', value: 'all' },
  { label: 'Salud / Veterinaria', value: 'medical' },
  { label: 'Restaurantes', value: 'restaurant' },
  { label: 'Profesionales', value: 'business' },
  { label: 'Servicios Técnicos', value: 'services' },
  { label: 'Comercio Local', value: 'retail' }
];

@Component({
  selector: 'app-templates-gallery',
  standalone: true,
  imports: [FormsModule, ButtonModule, TagModule, InputTextModule, DialogModule, SectionRendererComponent],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Catálogo de Plantillas</h1>
        <p class="page-subtitle">Elige un diseño profesional para tu rubro y personalízalo sin código</p>
      </div>
      <input
        pInputText
        [ngModel]="search()"
        (ngModelChange)="search.set($event)"
        placeholder="Buscar por rubro (veterinaria, restaurante...)"
      />
    </div>

    <div class="category-bar">
      @for (cat of categories; track cat.value) {
        <button
          type="button"
          class="cat-pill"
          [class.active]="selectedCategory() === cat.value"
          (click)="selectedCategory.set(cat.value)"
        >
          {{ cat.label }}
        </button>
      }
    </div>

    <div class="tpl-grid">
      @for (tpl of filteredTemplates(); track tpl.id) {
        <article class="surface-card tpl-card">
          <img [src]="tpl.thumbnailUrl" [alt]="tpl.displayName" class="tpl-thumb" />
          <div class="tpl-body">
            <div class="tpl-head">
              <h2>{{ tpl.displayName }}</h2>
              <p-tag [value]="tpl.category" severity="info" />
            </div>
            <p class="tpl-desc">{{ tpl.description }}</p>
            <div class="tpl-meta">
              <span>{{ tpl.pages.length }} página(s)</span>
              <span>{{ countSections(tpl) }} secciones</span>
            </div>
            <div class="tpl-actions">
              <p-button
                label="Vista previa"
                icon="pi pi-eye"
                severity="secondary"
                [outlined]="true"
                (onClick)="openPreview(tpl)"
              />
              <p-button
                label="Usar plantilla"
                icon="pi pi-arrow-right"
                (onClick)="useTemplate(tpl)"
              />
            </div>
          </div>
        </article>
      } @empty {
        <div class="surface-card empty-box">
          No encontramos plantillas con ese filtro. Prueba otra categoría.
        </div>
      }
    </div>

    <p-dialog
      [visible]="previewTemplate() !== null"
      (visibleChange)="!$event && closePreview()"
      [modal]="true"
      [style]="{ width: '90vw', maxWidth: '1040px' }"
      [header]="previewTemplate()?.displayName || 'Vista previa'"
    >
      @if (previewTemplate()) {
        <div class="preview-toolbar">
          <div class="preview-pages">
            @for (page of previewTemplate()!.pages; track page.id) {
              <button
                type="button"
                class="page-tab"
                [class.active]="previewPage()?.id === page.id"
                (click)="previewPageId.set(page.id)"
              >
                {{ page.title }}
              </button>
            }
          </div>
          <p-button
            label="Iniciar sitio con esta plantilla"
            icon="pi pi-check"
            (onClick)="useTemplate(previewTemplate()!)"
          />
        </div>

        <div class="preview-canvas">
          @for (sec of previewSections(); track sec.id) {
            <app-section-renderer [section]="sec" [previewOnly]="true" />
          }
        </div>
      }
    </p-dialog>
  `,
  styles: [`
    .category-bar {
      display: flex;
      flex-wrap: wrap;
      gap: 0.5rem;
      margin-bottom: 1.25rem;
    }
    .cat-pill {
      border: 1px solid #cbd5e1;
      background: #fff;
      padding: 0.45rem 0.9rem;
      border-radius: 999px;
      cursor: pointer;
      font-family: inherit;
      font-size: 0.85rem;
      font-weight: 500;
    }
    .cat-pill.active {
      background: #4f46e5;
      border-color: #4f46e5;
      color: #fff;
      font-weight: 600;
    }
    .tpl-grid {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(300px, 1fr));
      gap: 1.25rem;
    }
    .tpl-card { padding: 0; overflow: hidden; display: flex; flex-direction: column; }
    .tpl-thumb { width: 100%; height: 170px; object-fit: cover; display: block; }
    .tpl-body { padding: 1.15rem; display: flex; flex-direction: column; gap: 0.75rem; flex: 1; }
    .tpl-head { display: flex; justify-content: space-between; align-items: center; gap: 0.5rem; }
    .tpl-head h2 { margin: 0; font-size: 1.1rem; }
    .tpl-desc { margin: 0; color: #475569; font-size: 0.875rem; flex: 1; }
    .tpl-meta { display: flex; gap: 1rem; font-size: 0.8rem; color: #64748b; }
    .tpl-actions { display: grid; grid-template-columns: 1fr 1fr; gap: 0.5rem; }
    .empty-box { grid-column: 1 / -1; text-align: center; padding: 2rem; color: #64748b; }
    .preview-toolbar {
      display: flex;
      flex-wrap: wrap;
      justify-content: space-between;
      align-items: center;
      gap: 0.75rem;
      margin-bottom: 1rem;
    }
    .preview-pages { display: flex; flex-wrap: wrap; gap: 0.4rem; }
    .page-tab {
      border: 1px solid #cbd5e1;
      background: #f8fafc;
      padding: 0.35rem 0.75rem;
      border-radius: 0.4rem;
      cursor: pointer;
      font-family: inherit;
    }
    .page-tab.active { background: #4f46e5; color: #fff; border-color: #4f46e5; }
    .preview-canvas {
      border: 1px solid #e2e8f0;
      border-radius: 0.5rem;
      overflow: hidden;
      max-height: 65vh;
      overflow-y: auto;
    }
  `]
})
export class TemplatesGalleryComponent implements OnInit {
  private readonly api = inject(BuildyApiService);
  private readonly router = inject(Router);

  readonly categories = CATEGORY_FILTERS;
  readonly search = signal('');
  readonly selectedCategory = signal<TemplateCategory | 'all'>('all');
  readonly templates = signal<TemplateDto[]>([]);
  readonly previewTemplate = signal<TemplateDto | null>(null);
  readonly previewPageId = signal<string | null>(null);

  readonly filteredTemplates = computed(() => {
    const q = this.search().trim().toLowerCase();
    const cat = this.selectedCategory();
    return this.templates().filter(t => {
      const matchesCategory = cat === 'all' || t.category === cat;
      const matchesQuery =
        !q ||
        t.displayName.toLowerCase().includes(q) ||
        (t.description ?? '').toLowerCase().includes(q) ||
        t.tags.some(tag => tag.toLowerCase().includes(q));
      return matchesCategory && matchesQuery;
    });
  });

  readonly previewPage = computed<TemplatePageDto | null>(() => {
    const tpl = this.previewTemplate();
    if (!tpl) return null;
    return tpl.pages.find(p => p.id === this.previewPageId()) ?? tpl.pages[0] ?? null;
  });

  readonly previewSections = computed<SectionDto[]>(() => {
    const page = this.previewPage();
    if (!page) return [];
    return page.sections.map(s => ({
      ...s,
      pageId: page.id,
      components: [],
      isVisible: true,
      createdAt: '',
      updatedAt: ''
    }));
  });

  ngOnInit(): void {
    this.api.getTemplates().subscribe(res => this.templates.set(res.items));
  }

  countSections(tpl: TemplateDto): number {
    return tpl.pages.reduce((sum, p) => sum + p.sections.length, 0);
  }

  openPreview(tpl: TemplateDto): void {
    this.previewTemplate.set(tpl);
    this.previewPageId.set(tpl.pages[0]?.id ?? null);
  }

  closePreview(): void {
    this.previewTemplate.set(null);
    this.previewPageId.set(null);
  }

  useTemplate(tpl: TemplateDto): void {
    this.closePreview();
    this.router.navigate(['/sites/create'], { queryParams: { templateId: tpl.id } });
  }
}
