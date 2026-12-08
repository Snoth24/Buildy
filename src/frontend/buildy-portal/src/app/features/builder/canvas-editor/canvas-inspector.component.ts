/**
 * Canvas inspector (right panel while a canvas section is selected).
 *  - Object selected: position, size, rotation, content (text, link, options, checked) and
 *    appearance (fill, border, opacity, radius, font); duplicate, order and delete actions.
 *  - Nothing selected: canvas settings (name, visibility, height, background) and an accessible
 *    list of objects (select one to edit it from the keyboard).
 * Numeric fields commit on change and are clamped by the store; text fields coalesce in history.
 */

import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { CanvasObjectDto } from '../../../core/models';
import { BuilderStore } from '../state/builder.store';
import { CANVAS_RULES, byZ, getStencil, objectLabel } from './canvas-model';

type NumericKey = 'x' | 'y' | 'width' | 'height' | 'rotation' | 'strokeWidth' | 'opacity' | 'radius' | 'fontSize';

const TEXT_TYPES = new Set(['note', 'text', 'label', 'link', 'heading', 'button', 'select', 'checkbox', 'radio', 'textarea', 'text-input']);
const HREF_TYPES = new Set(['link', 'button']);
const OPTION_TYPES = new Set(['select', 'radio']);
const CHECK_TYPES = new Set(['checkbox', 'radio']);

