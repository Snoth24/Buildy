/**
 * Canvas editor (Stencils): the selected `canvas` section as an artboard.
 *
 *  - Zoom: the artboard is drawn at its design size and scaled with CSS; a sizer element of
 *    width × zoom keeps the scroll area right. Pointer positions are converted with
 *    toCanvasPoint (bounding box + zoom), so scroll and scale are both accounted for.
 *  - Move: drag an object. Resize: drag one of its 8 handles. The change is previewed locally
 *    and committed to the store once, on pointer up (one undo step, one autosave).
 *  - Drop a stencil from the panel at the pointer; at the plan limit the drop is refused and
 *    the reason is shown.
 *  - Keyboard (outside text fields): Delete/Backspace removes the selection, arrows nudge it
 *    (Shift: 10 px), Ctrl+D duplicates, Ctrl+C / Ctrl+V copy and paste, Esc deselects.
 */

import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  HostListener,
  afterNextRender,
  computed,
  inject,
  signal,
  viewChild
} from '@angular/core';
import { CanvasObjectDto } from '../../../core/models';
import { CanvasObjectContentComponent, objectBoxStyle } from '../../../shared/canvas-renderer/canvas-renderer.component';
import { BuilderStore } from '../state/builder.store';
import { CanvasUsageComponent } from './canvas-usage.component';
import {
  MAX_ZOOM,
  MIN_ZOOM,
  RESIZE_HANDLES,
  ResizeHandle,
  ZOOM_LEVELS,
  byZ,
  clamp,
  isCanvasObjectType,
  moveObject,
  objectLabel,
  resizeObject,
  toCanvasPoint
} from './canvas-model';
import { STENCIL_MIME } from './stencils-panel.component';

interface DragState {
  mode: 'move' | 'resize';
  handle?: ResizeHandle;
  pointerId: number;
  startX: number;
  startY: number;
  start: CanvasObjectDto;
  current: CanvasObjectDto;
}

