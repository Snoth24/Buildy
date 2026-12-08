/**
 * Builder top bar: save status, undo/redo, responsive viewport switch, preview mode,
 * manual save and publish.
 */

import { ChangeDetectionStrategy, Component, computed, inject, input, output } from '@angular/core';
import { DatePipe } from '@angular/common';
import { ButtonModule } from 'primeng/button';
import { BuilderStore, Viewport } from '../state/builder.store';

@Component({
  selector: 'app-builder-toolbar',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ButtonModule, DatePipe],
  template: `
    <div class="left">
      <p-button icon="pi pi-arrow-left" [text]="true" (onClick)="back.emit()" ariaLabel="Volver a mis sitios" />
      <div>
        <div class="site-title">{{ store.website()?.name || 'Constructor visual' }}</div>
        <div class="save-status" [attr.data-state]="store.saveState()" role="status" aria-live="polite">
          @switch (store.saveState()) {
            @case ('saving') { <i class="pi pi-spin pi-spinner"></i> Guardando… }
            @case ('dirty') { <i class="pi pi-circle-fill"></i> Cambios sin guardar }
            @case ('error') { <i class="pi pi-exclamation-circle"></i> Error al guardar }
            @case ('conflict') { <i class="pi pi-exclamation-triangle"></i> Conflicto de versiones }
            @default {
              <i class="pi pi-check"></i>
              Guardado
              @if (store.lastSavedAt(); as at) { · {{ at | date: 'HH:mm:ss' }} }
            }
          }
        </div>
      </div>
    </div>

    <div class="center">
      <p-button icon="pi pi-undo" size="small" [text]="true" [disabled]="!store.canUndo()" (onClick)="store.undo()" ariaLabel="Deshacer (Ctrl+Z)" />
      <p-button icon="pi pi-refresh" size="small" [text]="true" [disabled]="!store.canRedo()" (onClick)="store.redo()" ariaLabel="Rehacer (Ctrl+Y)" />
      <span class="sep"></span>
      @for (v of viewports; track v.value) {
        <p-button
          [icon]="v.icon"
          size="small"
          [outlined]="store.viewport() !== v.value"
          (onClick)="store.viewport.set(v.value)"
          [ariaLabel]="v.label"
        />
      }
      <span class="sep"></span>
      <p-button
        [icon]="store.previewMode() ? 'pi pi-pencil' : 'pi pi-eye'"
        [label]="store.previewMode() ? 'Editar' : 'Vista previa'"
        size="small"
        severity="secondary"
        (onClick)="store.previewMode.set(!store.previewMode())"
      />
    </div>

    <div class="right">
      <p-button data-testid="builder-save" label="Guardar" icon="pi pi-save" size="small" [outlined]="true" [disabled]="!canSave()" (onClick)="save.emit()" />
      <p-button label="SEO y dominio" icon="pi pi-cog" size="small" severity="secondary" [outlined]="true" (onClick)="settings.emit()" />
      <p-button data-testid="builder-publish" label="Publicar" icon="pi pi-globe" size="small" severity="success" [loading]="publishing()" (onClick)="publish.emit()" />
    </div>
  `,
  styles: [`
    :host {
      height: 58px;
      background: #0f172a;
      color: #fff;
      padding: 0 1rem;
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 1rem;
    }
    .left, .center, .right { display: flex; align-items: center; gap: 0.4rem; }
    .site-title { font-weight: 700; font-size: 0.95rem; }
    .save-status { font-size: 0.72rem; color: #94a3b8; display: flex; align-items: center; gap: 0.3rem; }
    .save-status i { font-size: 0.65rem; }
    .save-status[data-state='dirty'] i { color: #f59e0b; }
    .save-status[data-state='error'], .save-status[data-state='conflict'] { color: #fca5a5; }
    .save-status[data-state='saved'] i { color: #4ade80; }
    .sep { width: 1px; height: 1.4rem; background: #334155; margin: 0 0.25rem; }
    @media (max-width: 900px) { .right p-button:nth-child(2) { display: none; } }
  `]
})
export class BuilderToolbarComponent {
  readonly store = inject(BuilderStore);
  /** True while the shell is publishing. */
  readonly publishing = input(false);

  readonly back = output<void>();
  readonly save = output<void>();
  readonly settings = output<void>();
  readonly publish = output<void>();

  readonly viewports: { value: Viewport; icon: string; label: string }[] = [
    { value: 'desktop', icon: 'pi pi-desktop', label: 'Vista escritorio' },
    { value: 'tablet', icon: 'pi pi-tablet', label: 'Vista tablet (768 px)' },
    { value: 'mobile', icon: 'pi pi-mobile', label: 'Vista móvil (375 px)' }
  ];

  readonly canSave = computed(() => this.store.hasUnsavedChanges() && this.store.saveState() !== 'saving');
}
