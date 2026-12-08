/**
 * Canvas: responsive preview frame (desktop / tablet / mobile) of the active page.
 * Sections are rendered with the same shared SectionRenderer used by the published
 * site, so the preview represents the saved content. In edit mode each section can be
 * selected, reordered by drag & drop (or with the arrow buttons), duplicated, hidden
 * or deleted; palette items can be dropped at any position.
 */

import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { CdkDrag, CdkDragDrop, CdkDragHandle, CdkDragPlaceholder, CdkDropList } from '@angular/cdk/drag-drop';
import { SectionDto } from '../../../core/models';
import { SectionRendererComponent } from '../../../shared/section-renderer/section-renderer.component';
import { CANVAS_LIST_ID } from '../palette/section-palette.component';
import { getSectionSchema, isSectionType } from '../schema/section-schema';
import { BuilderStore } from '../state/builder.store';

@Component({
  selector: 'app-builder-canvas',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CdkDropList, CdkDrag, CdkDragHandle, CdkDragPlaceholder, SectionRendererComponent],
  template: `
    <div class="canvas-frame" [class]="'canvas-frame vp-' + store.viewport()" [attr.data-viewport]="store.viewport()">
      @if (store.previewMode()) {
        @for (sec of visibleSections(); track sec.id) {
          <app-section-renderer [section]="sec" [previewOnly]="true" (click)="blockNavigation($event)" />
        } @empty {
          <div class="empty-canvas">Esta página no tiene secciones visibles.</div>
        }
      } @else {
        <div
          cdkDropList
          [id]="canvasId"
          [cdkDropListData]="store.sections()"
          (cdkDropListDropped)="onDrop($event)"
          class="drop-zone"
        >
          @for (sec of store.sections(); track sec.id; let idx = $index; let last = $last) {
            <div
              cdkDrag
              [cdkDragData]="sec.id"
              class="canvas-section"
              [attr.data-testid]="'canvas-section-' + sec.type"
              [class.selected]="store.selectedSectionId() === sec.id"
              [class.hidden-sec]="!sec.isVisible"
              [attr.data-section-id]="sec.id"
              (click)="select(sec, $event)"
            >
              <div class="sec-toolbar">
                <span class="drag-handle" cdkDragHandle title="Arrastra para reordenar">
                  <i class="pi pi-bars"></i> {{ label(sec) }}
                  @if (!sec.isVisible) { <em>(oculta)</em> }
                </span>
                <div class="sec-btns">
                  <button type="button" (click)="store.moveSection(idx, idx - 1); $event.stopPropagation()" [disabled]="idx === 0" title="Subir" aria-label="Subir sección">
                    <i class="pi pi-arrow-up"></i>
                  </button>
                  <button type="button" (click)="store.moveSection(idx, idx + 1); $event.stopPropagation()" [disabled]="last" title="Bajar" aria-label="Bajar sección">
                    <i class="pi pi-arrow-down"></i>
                  </button>
                  <button type="button" (click)="store.duplicateSection(sec.id); $event.stopPropagation()" title="Duplicar" aria-label="Duplicar sección">
                    <i class="pi pi-copy"></i>
                  </button>
                  <button type="button" (click)="store.setSectionVisible(sec.id, !sec.isVisible); $event.stopPropagation()" [title]="sec.isVisible ? 'Ocultar' : 'Mostrar'" [attr.aria-label]="sec.isVisible ? 'Ocultar sección' : 'Mostrar sección'">
                    <i class="pi" [class.pi-eye]="sec.isVisible" [class.pi-eye-slash]="!sec.isVisible"></i>
                  </button>
                  <button type="button" (click)="store.removeSection(sec.id); $event.stopPropagation()" title="Eliminar" aria-label="Eliminar sección">
                    <i class="pi pi-trash"></i>
                  </button>
                </div>
              </div>
              <app-section-renderer [section]="sec" [previewOnly]="true" />
              <div *cdkDragPlaceholder class="drop-placeholder"></div>
            </div>
          } @empty {
            <div class="empty-canvas">
              <i class="pi pi-plus-circle"></i>
              <p>Esta página aún no tiene secciones.<br />Arrastra una desde el panel izquierdo o haz clic en ella.</p>
            </div>
          }
        </div>
      }
    </div>
  `,
  styles: [`
    :host { display: flex; justify-content: center; align-items: flex-start; }
    .canvas-frame {
      background: #fff;
      border-radius: 0.75rem;
      box-shadow: 0 8px 28px rgba(15, 23, 42, 0.08);
      overflow: hidden;
      transition: width 0.2s ease;
      container-type: inline-size;
    }
    .vp-desktop { width: 100%; max-width: 1200px; }
    .vp-tablet { width: 768px; max-width: 100%; }
    .vp-mobile { width: 375px; max-width: 100%; }
    .drop-zone { min-height: 240px; }
    .canvas-section { position: relative; border: 2px solid transparent; cursor: pointer; background: #fff; }
    .canvas-section:hover { border-color: #cbd5e1; }
    .canvas-section.selected { border-color: #4f46e5; }
    .canvas-section.hidden-sec app-section-renderer { opacity: 0.4; }
    .sec-toolbar {
      display: flex;
      justify-content: space-between;
      align-items: center;
      padding: 0.25rem 0.65rem;
      background: #0f172a;
      color: #fff;
      font-size: 0.75rem;
    }
    .drag-handle { cursor: grab; display: inline-flex; align-items: center; gap: 0.35rem; }
    .drag-handle em { color: #fbbf24; font-style: normal; }
    .sec-btns { display: flex; gap: 0.2rem; }
    .sec-btns button { background: none; border: none; color: #cbd5e1; cursor: pointer; padding: 0.15rem 0.3rem; }
    .sec-btns button:hover:not(:disabled) { color: #fff; }
    .sec-btns button:disabled { opacity: 0.35; cursor: default; }
    .drop-placeholder { height: 64px; background: #eef2ff; border: 2px dashed #4f46e5; }
    .cdk-drag-preview { box-shadow: 0 12px 32px rgba(15, 23, 42, 0.25); }
    .cdk-drag-animating, .drop-zone.cdk-drop-list-dragging .canvas-section:not(.cdk-drag-placeholder) {
      transition: transform 200ms cubic-bezier(0, 0, 0.2, 1);
    }
    .empty-canvas { padding: 4rem 2rem; text-align: center; color: #64748b; }
    .empty-canvas i { font-size: 2rem; color: #a5b4fc; }
  `]
})
export class BuilderCanvasComponent {
  readonly store = inject(BuilderStore);
  readonly canvasId = CANVAS_LIST_ID;
  readonly visibleSections = computed(() => this.store.sections().filter(s => s.isVisible));

  label(sec: SectionDto): string {
    return sec.name || getSectionSchema(sec.type)?.label || sec.type;
  }

  select(sec: SectionDto, event: Event): void {
    this.blockNavigation(event);
    this.store.selectSection(sec.id);
  }

  /** Links inside the preview must not navigate away from the builder. */
  blockNavigation(event: Event): void {
    const target = event.target as Element | null;
    if (target?.closest?.('a')) event.preventDefault();
  }

  onDrop(event: CdkDragDrop<SectionDto[]>): void {
    if (event.previousContainer !== event.container) {
      const type: unknown = event.item.data;
      if (isSectionType(type)) this.store.addSection(type, event.currentIndex);
      return;
    }
    this.store.moveSection(event.previousIndex, event.currentIndex);
  }
}