@Component({
  selector: 'app-canvas-editor',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CanvasObjectContentComponent, CanvasUsageComponent],
  template: `
    @if (store.canvas(); as c) {
      <div class="bar">
        <button type="button" class="back" (click)="store.selectSection(null)" aria-label="Volver a la página">
          <i class="pi pi-arrow-left" aria-hidden="true"></i> Página
        </button>
        <strong class="title">{{ store.canvasSection()?.name || 'Lienzo' }}</strong>
        <app-canvas-usage />
        <span class="spacer"></span>
        <div class="zoom" role="group" aria-label="Zoom">
          <button type="button" (click)="zoomBy(-1)" [disabled]="zoom() <= minZoom" aria-label="Alejar" data-testid="zoom-out"><i class="pi pi-minus"></i></button>
          <span class="pct" data-testid="zoom-value">{{ zoomPct() }}%</span>
          <button type="button" (click)="zoomBy(1)" [disabled]="zoom() >= maxZoom" aria-label="Acercar" data-testid="zoom-in"><i class="pi pi-plus"></i></button>
          <button type="button" (click)="fit()" aria-label="Ajustar a la ventana">Ajustar</button>
        </div>
        @if (store.selectedObject(); as sel) {
          <button type="button" class="danger" (click)="store.removeCanvasObject(sel.id)" data-testid="canvas-delete" [attr.aria-label]="'Eliminar ' + label(sel)">
            <i class="pi pi-trash" aria-hidden="true"></i> Eliminar
          </button>
        }
      </div>

      @if (dropNotice(); as notice) {
        <div class="notice" role="alert">{{ notice }}</div>
      }

      <div class="viewport" #viewport>
        <div class="sizer" [style.width.px]="c.width * zoom()" [style.height.px]="c.height * zoom()">
          <div
            #artboard
            class="artboard"
            data-testid="canvas-artboard"
            role="application"
            aria-label="Lienzo. Selecciona un objeto y usa las flechas para moverlo o Suprimir para eliminarlo."
            [style.width.px]="c.width"
            [style.height.px]="c.height"
            [style.transform]="'scale(' + zoom() + ')'"
            [style.background]="c.background ?? '#ffffff'"
            (pointerdown)="onArtboardPointerDown($event)"
            (dragover)="onDragOver($event)"
            (dragleave)="dragOver.set(false)"
            (drop)="onDrop($event)"
            [class.drag-over]="dragOver()"
          >
            @for (o of objects(); track o.id) {
              @let d = shown(o);
              <div
                class="obj"
                tabindex="0"
                role="button"
                [attr.data-testid]="'canvas-object-' + o.type"
                [attr.data-object-id]="o.id"
                [attr.aria-label]="label(o)"
                [attr.aria-pressed]="store.selectedObjectId() === o.id"
                [class.selected]="store.selectedObjectId() === o.id"
                [style]="boxStyle(d)"
                [style.left.px]="d.x"
                [style.top.px]="d.y"
                [style.width.px]="d.width"
                [style.height.px]="d.height"
                (pointerdown)="startMove($event, o)"
                (focus)="store.selectObject(o.id)"
              >
                <app-canvas-object-content [object]="d" />
                @if (store.selectedObjectId() === o.id) {
                  @for (h of handles; track h) {
                    <span
                      class="handle"
                      [class]="'handle h-' + h"
                      [attr.data-testid]="'resize-' + h"
                      [style.width.px]="handleSize()"
                      [style.height.px]="handleSize()"
                      (pointerdown)="startResize($event, o, h)"
                    ></span>
                  }
                }
              </div>
            }
            @if (objects().length === 0) {
              <div class="empty">Arrastra aquí un elemento de Stencils o haz clic en él para agregarlo.</div>
            }
          </div>
        </div>
      </div>
    }
  `,
  styles: [`
    :host { display: flex; flex-direction: column; gap: 0.6rem; height: 100%; min-height: 0; }
    .bar { display: flex; flex-wrap: wrap; align-items: center; gap: 0.6rem; }
    .title { font-size: 0.9rem; color: #0f172a; }
    .spacer { flex: 1; }
    .bar button { border: 1px solid #cbd5e1; background: #fff; border-radius: 0.4rem; padding: 0.3rem 0.55rem; cursor: pointer; font: inherit; font-size: 0.8rem; color: #0f172a; }
    .bar button:disabled { opacity: 0.4; cursor: default; }
    .bar .danger { border-color: #fecaca; color: #b91c1c; }
    .zoom { display: inline-flex; align-items: center; gap: 0.25rem; }
    .pct { min-width: 3.2rem; text-align: center; font-size: 0.8rem; font-variant-numeric: tabular-nums; }
    .notice { background: #fef2f2; border: 1px solid #fecaca; color: #7f1d1d; border-radius: 0.45rem; padding: 0.45rem 0.7rem; font-size: 0.8rem; }
    .viewport { flex: 1; min-height: 320px; overflow: auto; background: #e2e8f0; border-radius: 0.6rem; padding: 1rem; }
    .sizer { position: relative; }
    .artboard { position: absolute; left: 0; top: 0; transform-origin: 0 0; box-shadow: 0 6px 24px rgba(15, 23, 42, 0.12); touch-action: none; user-select: none; }
    .artboard.drag-over { outline: 3px dashed #4f46e5; outline-offset: 4px; }
    .obj { position: absolute; box-sizing: border-box; display: flex; cursor: move; outline: none; }
    .obj:hover { box-shadow: 0 0 0 1px #a5b4fc; }
    .obj:focus-visible { box-shadow: 0 0 0 2px #4f46e5; }
    .obj.selected { box-shadow: 0 0 0 2px #4f46e5; }
    .handle { position: absolute; background: #fff; border: 2px solid #4f46e5; border-radius: 2px; box-sizing: border-box; transform: translate(-50%, -50%); z-index: 2; }
    .h-nw { left: 0; top: 0; cursor: nwse-resize; } .h-n { left: 50%; top: 0; cursor: ns-resize; } .h-ne { left: 100%; top: 0; cursor: nesw-resize; }
    .h-e { left: 100%; top: 50%; cursor: ew-resize; } .h-se { left: 100%; top: 100%; cursor: nwse-resize; } .h-s { left: 50%; top: 100%; cursor: ns-resize; }
    .h-sw { left: 0; top: 100%; cursor: nesw-resize; } .h-w { left: 0; top: 50%; cursor: ew-resize; }
    .empty { position: absolute; inset: 0; display: grid; place-items: center; color: #94a3b8; font-size: 1.1rem; pointer-events: none; text-align: center; padding: 2rem; }
  `]
})
export class CanvasEditorComponent {
  readonly store = inject(BuilderStore);
  readonly handles = RESIZE_HANDLES;
  readonly minZoom = MIN_ZOOM;
  readonly maxZoom = MAX_ZOOM;