@Component({
  selector: 'app-canvas-inspector',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (store.selectedObject(); as o) {
      <h3>{{ stencilLabel(o) }}</h3>

      <fieldset>
        <legend>Posición y tamaño</legend>
        <div class="grid2">
          <label>X <input type="number" data-testid="prop-x" [value]="o.x" (change)="num(o, 'x', $event)" /></label>
          <label>Y <input type="number" data-testid="prop-y" [value]="o.y" (change)="num(o, 'y', $event)" /></label>
          <label>Ancho <input type="number" data-testid="prop-width" min="4" [value]="o.width" (change)="num(o, 'width', $event)" /></label>
          <label>Alto <input type="number" data-testid="prop-height" min="4" [value]="o.height" (change)="num(o, 'height', $event)" /></label>
          <label>Rotación (°) <input type="number" min="-360" max="360" [value]="o.rotation" (change)="num(o, 'rotation', $event)" /></label>
        </div>
      </fieldset>

      @if (hasText(o)) {
        <fieldset>
          <legend>Contenido</legend>
          <label class="full">{{ o.type === 'textarea' || o.type === 'text-input' ? 'Texto de ejemplo' : 'Texto' }}
            <textarea rows="2" data-testid="prop-text" [maxLength]="rules.maxText" [value]="o.text ?? ''"
              (input)="store.updateCanvasObject(o.id, { text: value($event) }, 'text')"></textarea>
          </label>
          @if (hasHref(o)) {
            <label class="full">Enlace (https://, mailto:, tel:, #sección)
              <input type="text" [value]="o.href ?? ''" (change)="store.updateCanvasObject(o.id, { href: value($event) })" />
            </label>
          }
          @if (hasOptions(o)) {
            <label class="full">Opciones (una por línea)
              <textarea rows="3" [value]="(o.options ?? []).join('\n')" (change)="options(o, $event)"></textarea>
            </label>
          }
          @if (hasChecked(o)) {
            <label class="check"><input type="checkbox" [checked]="!!o.checked" (change)="store.updateCanvasObject(o.id, { checked: checked($event) })" /> Marcado</label>
          }
        </fieldset>
      }

      <fieldset>
        <legend>Apariencia</legend>
        <div class="grid2">
          <label>Relleno <input type="color" [value]="o.fill ?? '#ffffff'" (change)="store.updateCanvasObject(o.id, { fill: value($event) })" /></label>
          <label>Borde <input type="color" [value]="o.stroke ?? '#000000'" (change)="store.updateCanvasObject(o.id, { stroke: value($event) })" /></label>
          <label>Grosor borde <input type="number" min="0" max="20" [value]="o.strokeWidth" (change)="num(o, 'strokeWidth', $event)" /></label>
          <label>Opacidad <input type="number" min="0" max="1" step="0.05" [value]="o.opacity" (change)="num(o, 'opacity', $event)" /></label>
          <label>Radio <input type="number" min="0" max="500" [value]="o.radius" (change)="num(o, 'radius', $event)" /></label>
          @if (hasText(o)) {
            <label>Tamaño letra <input type="number" min="8" max="120" [value]="o.fontSize" (change)="num(o, 'fontSize', $event)" /></label>
            <label>Color texto <input type="color" [value]="o.color ?? '#0f172a'" (change)="store.updateCanvasObject(o.id, { color: value($event) })" /></label>
          }
        </div>
        @if (o.fill) {
          <button type="button" class="link" (click)="store.updateCanvasObject(o.id, { fill: undefined })">Quitar relleno</button>
        }
      </fieldset>

      <div class="actions">
        <button type="button" (click)="store.duplicateCanvasObject(o)" [disabled]="store.objectLimitReached()" [attr.aria-label]="'Duplicar ' + label(o)">Duplicar</button>
        <button type="button" (click)="store.bringToFront(o.id)" [attr.aria-label]="'Traer al frente ' + label(o)">Al frente</button>
        <button type="button" (click)="store.sendToBack(o.id)" [attr.aria-label]="'Enviar al fondo ' + label(o)">Al fondo</button>
        <button type="button" class="danger" data-testid="inspector-delete" (click)="store.removeCanvasObject(o.id)" [attr.aria-label]="'Eliminar ' + label(o)">
          <i class="pi pi-trash" aria-hidden="true"></i> Eliminar
        </button>
      </div>
      <button type="button" class="link" (click)="store.selectObject(null)">Ajustes del lienzo</button>
    } @else if (store.canvasSection(); as s) {
      <h3>Lienzo</h3>
      @if (store.canvas(); as c) {
        <fieldset>
          <legend>Ajustes</legend>
          <label class="full">Nombre <input type="text" [value]="s.name" (input)="store.renameSection(s.id, value($event))" /></label>
          <label class="check"><input type="checkbox" [checked]="s.isVisible" (change)="store.setSectionVisible(s.id, checked($event))" /> Visible</label>
          <div class="grid2">
            <label>Alto (px) <input type="number" [min]="rules.minHeight" [max]="rules.maxHeight" [value]="c.height"
              (change)="store.updateCanvasSettings({ height: number($event) })" /></label>
            <label>Fondo <input type="color" [value]="c.background ?? '#ffffff'" (change)="store.updateCanvasSettings({ background: value($event) })" /></label>
          </div>
        </fieldset>

        <fieldset>
          <legend>Objetos ({{ c.objects.length }})</legend>
          @if (c.objects.length) {
            <ul class="objects">
              @for (o of ordered(c.objects); track o.id) {
                <li><button type="button" (click)="store.selectObject(o.id)">{{ label(o) }}</button></li>
              }
            </ul>
          } @else {
            <p class="muted">Este lienzo aún no tiene objetos.</p>
          }
        </fieldset>
      }
    }
  `,
  styles: [`
    :host { display: block; font-size: 0.82rem; }
    h3 { margin: 0 0 0.6rem; font-size: 0.95rem; }
    fieldset { border: 1px solid #e2e8f0; border-radius: 0.5rem; padding: 0.55rem 0.7rem 0.7rem; margin: 0 0 0.75rem; min-width: 0; }
    legend { font-weight: 600; color: #334155; padding: 0 0.3rem; }
    label { display: flex; flex-direction: column; gap: 0.2rem; color: #475569; min-width: 0; }
    .full { margin-top: 0.45rem; }
    .check { flex-direction: row; align-items: center; gap: 0.4rem; margin-top: 0.45rem; }
    .grid2 { display: grid; grid-template-columns: repeat(auto-fill, minmax(110px, 1fr)); gap: 0.5rem; }
    input[type=number], input[type=text], textarea { width: 100%; box-sizing: border-box; border: 1px solid #cbd5e1; border-radius: 0.35rem; padding: 0.3rem 0.4rem; font: inherit; }
    input[type=color] { width: 100%; height: 2rem; border: 1px solid #cbd5e1; border-radius: 0.35rem; padding: 0.1rem; background: #fff; }
    .actions { display: flex; flex-wrap: wrap; gap: 0.4rem; margin-bottom: 0.5rem; }
    .actions button { border: 1px solid #cbd5e1; background: #fff; border-radius: 0.4rem; padding: 0.35rem 0.6rem; cursor: pointer; font: inherit; }
    .actions button:disabled { opacity: 0.5; cursor: not-allowed; }
    .actions .danger { border-color: #fecaca; color: #b91c1c; }
    .link { border: none; background: none; color: #4f46e5; cursor: pointer; padding: 0.2rem 0; font: inherit; text-decoration: underline; }
    .objects { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 0.2rem; max-height: 240px; overflow-y: auto; }
    .objects button { width: 100%; text-align: left; border: 1px solid transparent; background: #f8fafc; border-radius: 0.35rem; padding: 0.3rem 0.45rem; cursor: pointer; font: inherit; }
    .objects button:hover, .objects button:focus-visible { border-color: #4f46e5; }
    .muted { color: #64748b; margin: 0; }
  `]
})
export class CanvasInspectorComponent {
  readonly store = inject(BuilderStore);
  readonly rules = CANVAS_RULES;

  label(o: CanvasObjectDto): string {
    return objectLabel(o);
  }

  stencilLabel(o: CanvasObjectDto): string {
    return getStencil(o.type)?.label ?? o.type;
  }

  ordered(objects: CanvasObjectDto[]): CanvasObjectDto[] {
    return byZ(objects);
  }

  hasText(o: CanvasObjectDto): boolean { return TEXT_TYPES.has(o.type); }
  hasHref(o: CanvasObjectDto): boolean { return HREF_TYPES.has(o.type); }
  hasOptions(o: CanvasObjectDto): boolean { return OPTION_TYPES.has(o.type); }
  hasChecked(o: CanvasObjectDto): boolean { return CHECK_TYPES.has(o.type); }

  value(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  checked(event: Event): boolean {
    return (event.target as HTMLInputElement).checked;
  }

  number(event: Event): number {
    return Number((event.target as HTMLInputElement).value);
  }

  num(o: CanvasObjectDto, key: NumericKey, event: Event): void {
    const value = this.number(event);
    if (Number.isFinite(value)) this.store.updateCanvasObject(o.id, { [key]: value });
  }

  options(o: CanvasObjectDto, event: Event): void {
    const options = this.value(event).split('\n').map(s => s.trim()).filter(Boolean);
    this.store.updateCanvasObject(o.id, { options });
  }
}
