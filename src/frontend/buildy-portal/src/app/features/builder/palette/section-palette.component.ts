/**
 * Section palette: click to insert after the selected section, or drag into the canvas
 * (connected cdkDropList) to insert at a precise position.
 */

import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { CdkDrag, CdkDragPlaceholder, CdkDropList } from '@angular/cdk/drag-drop';
import { SECTION_SCHEMAS } from '../schema/section-schema';
import { BuilderStore } from '../state/builder.store';

export const PALETTE_LIST_ID = 'builder-palette';
export const CANVAS_LIST_ID = 'builder-canvas';

@Component({
  selector: 'app-section-palette',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CdkDropList, CdkDrag, CdkDragPlaceholder],
  template: `
    <h3>Agregar sección</h3>
    <p class="hint">Haz clic para añadir debajo de la sección seleccionada o arrástrala al lienzo.</p>
    <div
      class="palette-grid"
      cdkDropList
      [id]="paletteId"
      [cdkDropListConnectedTo]="[canvasId]"
      [cdkDropListSortingDisabled]="true"
      [cdkDropListEnterPredicate]="noEnter"
    >
      @for (item of schemas; track item.type) {
        <button
          type="button"
          class="palette-btn"
          cdkDrag
          [cdkDragData]="item.type"
          [attr.data-type]="item.type"
          (click)="store.addSectionAfterSelection(item.type)"
          [attr.aria-label]="'Agregar sección ' + item.label"
        >
          <i [class]="item.icon"></i>
          <span>{{ item.label }}</span>
          <div *cdkDragPlaceholder class="palette-btn placeholder">
            <i [class]="item.icon"></i>
            <span>{{ item.label }}</span>
          </div>
        </button>
      }
    </div>
  `,
  styles: [`
    :host { display: block; }
    h3 { margin: 0 0 0.35rem; font-size: 0.95rem; }
    .hint { font-size: 0.78rem; color: #64748b; margin: 0 0 0.65rem; }
    .palette-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 0.45rem; }
    .palette-btn {
      display: flex;
      flex-direction: column;
      align-items: center;
      gap: 0.25rem;
      padding: 0.6rem 0.4rem;
      border: 1px solid #e2e8f0;
      border-radius: 0.5rem;
      background: #f8fafc;
      cursor: grab;
      font-size: 0.76rem;
      font-family: inherit;
      color: #0f172a;
    }
    .palette-btn:hover, .palette-btn:focus-visible { border-color: #4f46e5; background: #eef2ff; outline: none; }
    .palette-btn i { font-size: 1rem; color: #4f46e5; }
    .placeholder { opacity: 0.5; }
    .cdk-drag-preview.palette-btn { box-shadow: 0 8px 24px rgba(15, 23, 42, 0.2); }
  `]
})
export class SectionPaletteComponent {
  readonly store = inject(BuilderStore);
  readonly schemas = SECTION_SCHEMAS;
  readonly paletteId = PALETTE_LIST_ID;
  readonly canvasId = CANVAS_LIST_ID;
  readonly noEnter = (): boolean => false;
}
