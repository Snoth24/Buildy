/**
 * BuilderStore — signal-based state of the visual builder (Tarea 9).
 *
 * Responsibilities:
 *  - working copy of the site pages and their sections, selection and viewport;
 *  - section editing operations (add, drag & drop reorder, duplicate, delete, props,
 *    lists, colors, visibility) with undo/redo;
 *  - debounced autosave to the server, mirrored to a local draft on every change;
 *  - change recovery: local drafts newer than the server are offered on load;
 *  - simple conflict handling: before saving a page the server version is compared with
 *    the version the edits were based on (page.updatedAt). If someone else saved in the
 *    meantime (or the API answers 409) the user chooses "keep mine" or "use server".
 *
 * Provided at BuilderComponent level: one instance per open builder.
 */

import { DestroyRef, Injectable, computed, inject, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { Observable, firstValueFrom, forkJoin, tap } from 'rxjs';
import {
  CanvasObjectDto,
  CanvasObjectType,
  CanvasObjectUsageDto,
  CanvasPropsDto,
  MediaFileDto,
  PageDto,
  SectionDto,
  SectionStylesDto,
  SectionType,
  WebsiteDto
} from '../../../core/models';
import {
  Point,
  clampObject,
  copyCanvasObject,
  countPropsObjects,
  countSiteObjects,
  createCanvasObject,
  nextZ,
  sanitizeCanvasProps
} from '../canvas-editor/canvas-model';
import { BuilderDataSource } from '../data/builder-data-source';
import { ListDef, getSectionSchema, normalizeListItems } from '../schema/section-schema';
import { sanitizeSections } from '../utils/section-sanitizer';
import { newId } from '../utils/ids';
import { BuilderDraftStorage } from './builder-draft-storage';

export type Viewport = 'desktop' | 'tablet' | 'mobile';
export type SaveState = 'saved' | 'dirty' | 'saving' | 'error' | 'conflict';

export interface RecoverableDraft {
  pageId: string;
  pageTitle: string;
  savedAt: string;
  /** True when the server version changed after the draft was started. */
  serverChanged: boolean;
  sections: SectionDto[];
}

export interface PageConflict {
  pageId: string;
  pageTitle: string;
  server: PageDto;
}

interface HistoryEntry {
  pageId: string;
  sections: SectionDto[];
}

const HISTORY_LIMIT = 100;
const COALESCE_MS = 1000;

@Injectable()
export class BuilderStore {
  private readonly data = inject(BuilderDataSource);
  private readonly drafts = inject(BuilderDraftStorage);

  /** Autosave debounce. Public so tests can shorten it. */
  autosaveDelayMs = 1500;

  readonly siteId = signal('');
  readonly website = signal<WebsiteDto | null>(null);
  readonly pages = signal<PageDto[]>([]);
  readonly media = signal<MediaFileDto[]>([]);
  readonly loading = signal(false);
  readonly loadError = signal<string | null>(null);

  readonly activePageId = signal<string | null>(null);
  readonly selectedSectionId = signal<string | null>(null);
  readonly viewport = signal<Viewport>('desktop');
  readonly previewMode = signal(false);

  readonly dirtyPageIds = signal<ReadonlySet<string>>(new Set());
  readonly saving = signal(false);
  readonly lastError = signal<string | null>(null);
  readonly lastSavedAt = signal<string | null>(null);
  readonly conflict = signal<PageConflict | null>(null);
  readonly recoverableDrafts = signal<RecoverableDraft[]>([]);
  readonly canUndo = signal(false);
  readonly canRedo = signal(false);

  readonly activePage = computed(() => {
    const pages = this.pages();
    return pages.find(p => p.id === this.activePageId()) ?? pages[0] ?? null;
  });
  readonly sections = computed(() => this.activePage()?.sections ?? []);
  readonly selectedSection = computed(
    () => this.sections().find(s => s.id === this.selectedSectionId()) ?? null
  );
  readonly hasUnsavedChanges = computed(() => this.dirtyPageIds().size > 0);

  // ---- Canvas (Stencils) ----------------------------------------------------
  /** Selected object of the selected canvas section. */
  readonly selectedObjectId = signal<string | null>(null);
  /** Plan limit and saved count from the API (GET …/canvas-objects/usage). */
  readonly objectUsage = signal<CanvasObjectUsageDto | null>(null);
  /** Why the last add/duplicate/paste was blocked (limit reached), shown next to the stencils. */
  readonly objectNotice = signal<string | null>(null);

  /** The selected section when it is a canvas: the editor switches to the canvas editor. */
  readonly canvasSection = computed(() => {
    const section = this.selectedSection();
    return section?.type === 'canvas' ? section : null;
  });
  readonly canvas = computed<CanvasPropsDto | null>(() => {
    const section = this.canvasSection();
    return section ? sanitizeCanvasProps(section.props) : null;
  });
  readonly selectedObject = computed(
    () => this.canvas()?.objects.find(o => o.id === this.selectedObjectId()) ?? null
  );
  /** Objects of every page of the working copy: equals the saved usage once everything is saved. */
  readonly siteObjectCount = computed(() => countSiteObjects(this.pages()));
  readonly objectLimit = computed(() => this.objectUsage()?.limit ?? null);
  readonly objectPlanName = computed(() => this.objectUsage()?.planName ?? null);
  /** At or over the limit (a plan change can leave a site over it): nothing can be added. */
  readonly objectLimitReached = computed(() => {
    const limit = this.objectLimit();
    return limit !== null && this.siteObjectCount() >= limit;
  });
  readonly saveState = computed<SaveState>(() => {
    if (this.conflict()) return 'conflict';
    if (this.saving()) return 'saving';
    if (this.lastError()) return 'error';
    return this.dirtyPageIds().size > 0 ? 'dirty' : 'saved';
  });

  private baseVersions: Record<string, string> = {};
  private past: HistoryEntry[] = [];
  private future: HistoryEntry[] = [];
  private lastCoalesce: { key: string; at: number } | null = null;
  private autosaveTimer: ReturnType<typeof setTimeout> | null = null;
  private inflight: Promise<boolean> | null = null;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.clearAutosave());
  }

  // ---------------------------------------------------------------------------
  // Loading & recovery
  // ---------------------------------------------------------------------------

  load(siteId: string): void {
    this.siteId.set(siteId);
    this.loading.set(true);
    this.loadError.set(null);

    forkJoin({ website: this.data.getWebsite(siteId), pages: this.data.getPages(siteId) }).subscribe({
      next: ({ website, pages }) => {
        const normalized = pages.map(p => ({ ...p, sections: sortByOrder(p.sections ?? []) }));
        this.website.set(website);
        this.pages.set(normalized);
        this.baseVersions = Object.fromEntries(normalized.map(p => [p.id, p.updatedAt]));
        const home = normalized.find(p => p.isHome) ?? normalized[0];
        if (home) this.selectPage(home.id);
        this.recoverableDrafts.set(this.findRecoverableDrafts(siteId, normalized));
        this.loading.set(false);
      },
      error: (err: unknown) => {
        this.loadError.set(errorMessage(err, 'No se pudo cargar el sitio.'));
        this.loading.set(false);
      }
    });

    this.data.getMedia(siteId).subscribe({
      next: items => this.media.set(items),
      error: () => this.media.set([])
    });

    this.loadCanvasUsage();
  }

  /** Refreshes the plan limit and saved object count (after loading and after saves). */
  loadCanvasUsage(): void {
    const siteId = this.siteId();
    if (!siteId) return;
    this.data.getCanvasUsage(siteId).subscribe({
      next: usage => this.objectUsage.set(usage),
      // Without usage the counter shows no limit; the API still enforces it on save.
      error: () => undefined
    });
  }

  restoreDraft(pageId: string): void {
    const draft = this.recoverableDrafts().find(d => d.pageId === pageId);
    if (!draft) return;
    this.recoverableDrafts.update(list => list.filter(d => d.pageId !== pageId));
    this.selectPage(pageId);
    this.commit(pageId, draft.sections);
  }

  discardDraft(pageId: string): void {
    this.drafts.remove(this.siteId(), pageId);
    this.recoverableDrafts.update(list => list.filter(d => d.pageId !== pageId));
  }

  // ---------------------------------------------------------------------------
  // Navigation & selection
  // ---------------------------------------------------------------------------

  selectPage(pageId: string): void {
    const page = this.pages().find(p => p.id === pageId);
    if (!page) return;
    this.activePageId.set(pageId);
    this.selectedSectionId.set(page.sections[0]?.id ?? null);
    this.selectedObjectId.set(null);
  }

  selectSection(sectionId: string | null): void {
    if (sectionId !== this.selectedSectionId()) this.selectedObjectId.set(null);
    this.selectedSectionId.set(sectionId);
    this.objectNotice.set(null);
  }

  // ---------------------------------------------------------------------------
  // Canvas (Stencils) — operate on the selected canvas section
  // ---------------------------------------------------------------------------

  selectObject(objectId: string | null): void {
    this.selectedObjectId.set(objectId);
  }

  /** True when `count` more objects fit in the plan limit (the API checks again on save). */
  canAddObjects(count = 1): boolean {
    const limit = this.objectLimit();
    return limit === null || this.siteObjectCount() + count <= limit;
  }

  /** Message shown when adding is blocked by ObjectsPerWebsite. */
  objectLimitMessage(): string {
    const limit = this.objectLimit();
    const plan = this.objectPlanName() ?? 'actual';
    return `Alcanzaste el límite de ${limit ?? 0} objetos por sitio del plan ${plan}. ` +
      'Elimina objetos o mejora tu plan para agregar más.';
  }

  /** Adds an object from a stencil; centered on `at` (a drop) or cascaded near the top left. */
  addCanvasObject(type: CanvasObjectType, at?: Point): string | null {
    const section = this.canvasSection();
    const canvas = this.canvas();
    if (!section || !canvas) return null;
    if (!this.canAddObjects(1)) {
      this.objectNotice.set(this.objectLimitMessage());
      return null;
    }
    const obj = createCanvasObject(type, canvas, at);
    this.setCanvas(section.id, { ...canvas, objects: [...canvas.objects, obj] });
    this.selectedObjectId.set(obj.id);
    this.objectNotice.set(null);
    return obj.id;
  }

  /** Changes an object; the result is kept inside the canvas. Typing in a field coalesces in history. */
  updateCanvasObject(objectId: string, patch: Partial<Omit<CanvasObjectDto, 'id' | 'type'>>, coalesceKey?: string): void {
    const section = this.canvasSection();
    const canvas = this.canvas();
    const current = canvas?.objects.find(o => o.id === objectId);
    if (!section || !canvas || !current) return;
    const next = clampObject({ ...current, ...patch }, canvas);
    this.setCanvas(
      section.id,
      { ...canvas, objects: canvas.objects.map(o => (o.id === objectId ? next : o)) },
      coalesceKey ? `${section.id}:o:${objectId}:${coalesceKey}` : undefined
    );
  }

  removeCanvasObject(objectId: string): void {
    const section = this.canvasSection();
    const canvas = this.canvas();
    if (!section || !canvas || !canvas.objects.some(o => o.id === objectId)) return;
    this.setCanvas(section.id, { ...canvas, objects: canvas.objects.filter(o => o.id !== objectId) });
    if (this.selectedObjectId() === objectId) this.selectedObjectId.set(null);
    this.objectNotice.set(null);
  }

  /** Duplicates (or pastes) an object: a new id, offset, in front. Blocked at the limit. */
  duplicateCanvasObject(source: CanvasObjectDto): string | null {
    const section = this.canvasSection();
    const canvas = this.canvas();
    if (!section || !canvas) return null;
    if (!this.canAddObjects(1)) {
      this.objectNotice.set(this.objectLimitMessage());
      return null;
    }
    const copy = copyCanvasObject(source, canvas);
    this.setCanvas(section.id, { ...canvas, objects: [...canvas.objects, copy] });
    this.selectedObjectId.set(copy.id);
    return copy.id;
  }

  bringToFront(objectId: string): void {
    const canvas = this.canvas();
    if (canvas) this.updateCanvasObject(objectId, { z: nextZ(canvas.objects) });
  }

  sendToBack(objectId: string): void {
    const canvas = this.canvas();
    if (!canvas) return;
    const section = this.canvasSection()!;
    // Shift the others forward so the object can take z = 0.
    this.setCanvas(section.id, {
      ...canvas,
      objects: canvas.objects.map(o => (o.id === objectId ? { ...o, z: 0 } : { ...o, z: o.z + 1 }))
    });
  }

  /** Canvas settings (design height, background). */
  updateCanvasSettings(patch: Partial<Pick<CanvasPropsDto, 'height' | 'background'>>): void {
    const section = this.canvasSection();
    const canvas = this.canvas();
    if (!section || !canvas) return;
    const next = sanitizeCanvasProps({ ...canvas, ...patch });
    // A lower canvas moves objects up so they stay inside (sanitize clamps them).
    this.setCanvas(section.id, next, `${section.id}:canvas:${Object.keys(patch).join(',')}`);
  }

  private setCanvas(sectionId: string, canvas: CanvasPropsDto, coalesceKey?: string): void {
    // Same rules as the API (ranges, colors, safe links): what is saved is always valid.
    this.patchSection(sectionId, s => ({ ...s, props: { ...sanitizeCanvasProps(canvas) } }), coalesceKey);
  }

  addPage(title: string): Observable<PageDto> {
    const cleanTitle = title.trim() || `Página ${this.pages().length + 1}`;
    const slug = uniqueSlug(cleanTitle, this.pages().map(p => p.slug));
    return this.data.createPage(this.siteId(), { title: cleanTitle, slug }).pipe(
      tap(created => {
        const page = { ...created, sections: sortByOrder(created.sections ?? []) };
        this.baseVersions[page.id] = page.updatedAt;
        this.pages.update(list => [...list, page]);
        this.selectPage(page.id);
      })
    );
  }

  // ---------------------------------------------------------------------------
  // Section operations (active page)
  // ---------------------------------------------------------------------------

  addSection(type: SectionType, index?: number): string | null {
    const page = this.activePage();
    const schema = getSectionSchema(type);
    if (!page || !schema) return null;
    const now = new Date().toISOString();
    const section: SectionDto = {
      id: newId(),
      pageId: page.id,
      type,
      order: 0,
      name: schema.label,
      props: schema.defaults(),
      styles: schema.defaultStyles(),
      components: [],
      isVisible: true,
      createdAt: now,
      updatedAt: now
    };
    const at = clampIndex(index ?? page.sections.length, page.sections.length);
    const next = [...page.sections];
    next.splice(at, 0, section);
    this.commit(page.id, next);
    this.selectedSectionId.set(section.id);
    return section.id;
  }

  /** Inserts after the selected section, or at the end when nothing is selected. */
  addSectionAfterSelection(type: SectionType): string | null {
    const idx = this.sections().findIndex(s => s.id === this.selectedSectionId());
    return this.addSection(type, idx >= 0 ? idx + 1 : undefined);
  }

  moveSection(from: number, to: number): void {
    const page = this.activePage();
    if (!page) return;
    const len = page.sections.length;
    if (from < 0 || from >= len || to < 0 || to >= len || from === to) return;
    const next = [...page.sections];
    const [moved] = next.splice(from, 1);
    next.splice(to, 0, moved);
    this.commit(page.id, next);
  }

  duplicateSection(sectionId: string): void {
    const page = this.activePage();
    const idx = page?.sections.findIndex(s => s.id === sectionId) ?? -1;
    if (!page || idx < 0) return;
    const source = page.sections[idx];
    // A copied canvas copies its objects: they count against ObjectsPerWebsite.
    const objects = source.type === 'canvas' ? countPropsObjects(source.props) : 0;
    if (objects > 0 && !this.canAddObjects(objects)) {
      this.objectNotice.set(this.objectLimitMessage());
      return;
    }
    const now = new Date().toISOString();
    const copy: SectionDto = {
      ...structuredClone(source),
      ...(source.type === 'canvas' ? { props: withNewObjectIds(source.props) } : {}),
      id: newId(),
      name: source.name ? `${source.name} (copia)` : undefined,
      createdAt: now,
      updatedAt: now
    };
    const next = [...page.sections];
    next.splice(idx + 1, 0, copy);
    this.commit(page.id, next);
    this.selectedSectionId.set(copy.id);
  }

  removeSection(sectionId: string): void {
    const page = this.activePage();
    const idx = page?.sections.findIndex(s => s.id === sectionId) ?? -1;
    if (!page || idx < 0) return;
    const next = page.sections.filter(s => s.id !== sectionId);
    this.commit(page.id, next);
    if (this.selectedSectionId() === sectionId) {
      this.selectedSectionId.set(next[Math.min(idx, next.length - 1)]?.id ?? null);
    }
  }

  setSectionVisible(sectionId: string, visible: boolean): void {
    this.patchSection(sectionId, s => ({ ...s, isVisible: visible }));
  }

  renameSection(sectionId: string, name: string): void {
    this.patchSection(sectionId, s => ({ ...s, name }), `${sectionId}:name`);
  }

  updateProp(sectionId: string, key: string, value: unknown): void {
    this.patchSection(sectionId, s => ({ ...s, props: { ...s.props, [key]: value } }), `${sectionId}:p:${key}`);
  }

  updateStyle<K extends keyof SectionStylesDto>(sectionId: string, key: K, value: SectionStylesDto[K]): void {
    this.patchSection(sectionId, s => ({ ...s, styles: { ...s.styles, [key]: value } }), `${sectionId}:s:${key}`);
  }

  addListItem(sectionId: string, listKey: string): void {
    this.patchList(sectionId, listKey, (items, list) =>
      items.length >= list.maxItems ? items : [...items, list.newItem()]
    );
  }

  updateListItem(sectionId: string, listKey: string, index: number, field: string, value: string): void {
    this.patchList(
      sectionId,
      listKey,
      items => items.map((item, i) => (i === index ? { ...item, [field]: value } : item)),
      `${sectionId}:l:${listKey}:${index}:${field}`
    );
  }

  removeListItem(sectionId: string, listKey: string, index: number): void {
    this.patchList(sectionId, listKey, items => items.filter((_, i) => i !== index));
  }

  moveListItem(sectionId: string, listKey: string, from: number, to: number): void {
    this.patchList(sectionId, listKey, items => {
      if (to < 0 || to >= items.length || from === to) return items;
      const next = [...items];
      const [moved] = next.splice(from, 1);
      next.splice(to, 0, moved);
      return next;
    });
  }

  // ---------------------------------------------------------------------------
  // Undo / redo
  // ---------------------------------------------------------------------------

  undo(): void {
    const entry = this.past.pop();
    if (!entry) return;
    this.future.push({ pageId: entry.pageId, sections: this.pageSections(entry.pageId) });
    this.applyHistory(entry);
  }

  redo(): void {
    const entry = this.future.pop();
    if (!entry) return;
    this.past.push({ pageId: entry.pageId, sections: this.pageSections(entry.pageId) });
    this.applyHistory(entry);
  }

  // ---------------------------------------------------------------------------
  // Saving, conflicts & publishing
  // ---------------------------------------------------------------------------

  /** Saves every dirty page now. Resolves false on error or conflict. */
  flush(): Promise<boolean> {
    this.clearAutosave();
    if (this.inflight) {
      return this.inflight.then(() => this.flush());
    }
    if (this.conflict()) return Promise.resolve(false);
    if (this.dirtyPageIds().size === 0) return Promise.resolve(true);
    this.inflight = this.saveDirtyPages().finally(() => (this.inflight = null));
    return this.inflight;
  }

  /** Conflict resolution: overwrite the server with the local version. */
  keepLocalVersion(): Promise<boolean> {
    const c = this.conflict();
    if (!c) return Promise.resolve(true);
    this.baseVersions[c.pageId] = c.server.updatedAt;
    this.conflict.set(null);
    this.writeDraft(c.pageId);
    return this.flush();
  }

  /** Conflict resolution: discard local edits of that page and load the server version. */
  useServerVersion(): void {
    const c = this.conflict();
    if (!c) return;
    this.baseVersions[c.pageId] = c.server.updatedAt;
    this.replacePage({ ...c.server, sections: sortByOrder(c.server.sections ?? []) });
    this.markClean(c.pageId);
    this.drafts.remove(this.siteId(), c.pageId);
    this.conflict.set(null);
    this.ensureSelection();
    if (this.dirtyPageIds().size > 0) this.scheduleAutosave();
  }

  async publish(): Promise<WebsiteDto | null> {
    const saved = await this.flush();
    if (!saved) return null;
    const site = await firstValueFrom(this.data.publish(this.siteId()));
    this.website.set(site);
    return site;
  }

  uploadMedia(file: File): Observable<MediaFileDto> {
    return this.data.uploadMedia(file, this.siteId()).pipe(tap(m => this.media.update(list => [m, ...list])));
  }

  // ---------------------------------------------------------------------------
  // Internals
  // ---------------------------------------------------------------------------

  private patchSection(sectionId: string, fn: (s: SectionDto) => SectionDto, coalesceKey?: string): void {
    const page = this.activePage();
    if (!page || !page.sections.some(s => s.id === sectionId)) return;
    const now = new Date().toISOString();
    this.commit(
      page.id,
      page.sections.map(s => (s.id === sectionId ? { ...fn(s), updatedAt: now } : s)),
      coalesceKey
    );
  }

  private patchList(
    sectionId: string,
    listKey: string,
    fn: (items: Record<string, string>[], list: ListDef) => Record<string, string>[],
    coalesceKey?: string
  ): void {
    const section = this.sections().find(s => s.id === sectionId);
    const list = section ? findList(section.type, listKey) : null;
    if (!section || !list) return;
    const items = normalizeListItems(section.props[listKey], list);
    const next = fn(items, list);
    if (next === items) return;
    this.updatePropWithKey(sectionId, listKey, next, coalesceKey);
  }

  private updatePropWithKey(sectionId: string, key: string, value: unknown, coalesceKey?: string): void {
    this.patchSection(sectionId, s => ({ ...s, props: { ...s.props, [key]: value } }), coalesceKey);
  }

  /** Applies a new section list to a page, recording history, draft and autosave. */
  private commit(pageId: string, sections: SectionDto[], coalesceKey?: string): void {
    const previous = this.pageSections(pageId);
    const now = Date.now();
    const coalesce =
      !!coalesceKey &&
      this.lastCoalesce?.key === coalesceKey &&
      now - this.lastCoalesce.at < COALESCE_MS;
    if (!coalesce) {
      this.past.push({ pageId, sections: previous });
      if (this.past.length > HISTORY_LIMIT) this.past.shift();
    }
    this.lastCoalesce = coalesceKey ? { key: coalesceKey, at: now } : null;
    this.future = [];
    this.setPageSections(pageId, sections);
    this.afterChange(pageId);
  }

  private applyHistory(entry: HistoryEntry): void {
    this.lastCoalesce = null;
    if (this.activePage()?.id !== entry.pageId) this.activePageId.set(entry.pageId);
    this.setPageSections(entry.pageId, entry.sections);
    this.ensureSelection();
    this.afterChange(entry.pageId);
  }

  private afterChange(pageId: string): void {
    this.canUndo.set(this.past.length > 0);
    this.canRedo.set(this.future.length > 0);
    this.dirtyPageIds.update(set => new Set(set).add(pageId));
    this.writeDraft(pageId);
    this.scheduleAutosave();
  }

  private setPageSections(pageId: string, sections: SectionDto[]): void {
    const normalized = sections.map((s, order) => (s.order === order ? s : { ...s, order }));
    this.pages.update(list => list.map(p => (p.id === pageId ? { ...p, sections: normalized } : p)));
  }

  private replacePage(page: PageDto): void {
    this.pages.update(list => list.map(p => (p.id === page.id ? page : p)));
  }

  private pageSections(pageId: string): SectionDto[] {
    return this.pages().find(p => p.id === pageId)?.sections ?? [];
  }

  private ensureSelection(): void {
    const sections = this.sections();
    if (!sections.some(s => s.id === this.selectedSectionId())) {
      this.selectedSectionId.set(sections[0]?.id ?? null);
    }
  }

  private markClean(pageId: string): void {
    this.dirtyPageIds.update(set => {
      const next = new Set(set);
      next.delete(pageId);
      return next;
    });
  }

  private writeDraft(pageId: string): void {
    this.drafts.write({
      siteId: this.siteId(),
      pageId,
      savedAt: new Date().toISOString(),
      baseUpdatedAt: this.baseVersions[pageId] ?? '',
      sections: this.pageSections(pageId)
    });
  }

  private scheduleAutosave(): void {
    this.clearAutosave();
    if (this.conflict()) return;
    this.autosaveTimer = setTimeout(() => void this.flush(), this.autosaveDelayMs);
  }

  private clearAutosave(): void {
    if (this.autosaveTimer) {
      clearTimeout(this.autosaveTimer);
      this.autosaveTimer = null;
    }
  }

  private async saveDirtyPages(): Promise<boolean> {
    this.saving.set(true);
    try {
      for (const pageId of [...this.dirtyPageIds()]) {
        if (!(await this.savePage(pageId))) return false;
      }
      // The counter follows what the server saved (objects added or deleted).
      this.loadCanvasUsage();
      return true;
    } finally {
      this.saving.set(false);
    }
  }

  private async savePage(pageId: string): Promise<boolean> {
    const page = this.pages().find(p => p.id === pageId);
    if (!page) {
      this.markClean(pageId);
      return true;
    }
    const sent = page.sections;
    const base = this.baseVersions[pageId];

    try {
      const server = await firstValueFrom(this.data.getPage(pageId));
      if (base && server.updatedAt !== base) {
        this.conflict.set({ pageId, pageTitle: page.title, server });
        return false;
      }

      const saved = await firstValueFrom(this.data.saveSections(pageId, sanitizeSections(sent, pageId)));
      this.baseVersions[pageId] = saved.updatedAt;
      this.lastError.set(null);
      this.lastSavedAt.set(new Date().toISOString());

      if (this.pageSections(pageId) === sent) {
        // No edits while saving: adopt the server copy (it may have sanitized content or assigned ids).
        this.replacePage({ ...this.pages().find(p => p.id === pageId)!, updatedAt: saved.updatedAt, sections: sortByOrder(saved.sections ?? sent) });
        this.markClean(pageId);
        this.drafts.remove(this.siteId(), pageId);
        this.ensureSelection();
      } else {
        // Edited during the request: keep the newer local copy and save it again.
        this.writeDraft(pageId);
        this.scheduleAutosave();
      }
      return true;
    } catch (err: unknown) {
      if (err instanceof HttpErrorResponse && (err.status === 409 || err.status === 412)) {
        try {
          const server = await firstValueFrom(this.data.getPage(pageId));
          this.conflict.set({ pageId, pageTitle: page.title, server });
          return false;
        } catch {
          // fall through to generic error
        }
      }
      if (err instanceof HttpErrorResponse && err.status === 403) {
        // ObjectsPerWebsite (or another plan limit) rejected the save: refresh the real usage.
        this.loadCanvasUsage();
        this.objectNotice.set(
          'El servidor rechazó el guardado porque el sitio superaría el límite de objetos de tu plan. ' +
            'Elimina objetos para poder guardar o mejora tu plan.'
        );
      }
      this.lastError.set(errorMessage(err, 'No se pudieron guardar los cambios.'));
      return false;
    }
  }

  private findRecoverableDrafts(siteId: string, pages: PageDto[]): RecoverableDraft[] {
    const result: RecoverableDraft[] = [];
    for (const page of pages) {
      const draft = this.drafts.read(siteId, page.id);
      if (!draft) continue;
      const sections = sanitizeSections(draft.sections, page.id);
      if (sameContent(sections, sanitizeSections(page.sections, page.id))) {
        this.drafts.remove(siteId, page.id);
        continue;
      }
      result.push({
        pageId: page.id,
        pageTitle: page.title,
        savedAt: draft.savedAt,
        serverChanged: draft.baseUpdatedAt !== page.updatedAt,
        sections
      });
    }
    return result;
  }
}

