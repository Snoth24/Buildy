/**
 * Property inspector of the selected section. Fields are generated from the section
 * schema, so every SectionType of §3.10 gets texts, buttons, links, images, colors,
 * item lists (services, gallery, testimonials) and layout options without code.
 */

import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { CheckboxModule } from 'primeng/checkbox';
import { InputTextModule } from 'primeng/inputtext';
import { TextareaModule } from 'primeng/textarea';
import { MessageService } from 'primeng/api';
import { validateMediaFile } from '../../../core/utils/sanitizer.util';
import { FieldDef, ListDef, PADDING_PRESETS, getSectionSchema, normalizeListItems } from '../schema/section-schema';
import { BuilderStore } from '../state/builder.store';
import { fieldWarning } from './field-warnings';

interface ImageTarget {
  listKey?: string;
  index?: number;
  field: string;
}

@Component({
  selector: 'app-section-inspector',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [NgTemplateOutlet, FormsModule, ButtonModule, CheckboxModule, InputTextModule, TextareaModule],
  template: `
    @if (store.selectedSection(); as sec) {
      @if (schema(); as sch) {
        <div class="head">
          <i [class]="sch.icon"></i>
          <h3>{{ sch.label }}</h3>
        </div>

        <div class="form">
          <div class="field">
            <label for="sec-name">Nombre interno</label>
            <input id="sec-name" pInputText [ngModel]="sec.name ?? ''" (ngModelChange)="store.renameSection(sec.id, $event)" maxlength="80" />
          </div>

          <label class="check-row">
            <p-checkbox [ngModel]="sec.isVisible" (ngModelChange)="store.setSectionVisible(sec.id, $event)" [binary]="true" inputId="sec-visible" />
            <span>Sección visible en el sitio publicado</span>
          </label>

          <fieldset>
            <legend>Contenido</legend>
            @for (f of sch.fields; track f.key) {
              <ng-container *ngTemplateOutlet="fieldTpl; context: { $implicit: f, value: prop(f.key), target: { field: f.key } }" />
            }
          </fieldset>

          @for (list of sch.lists; track list.key) {
            <fieldset>
              <legend>{{ list.label }} ({{ items(list).length }}/{{ list.maxItems }})</legend>
              @for (item of items(list); track $index; let i = $index; let last = $last) {
                <div class="list-item">
                  <div class="list-item-head">
                    <strong>{{ list.itemLabel }} {{ i + 1 }}</strong>
                    <div class="mini-btns">
                      <button type="button" (click)="store.moveListItem(sec.id, list.key, i, i - 1)" [disabled]="i === 0" aria-label="Subir"><i class="pi pi-arrow-up"></i></button>
                      <button type="button" (click)="store.moveListItem(sec.id, list.key, i, i + 1)" [disabled]="last" aria-label="Bajar"><i class="pi pi-arrow-down"></i></button>
                      <button type="button" (click)="store.removeListItem(sec.id, list.key, i)" aria-label="Eliminar"><i class="pi pi-trash"></i></button>
                    </div>
                  </div>
                  @for (f of list.fields; track f.key) {
                    <ng-container *ngTemplateOutlet="fieldTpl; context: { $implicit: f, value: item[f.key] ?? '', target: { listKey: list.key, index: i, field: f.key } }" />
                  }
                </div>
              }
              <p-button
                [label]="'Agregar ' + list.itemLabel.toLowerCase()"
                icon="pi pi-plus"
                size="small"
                [outlined]="true"
                [disabled]="items(list).length >= list.maxItems"
                (onClick)="store.addListItem(sec.id, list.key)"
              />
            </fieldset>
          }

          <fieldset>
            <legend>Diseño</legend>
            <div class="field">
              <label for="sec-bg">Color de fondo</label>
              <div class="color-row">
                <input id="sec-bg" type="color" [ngModel]="sec.styles.backgroundColor || '#ffffff'" (ngModelChange)="store.updateStyle(sec.id, 'backgroundColor', $event)" />
                <input pInputText class="hex" [ngModel]="sec.styles.backgroundColor || ''" (ngModelChange)="setBackgroundHex(sec.id, $event)" placeholder="#ffffff" maxlength="7" />
              </div>
            </div>
            <div class="field">
              <span class="label">Espaciado</span>
              <div class="segmented" role="group" aria-label="Espaciado">
                @for (p of paddings; track p.value) {
                  <button type="button" [class.active]="(sec.styles.padding || '3rem 2rem') === p.value" (click)="store.updateStyle(sec.id, 'padding', p.value)">{{ p.label }}</button>
                }
              </div>
            </div>
          </fieldset>
        </div>

        <ng-template #fieldTpl let-f let-value="value" let-target="target">
          <div class="field">
            <label [for]="inputId(target)">{{ f.label }}</label>
            @switch (f.kind) {
              @case ('textarea') {
                <textarea pTextarea rows="3" [id]="inputId(target)" [ngModel]="value" (ngModelChange)="set(target, $event)" [attr.maxlength]="f.maxLength" [placeholder]="f.placeholder ?? ''"></textarea>
              }
              @case ('color') {
                <div class="color-row">
                  <input type="color" [id]="inputId(target)" [ngModel]="value || '#4f46e5'" (ngModelChange)="set(target, $event)" />
                  <input pInputText class="hex" [ngModel]="value" (ngModelChange)="setHex(target, $event)" placeholder="#4f46e5" maxlength="7" />
                </div>
              }
              @case ('image') {
                <div class="image-field">
                  @if (value) { <img [src]="value" alt="" class="thumb" /> }
                  <input pInputText [id]="inputId(target)" [ngModel]="value" (ngModelChange)="set(target, $event)" placeholder="https://…" [attr.maxlength]="f.maxLength" />
                  <div class="image-actions">
                    <label class="upload-btn">
                      <i class="pi pi-upload"></i> Subir
                      <input type="file" accept="image/jpeg,image/png,image/webp,image/gif" (change)="upload($event, target)" hidden />
                    </label>
                    @if (store.media().length > 0) {
                      <button type="button" class="link-btn" (click)="toggleLibrary(target)">
                        <i class="pi pi-images"></i> Biblioteca
                      </button>
                    }
                  </div>
                  @if (libraryFor() === inputId(target)) {
                    <div class="media-thumbs">
                      @for (m of store.media(); track m.id) {
                        <button type="button" (click)="set(target, m.url); libraryFor.set(null)" [title]="m.originalName">
                          <img [src]="m.thumbnailUrl || m.url" [alt]="m.alt || m.originalName" />
                        </button>
                      }
                    </div>
                  }
                </div>
              }
              @default {
                <input
                  pInputText
                  [id]="inputId(target)"
                  [type]="f.kind === 'email' ? 'email' : f.kind === 'phone' ? 'tel' : 'text'"
                  [ngModel]="value"
                  (ngModelChange)="set(target, $event)"
                  [attr.maxlength]="f.maxLength"
                  [placeholder]="f.placeholder ?? ''"
                />
              }
            }
            @if (warning(f, value); as w) { <small class="warn"><i class="pi pi-exclamation-triangle"></i> {{ w }}</small> }
          </div>
        </ng-template>
      }
    } @else {
      <div class="empty">
        <i class="pi pi-mouse"></i>
        <p>Selecciona una sección en el lienzo para editar sus textos, botones, imágenes, enlaces y colores.</p>
      </div>
    }
  `,
  styles: [`
    :host { display: block; }
    .head { display: flex; align-items: center; gap: 0.5rem; margin-bottom: 0.75rem; }
    .head i { color: #4f46e5; }
    h3 { margin: 0; font-size: 0.95rem; }
    .form { display: flex; flex-direction: column; gap: 0.85rem; }
    fieldset { border: 1px solid #e2e8f0; border-radius: 0.5rem; padding: 0.65rem; margin: 0; display: flex; flex-direction: column; gap: 0.7rem; }
    legend { font-size: 0.78rem; font-weight: 700; color: #475569; padding: 0 0.3rem; text-transform: uppercase; letter-spacing: 0.03em; }
    .field { display: flex; flex-direction: column; gap: 0.3rem; }
    .field label, .field .label { font-size: 0.8rem; font-weight: 600; }
    .field input[pInputText], .field textarea { width: 100%; }
    .check-row { display: flex; align-items: center; gap: 0.5rem; font-size: 0.85rem; cursor: pointer; }
    .color-row { display: flex; gap: 0.4rem; align-items: center; }
    .color-row input[type='color'] { width: 2.5rem; height: 2.2rem; padding: 0; border: 1px solid #cbd5e1; border-radius: 0.35rem; background: none; }
    .color-row .hex { flex: 1; font-family: monospace; }
    .warn { color: #b45309; font-size: 0.75rem; }
    .list-item { border: 1px dashed #cbd5e1; border-radius: 0.4rem; padding: 0.5rem; display: flex; flex-direction: column; gap: 0.5rem; }
    .list-item-head { display: flex; justify-content: space-between; align-items: center; font-size: 0.8rem; }
    .mini-btns button { background: none; border: none; cursor: pointer; color: #64748b; padding: 0.1rem 0.25rem; }
    .mini-btns button:hover:not(:disabled) { color: #4f46e5; }
    .mini-btns button:disabled { opacity: 0.35; cursor: default; }
    .image-field { display: flex; flex-direction: column; gap: 0.35rem; }
    .thumb { width: 100%; max-height: 110px; object-fit: cover; border-radius: 0.35rem; border: 1px solid #e2e8f0; }
    .image-actions { display: flex; gap: 0.5rem; }
    .upload-btn, .link-btn {
      display: inline-flex; align-items: center; gap: 0.35rem; padding: 0.35rem 0.65rem; border-radius: 0.4rem;
      background: #eef2ff; color: #4f46e5; font-size: 0.78rem; font-weight: 600; cursor: pointer; border: none; font-family: inherit;
    }
    .media-thumbs { display: grid; grid-template-columns: repeat(3, 1fr); gap: 0.35rem; }
    .media-thumbs button { padding: 0; border: 1px solid #e2e8f0; border-radius: 0.3rem; overflow: hidden; cursor: pointer; background: none; }
    .media-thumbs img { width: 100%; height: 48px; object-fit: cover; display: block; }
    .segmented { display: flex; border: 1px solid #cbd5e1; border-radius: 0.4rem; overflow: hidden; }
    .segmented button { flex: 1; border: none; background: #fff; padding: 0.35rem; font-size: 0.78rem; cursor: pointer; font-family: inherit; }
    .segmented button + button { border-left: 1px solid #cbd5e1; }
    .segmented button.active { background: #4f46e5; color: #fff; }
    .empty { text-align: center; color: #64748b; padding: 2rem 0.5rem; font-size: 0.85rem; }
    .empty i { font-size: 1.6rem; color: #a5b4fc; }
  `]
})
export class SectionInspectorComponent {
  readonly store = inject(BuilderStore);
  private readonly msg = inject(MessageService);