  readonly zoom = signal(1);
  readonly zoomPct = computed(() => Math.round(this.zoom() * 100));
  /** Handles keep about 10 screen px whatever the zoom. */
  readonly handleSize = computed(() => 10 / this.zoom());
  readonly drag = signal<DragState | null>(null);
  readonly dragOver = signal(false);
  readonly dropNotice = signal<string | null>(null);
  readonly objects = computed(() => byZ(this.store.canvas()?.objects ?? []));

  private readonly viewport = viewChild<ElementRef<HTMLElement>>('viewport');
  private readonly artboard = viewChild<ElementRef<HTMLElement>>('artboard');
  private clipboard: CanvasObjectDto | null = null;

  constructor() {
    afterNextRender(() => this.fit());
  }

  label(o: CanvasObjectDto): string {
    return objectLabel(o);
  }

  /** The object as shown: the in-progress drag position while dragging it. */
  shown(o: CanvasObjectDto): CanvasObjectDto {
    const d = this.drag();
    return d && d.start.id === o.id ? d.current : o;
  }

  boxStyle(o: CanvasObjectDto): Record<string, string> {
    return objectBoxStyle(o, px => `${px}px`);
  }

  // ---- zoom -------------------------------------------------------------------

  setZoom(value: number): void {
    this.zoom.set(Math.round(clamp(value, MIN_ZOOM, MAX_ZOOM) * 100) / 100);
  }

  zoomBy(step: 1 | -1): void {
    const z = this.zoom();
    const next = step > 0 ? ZOOM_LEVELS.find(l => l > z + 0.001) : [...ZOOM_LEVELS].reverse().find(l => l < z - 0.001);
    this.setZoom(next ?? z);
  }

  /** Fits the canvas width in the visible area (never above 100%). */
  fit(): void {
    const canvas = this.store.canvas();
    const width = this.viewport()?.nativeElement.clientWidth ?? 0;
    if (!canvas || width <= 0) return;
    this.setZoom(Math.min(1, (width - 32) / canvas.width));
  }

  // ---- pointer: select, move, resize -----------------------------------------------

  onArtboardPointerDown(event: PointerEvent): void {
    if (event.target === this.artboard()?.nativeElement) this.store.selectObject(null);
  }

  startMove(event: PointerEvent, o: CanvasObjectDto): void {
    if (event.button !== 0) return;
    event.stopPropagation();
    this.store.selectObject(o.id);
    this.beginDrag(event, { mode: 'move', start: o });
  }

  startResize(event: PointerEvent, o: CanvasObjectDto, handle: ResizeHandle): void {
    if (event.button !== 0) return;
    event.stopPropagation();
    event.preventDefault();
    this.beginDrag(event, { mode: 'resize', handle, start: o });
  }

  private beginDrag(event: PointerEvent, state: Pick<DragState, 'mode' | 'handle' | 'start'>): void {
    this.drag.set({ ...state, pointerId: event.pointerId, startX: event.clientX, startY: event.clientY, current: state.start });
  }

