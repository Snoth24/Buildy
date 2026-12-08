/**
 * Canvas (Stencils) rendering without innerHTML.
 *
 *  - CanvasObjectContentComponent: the inside of one object (text, control look). Positioning and
 *    box styles (fill, border, radius, opacity, rotation) are applied by the host element.
 *  - CanvasRendererComponent: a whole canvas scaled to its container, the way the published page
 *    shows it (positions in %, font sizes in container units). Used by the builder preview.
 *
 * Values come from sanitized canvas props: hex colors and numbers only.
 */

import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { CanvasObjectDto, CanvasPropsDto } from '../../core/models';
import { byZ, sanitizeCanvasProps } from '../../features/builder/canvas-editor/canvas-model';

@Component({
  selector: 'app-canvas-object-content',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let o = object();
    @switch (o.type) {
      @case ('heading') { <span class="txt heading">{{ o.text }}</span> }
      @case ('text') { <span class="txt">{{ o.text }}</span> }
      @case ('note') { <span class="txt note">{{ o.text }}</span> }
      @case ('label') { <span class="txt label">{{ o.text }}</span> }
      @case ('link') { <span class="txt link">{{ o.text }}</span> }
      @case ('button') { <span class="txt button">{{ o.text }}</span> }
      @case ('select') {
        <span class="control"><span class="grow">{{ o.text || o.options?.[0] || 'Selecciona' }}</span><i class="pi pi-chevron-down"></i></span>
      }
      @case ('checkbox') {
        <span class="choice"><i class="pi" [class.pi-check-square]="o.checked" [class.pi-stop]="!o.checked"></i>{{ o.text }}</span>
      }
      @case ('radio') {
        <span class="radio">
          @if (o.text) { <strong>{{ o.text }}</strong> }
          @for (opt of o.options ?? []; track $index; let first = $first) {
            <span class="choice"><i class="pi" [class.pi-circle-fill]="first && o.checked" [class.pi-circle]="!(first && o.checked)"></i>{{ opt }}</span>
          } @empty {
            <span class="choice"><i class="pi" [class.pi-circle-fill]="o.checked" [class.pi-circle]="!o.checked"></i></span>
          }
        </span>
      }
      @case ('textarea') { <span class="control area placeholder">{{ o.text }}</span> }
      @case ('text-input') { <span class="control placeholder">{{ o.text }}</span> }
    }
  `,
  styles: [`
    :host { display: flex; width: 100%; height: 100%; align-items: center; overflow: hidden; pointer-events: none; }
    .txt { white-space: pre-line; overflow-wrap: anywhere; line-height: 1.25; width: 100%; }
    .heading { font-weight: 700; }
    .note { align-self: flex-start; padding: 0.6em; }
    .link { text-decoration: underline; }
    .button { text-align: center; font-weight: 600; }
    .control { display: flex; align-items: center; gap: 0.4em; width: 100%; height: 100%; padding: 0 0.45em; box-sizing: border-box; }
    .control .grow { flex: 1; }
    .area { align-items: flex-start; padding-top: 0.35em; }
    .placeholder { color: #94a3b8; }
    .choice { display: inline-flex; align-items: center; gap: 0.45em; }
    .radio { display: flex; flex-direction: column; gap: 0.2em; }
  `]
})
export class CanvasObjectContentComponent {
  readonly object = input.required<CanvasObjectDto>();
}

/** Box styles of an object; `unit` turns canvas px into CSS (px in the editor, cqw in the preview). */
export function objectBoxStyle(o: CanvasObjectDto, unit: (px: number) => string): Record<string, string> {
  const style: Record<string, string> = {
    'font-size': unit(o.fontSize),
    'z-index': String(o.z)
  };
  if (o.fill) style['background'] = o.fill;
  if (o.color) style['color'] = o.color;
  if (o.strokeWidth > 0) style['border'] = `${o.strokeWidth}px solid ${o.stroke ?? '#0f172a'}`;
  if (o.radius > 0) style['border-radius'] = unit(o.radius);
  if (o.opacity < 1) style['opacity'] = String(o.opacity);
  if (o.rotation) style['transform'] = `rotate(${o.rotation}deg)`;
  return style;
}

@Component({
  selector: 'app-canvas-renderer',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CanvasObjectContentComponent],
  template: `
    @let c = canvas();
    <div class="cv" [style.aspect-ratio]="c.width + ' / ' + c.height" [style.background]="c.background ?? null" role="presentation">
      @for (o of objects(); track o.id) {
        <div
          class="co"
          [style]="boxStyle(o)"
          [style.left.%]="(o.x / c.width) * 100"
          [style.top.%]="(o.y / c.height) * 100"
          [style.width.%]="(o.width / c.width) * 100"
          [style.height.%]="(o.height / c.height) * 100"
        >
          <app-canvas-object-content [object]="o" />
        </div>
      } @empty {
        <div class="empty">Lienzo vacío: selecciónalo para agregar objetos desde Stencils.</div>
      }
    </div>
  `,
  styles: [`
    :host { display: block; }
    .cv { position: relative; width: 100%; container-type: inline-size; overflow: hidden; border: 1px dashed #e2e8f0; }
    .co { position: absolute; box-sizing: border-box; display: flex; overflow: hidden; }
    .empty { position: absolute; inset: 0; display: grid; place-items: center; color: #94a3b8; font-size: 0.85rem; }
  `]
})
export class CanvasRendererComponent {
  readonly props = input<Record<string, unknown> | null | undefined>(null);

  readonly canvas = computed<CanvasPropsDto>(() => sanitizeCanvasProps(this.props()));
  readonly objects = computed(() => byZ(this.canvas().objects));

  boxStyle(o: CanvasObjectDto): Record<string, string> {
    const width = this.canvas().width;
    return objectBoxStyle(o, px => `${(px / width) * 100}cqw`);
  }
}