/** Canvas props with new object ids (a copied canvas must not share identities). */
function withNewObjectIds(props: Record<string, unknown>): Record<string, unknown> {
  const canvas = sanitizeCanvasProps(props);
  return { ...canvas, objects: canvas.objects.map(o => ({ ...o, id: newId() })) };
}

function findList(type: SectionType, listKey: string): ListDef | null {
  return getSectionSchema(type)?.lists.find(l => l.key === listKey) ?? null;
}

function sortByOrder(sections: SectionDto[]): SectionDto[] {
  return [...sections].sort((a, b) => (a.order ?? 0) - (b.order ?? 0));
}

function clampIndex(index: number, length: number): number {
  return Math.max(0, Math.min(index, length));
}

/** Compares content ignoring timestamps. */
function sameContent(a: SectionDto[], b: SectionDto[]): boolean {
  const strip = (list: SectionDto[]) =>
    JSON.stringify(list.map(({ createdAt: _c, updatedAt: _u, ...rest }) => rest));
  return strip(a) === strip(b);
}

export { newId };

export function slugify(value: string): string {
  return value
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, 60);
}

function uniqueSlug(title: string, existing: string[]): string {
  const base = slugify(title) || 'pagina';
  let slug = base;
  for (let i = 2; existing.includes(slug); i++) slug = `${base}-${i}`;
  return slug;
}

function errorMessage(err: unknown, fallback: string): string {
  if (err instanceof HttpErrorResponse) {
    const problem = err.error as { detail?: string; title?: string } | null;
    return problem?.detail || problem?.title || fallback;
  }
  return fallback;
}