  readonly paddings = PADDING_PRESETS;
  readonly libraryFor = signal<string | null>(null);
  readonly schema = computed(() => getSectionSchema(this.store.selectedSection()?.type ?? ''));

  prop(key: string): string {
    const value = this.store.selectedSection()?.props[key];
    return typeof value === 'string' ? value : value == null ? '' : String(value);
  }

  items(list: ListDef): Record<string, string>[] {
    return normalizeListItems(this.store.selectedSection()?.props[list.key], list);
  }

  inputId(target: ImageTarget): string {
    const sec = this.store.selectedSection();
    return target.listKey ? `f-${sec?.id}-${target.listKey}-${target.index}-${target.field}` : `f-${sec?.id}-${target.field}`;
  }

  warning(field: FieldDef, value: string): string | null {
    return fieldWarning(field, value, this.store.selectedSection());
  }

  set(target: ImageTarget, value: string): void {
    const sec = this.store.selectedSection();
    if (!sec) return;
    if (target.listKey !== undefined && target.index !== undefined) {
      this.store.updateListItem(sec.id, target.listKey, target.index, target.field, value);
    } else {
      this.store.updateProp(sec.id, target.field, value);
    }
  }

  /** Hex text inputs only commit complete, valid colors. */
  setHex(target: ImageTarget, value: string): void {
    const hex = toHex(value);
    if (hex) this.set(target, hex);
  }

  setBackgroundHex(sectionId: string, value: string): void {
    const hex = toHex(value);
    if (hex) this.store.updateStyle(sectionId, 'backgroundColor', hex);
  }

  toggleLibrary(target: ImageTarget): void {
    const id = this.inputId(target);
    this.libraryFor.set(this.libraryFor() === id ? null : id);
  }

  upload(event: Event, target: ImageTarget): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    const error = validateMediaFile(file);
    if (error) {
      this.msg.add({ severity: 'error', summary: 'Archivo no válido', detail: error });
      return;
    }
    this.store.uploadMedia(file).subscribe({
      next: media => this.set(target, media.url),
      error: () => this.msg.add({ severity: 'error', summary: 'Error', detail: 'No se pudo subir la imagen.' })
    });
  }
}

function toHex(value: string): string | null {
  const v = (value ?? '').trim();
  return /^#[0-9a-f]{6}$/i.test(v) ? v.toLowerCase() : null;
}
