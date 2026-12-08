/**
 * Visual Site Builder (Tarea 9) — shell.
 *
 * Layout: toolbar · [pages + section palette] · canvas (responsive preview) · inspector.
 * State lives in BuilderStore (Angular Signals), provided here so each open builder has
 * its own instance. Data access goes through BuilderDataSource (Sites API, docs/sites/api.md).
 *
 * Keyboard: Ctrl+S save · Ctrl+Z undo · Ctrl+Y / Ctrl+Shift+Z redo (outside text fields).
 */

import { ChangeDetectionStrategy, Component, HostListener, OnInit, inject, input, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Router } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { MessageService } from 'primeng/api';
import { BuilderCanvasComponent } from './canvas/builder-canvas.component';
import { CanvasEditorComponent } from './canvas-editor/canvas-editor.component';
import { CanvasInspectorComponent } from './canvas-editor/canvas-inspector.component';
import { StencilsPanelComponent } from './canvas-editor/stencils-panel.component';
import { BuilderDataSource, HttpBuilderDataSource } from './data/builder-data-source';
import { SectionInspectorComponent } from './inspector/section-inspector.component';
import { PageListComponent } from './palette/page-list.component';
import { SectionPaletteComponent } from './palette/section-palette.component';
import { BuilderStore } from './state/builder.store';
import { BuilderToolbarComponent } from './toolbar/builder-toolbar.component';

@Component({
  selector: 'app-builder',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [BuilderStore, { provide: BuilderDataSource, useClass: HttpBuilderDataSource }],
  imports: [
    DatePipe,
    ButtonModule,
    BuilderToolbarComponent,
    PageListComponent,
    SectionPaletteComponent,
    BuilderCanvasComponent,
    SectionInspectorComponent,
    StencilsPanelComponent,
    CanvasEditorComponent,
    CanvasInspectorComponent
  ],
  template: `
    <div class="builder-root">
      <app-builder-toolbar
        [publishing]="publishing()"
        (back)="go(['/sites'])"
        (save)="save()"
        (settings)="go(['/sites', siteId(), 'settings'])"
        (publish)="publish()"
      />

      @for (d of store.recoverableDrafts(); track d.pageId) {
        <div class="banner warn" role="alert">
          <span>
            <i class="pi pi-history"></i>
            Hay cambios locales sin guardar en <strong>{{ d.pageTitle }}</strong> ({{ d.savedAt | date: 'short' }}).
            @if (d.serverChanged) { <strong>La versión del servidor cambió desde entonces; recuperar la reemplazará.</strong> }
          </span>
          <span class="actions">
            <p-button label="Recuperar cambios" size="small" severity="warn" (onClick)="store.restoreDraft(d.pageId)" />
            <p-button label="Descartar" size="small" [text]="true" (onClick)="store.discardDraft(d.pageId)" />
          </span>
        </div>
      }

      @if (store.conflict(); as c) {
        <div class="banner danger" role="alert">
          <span>
            <i class="pi pi-exclamation-triangle"></i>
            La página <strong>{{ c.pageTitle }}</strong> fue modificada en otra sesión ({{ c.server.updatedAt | date: 'short' }}).
            ¿Qué versión quieres conservar?
          </span>
          <span class="actions">
            <p-button label="Conservar mis cambios" size="small" severity="danger" (onClick)="store.keepLocalVersion()" />
            <p-button label="Usar la del servidor" size="small" [outlined]="true" severity="secondary" (onClick)="store.useServerVersion()" />
          </span>
        </div>
      }

      @if (store.saveState() === 'error') {
        <div class="banner danger" role="alert">
          <span><i class="pi pi-exclamation-circle"></i> {{ store.lastError() }} Tus cambios siguen guardados en este navegador.</span>
          <span class="actions"><p-button label="Reintentar" size="small" (onClick)="save()" /></span>
        </div>
      }

      @if (store.loading()) {
        <div class="state"><i class="pi pi-spin pi-spinner"></i> Cargando constructor…</div>
      } @else if (store.loadError()) {
        <div class="state error">
          <p>{{ store.loadError() }}</p>
          <p-button label="Reintentar" (onClick)="store.load(siteId())" />
        </div>
      } @else {
        <div class="workspace" [class.preview]="store.previewMode()">
          @if (store.canvasSection() && !store.previewMode()) {
            <!-- Canvas section selected: Stencils · artboard · object properties -->
            <aside class="left" aria-label="Stencils">
              <app-stencils-panel />
            </aside>
            <main class="center">
              <app-canvas-editor />
            </main>
            <aside class="right" aria-label="Propiedades">
              <app-canvas-inspector />
            </aside>
          } @else {
            @if (!store.previewMode()) {
              <aside class="left">
                <app-builder-page-list />
                <app-section-palette />
              </aside>
            }
            <main class="center">
              <app-builder-canvas />
            </main>
            @if (!store.previewMode()) {
              <aside class="right">
                <app-section-inspector />
              </aside>
            }
          }
        </div>
      }
    </div>
  `,
  styles: [`
    .builder-root { display: flex; flex-direction: column; height: 100vh; background: #f1f5f9; }
    .banner { display: flex; justify-content: space-between; align-items: center; gap: 1rem; padding: 0.5rem 1rem; font-size: 0.85rem; }
    .banner.warn { background: #fffbeb; border-bottom: 1px solid #fde68a; color: #78350f; }
    .banner.danger { background: #fef2f2; border-bottom: 1px solid #fecaca; color: #7f1d1d; }
    .banner i { margin-right: 0.35rem; }
    .actions { display: flex; gap: 0.5rem; flex-shrink: 0; }
    .state { flex: 1; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 0.75rem; color: #475569; }
    .state.error { color: #b91c1c; }
    .workspace { flex: 1; display: grid; grid-template-columns: 260px minmax(0, 1fr) 320px; min-height: 0; }
    .workspace.preview { grid-template-columns: minmax(0, 1fr); }
    .left, .right { background: #fff; padding: 1rem; overflow-y: auto; display: flex; flex-direction: column; gap: 1.25rem; }
    .left { border-right: 1px solid #e2e8f0; }
    .right { border-left: 1px solid #e2e8f0; }
    .center { overflow-y: auto; padding: 1.25rem; }
    @media (max-width: 1100px) {
      .workspace { grid-template-columns: 220px minmax(0, 1fr) 280px; }
    }
    @media (max-width: 860px) {
      .workspace { grid-template-columns: 1fr; overflow-y: auto; }
      .left, .right { overflow: visible; }
    }
  `]
})
export class BuilderComponent implements OnInit {
  readonly store = inject(BuilderStore);
  private readonly router = inject(Router);
  private readonly msg = inject(MessageService);

