/**
 * Stencils panel: search and categories; drag a stencil onto the canvas, or click it (Enter /
 * Space with the keyboard) to add it — the accessible alternative to dragging. At the plan
 * limit the stencils are disabled and the panel explains why, with the upgrade action.
 */

import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Stencil, StencilCategory, STENCIL_CATEGORIES, filterStencils } from './canvas-model';
import { BuilderStore } from '../state/builder.store';

/** dataTransfer type used to drag a stencil onto the canvas. */
export const STENCIL_MIME = 'application/x-buildy-stencil';

@Component({
  selector: 'app-stencils-panel',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  template: `
    <h3 id="stencils-title">Stencils</h3>
    <p class="hint">Arrastra un elemento al lienzo o haz clic para agregarlo.</p>

    <input
      type="search"
      class="search"
      placeholder="Buscar (botón, texto, select…)"
      aria-label="Buscar stencils"
      data-testid="stencil-search"
      [value]="query()"
      (input)="query.set($any($event.target).value)"
    />

    <div class="cats" role="group" aria-label="Categorías">
      @for (c of categories; track c.id) {
        <button type="button" class="cat" [class.on]="category() === c.id" [attr.aria-pressed]="category() === c.id" (click)="category.set(c.id)">
          {{ c.label }}
        </button>
      }
    </div>

    @if (store.objectLimitReached()) {
      <div class="limit" role="alert" data-testid="stencils-limit">
        <p>{{ store.objectLimitMessage() }}</p>
        <a routerLink="/billing" class="cta">Mejorar plan</a>
      </div>
    } @else if (store.objectNotice(); as notice) {
      <div class="limit" role="alert">
        <p>{{ notice }}</p>
        <a routerLink="/billing" class="cta">Mejorar plan</a>
      </div>
    }

    <div class="grid" aria-labelledby="stencils-title">
      @for (s of stencils(); track s.type) {
        <button
          type="button"
          class="stencil"
          [attr.data-testid]="'stencil-' + s.type"
          [draggable]="!store.objectLimitReached()"
          [disabled]="store.objectLimitReached()"
          [attr.aria-label]="'Agregar ' + s.label + ' al lienzo'"
          (dragstart)="onDragStart($event, s)"
          (click)="store.addCanvasObject(s.type)"
        >
          <i [class]="s.icon" aria-hidden="true"></i>
          <span>{{ s.label }}</span>
        </button>
      } @empty {
        <p class="none">Sin resultados para “{{ query() }}”.</p>
      }
    </div>
  `,
  styles: [`
    :host { display: block; }
    h3 { margin: 0 0 0.35rem; font-size: 0.95rem; }
    .hint { font-size: 0.78rem; color: #64748b; margin: 0 0 0.6rem; }
    .search { width: 100%; box-sizing: border-box; padding: 0.45rem 0.6rem; border: 1px solid #cbd5e1; border-radius: 0.45rem; font: inherit; font-size: 0.85rem; }
    .cats { display: flex; flex-wrap: wrap; gap: 0.3rem; margin: 0.55rem 0; }
    .cat { border: 1px solid #e2e8f0; background: #fff; border-radius: 999px; padding: 0.2rem 0.6rem; font: inherit; font-size: 0.75rem; cursor: pointer; color: #334155; }
    .cat.on { background: #4f46e5; border-color: #4f46e5; color: #fff; }
    .grid { display: grid; grid-template-columns: 1fr 1fr; gap: 0.45rem; }
    .stencil { display: flex; flex-direction: column; align-items: center; gap: 0.25rem; padding: 0.6rem 0.35rem; border: 1px solid #e2e8f0;
      border-radius: 0.5rem; background: #f8fafc; cursor: grab; font: inherit; font-size: 0.75rem; color: #0f172a; }
    .stencil:hover:not(:disabled), .stencil:focus-visible { border-color: #4f46e5; background: #eef2ff; outline: none; }
    .stencil:disabled { cursor: not-allowed; opacity: 0.5; }
    .stencil i { font-size: 1rem; color: #4f46e5; }
    .limit { background: #fef2f2; border: 1px solid #fecaca; color: #7f1d1d; border-radius: 0.5rem; padding: 0.6rem; margin-bottom: 0.6rem; font-size: 0.78rem; }
    .limit p { margin: 0 0 0.45rem; }
    .cta { display: inline-block; background: #4f46e5; color: #fff; text-decoration: none; font-weight: 600; border-radius: 0.4rem; padding: 0.3rem 0.7rem; }
    .none { grid-column: 1 / -1; color: #64748b; font-size: 0.8rem; }
  `]
})
export class StencilsPanelComponent {
  readonly store = inject(BuilderStore);
  readonly categories = STENCIL_CATEGORIES;
  readonly query = signal('');
  readonly category = signal<StencilCategory | 'all'>('all');
  readonly stencils = computed(() => filterStencils(this.query(), this.category()));

  onDragStart(event: DragEvent, stencil: Stencil): void {
    if (!event.dataTransfer || this.store.objectLimitReached()) {
      event.preventDefault();
      return;
    }
    event.dataTransfer.setData(STENCIL_MIME, stencil.type);
    event.dataTransfer.setData('text/plain', stencil.label);
    event.dataTransfer.effectAllowed = 'copy';
  }
}