  @HostListener('document:pointermove', ['$event'])
  onPointerMove(event: PointerEvent): void {
    const d = this.drag();
    const canvas = this.store.canvas();
    if (!d || !canvas || event.pointerId !== d.pointerId) return;
    // Screen deltas divided by the zoom are canvas deltas.
    const dx = (event.clientX - d.startX) / this.zoom();
    const dy = (event.clientY - d.startY) / this.zoom();
    const current = d.mode === 'move' ? moveObject(d.start, dx, dy, canvas) : resizeObject(d.start, d.handle!, dx, dy, canvas);
    this.drag.set({ ...d, current });
  }

  @HostListener('document:pointerup', ['$event'])
  @HostListener('document:pointercancel', ['$event'])
  onPointerUp(event: PointerEvent): void {
    const d = this.drag();
    if (!d || event.pointerId !== d.pointerId) return;
    this.drag.set(null);
    const { x, y, width, height } = d.current;
    if (x !== d.start.x || y !== d.start.y || width !== d.start.width || height !== d.start.height) {
      this.store.updateCanvasObject(d.start.id, { x, y, width, height });
    }
  }

  // ---- drop from Stencils -------------------------------------------------------------

  onDragOver(event: DragEvent): void {
    if (!event.dataTransfer?.types.includes(STENCIL_MIME)) return;
    if (!this.store.canAddObjects(1)) {
      // Not calling preventDefault refuses the drop (not-allowed cursor).
      event.dataTransfer.dropEffect = 'none';
      this.dropNotice.set(this.store.objectLimitMessage());
      return;
    }
    event.preventDefault();
    event.dataTransfer.dropEffect = 'copy';
    this.dragOver.set(true);
  }

  onDrop(event: DragEvent): void {
    this.dragOver.set(false);
    const type = event.dataTransfer?.getData(STENCIL_MIME);
    const board = this.artboard()?.nativeElement;
    if (!isCanvasObjectType(type) || !board) return;
    event.preventDefault();
    const point = toCanvasPoint(event.clientX, event.clientY, board.getBoundingClientRect(), this.zoom());
    const id = this.store.addCanvasObject(type, point);
    this.dropNotice.set(id ? null : this.store.objectLimitMessage());
  }

  // ---- keyboard -------------------------------------------------------------------

  @HostListener('window:keydown', ['$event'])
  onKeydown(event: KeyboardEvent): void {
    if (isEditable(event.target)) return; // typing in a field never deletes or moves objects
    const selected = this.store.selectedObject();
    const ctrl = event.ctrlKey || event.metaKey;
    const key = event.key;

    if (ctrl && key.toLowerCase() === 'v' && this.clipboard) {
      event.preventDefault();
      this.dropNotice.set(this.store.duplicateCanvasObject(this.clipboard) ? null : this.store.objectLimitMessage());
      return;
    }
    if (!selected) return;

    if (key === 'Delete' || key === 'Backspace') {
      event.preventDefault();
      this.store.removeCanvasObject(selected.id);
    } else if (key === 'Escape') {
      this.store.selectObject(null);
    } else if (ctrl && key.toLowerCase() === 'd') {
      event.preventDefault();
      this.dropNotice.set(this.store.duplicateCanvasObject(selected) ? null : this.store.objectLimitMessage());
    } else if (ctrl && key.toLowerCase() === 'c') {
      this.clipboard = structuredClone(selected);
    } else if (key.startsWith('Arrow')) {
      event.preventDefault();
      const step = event.shiftKey ? 10 : 1;
      const dx = key === 'ArrowLeft' ? -step : key === 'ArrowRight' ? step : 0;
      const dy = key === 'ArrowUp' ? -step : key === 'ArrowDown' ? step : 0;
      this.store.updateCanvasObject(selected.id, { x: selected.x + dx, y: selected.y + dy }, 'nudge');
    }
  }
}

function isEditable(target: EventTarget | null): boolean {
  const el = target as HTMLElement | null;
  return !!el && (el.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(el.tagName));
}