  /** Bound from the route parameter (builder/:siteId) via withComponentInputBinding. */
  readonly siteId = input.required<string>();
  readonly publishing = signal(false);

  ngOnInit(): void {
    this.store.load(this.siteId());
  }

  async save(): Promise<void> {
    const ok = await this.store.flush();
    if (ok) this.msg.add({ severity: 'success', summary: 'Guardado', detail: 'Todos los cambios están guardados.' });
  }

  async publish(): Promise<void> {
    this.publishing.set(true);
    try {
      const site = await this.store.publish();
      if (site) {
        this.msg.add({
          severity: 'success',
          summary: '¡Sitio publicado!',
          detail: site.publishedUrl ? `Disponible en ${site.publishedUrl}` : 'Tu sitio ya está publicado.'
        });
      } else {
        this.msg.add({ severity: 'warn', summary: 'No publicado', detail: 'Resuelve los cambios pendientes antes de publicar.' });
      }
    } catch {
      this.msg.add({ severity: 'error', summary: 'Error', detail: 'No se pudo publicar el sitio.' });
    } finally {
      this.publishing.set(false);
    }
  }

  go(commands: unknown[]): void {
    void this.router.navigate(commands);
  }

  /** Used by the route canDeactivate guard: save before leaving the builder. */
  async canLeave(): Promise<boolean> {
    if (!this.store.hasUnsavedChanges()) return true;
    if (await this.store.flush()) return true;
    return typeof window === 'undefined'
      ? true
      : window.confirm('Hay cambios que no se pudieron guardar. Quedarán como borrador local en este navegador. ¿Salir igualmente?');
  }

  @HostListener('window:beforeunload', ['$event'])
  onBeforeUnload(event: BeforeUnloadEvent): void {
    if (this.store.hasUnsavedChanges()) {
      void this.store.flush();
      event.preventDefault();
    }
  }

  @HostListener('window:keydown', ['$event'])
  onKeydown(event: KeyboardEvent): void {
    if (!(event.ctrlKey || event.metaKey)) return;
    const key = event.key.toLowerCase();
    if (key === 's') {
      event.preventDefault();
      void this.save();
      return;
    }
    const target = event.target as HTMLElement | null;
    const inTextField = !!target && (target.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(target.tagName));
    if (inTextField) return; // keep native undo inside text fields
    if (key === 'z' && !event.shiftKey) {
      event.preventDefault();
      this.store.undo();
    } else if (key === 'y' || (key === 'z' && event.shiftKey)) {
      event.preventDefault();
      this.store.redo();
    }
  }
}
