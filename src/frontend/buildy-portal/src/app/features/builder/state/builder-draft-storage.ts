/**
 * Local draft persistence for the builder (recuperación de cambios).
 *
 * Every unsaved edit is mirrored to localStorage together with the server version
 * (page.updatedAt) it was based on. On reload the builder compares that base with the
 * current server version to decide whether the draft can be restored safely or whether
 * the server changed meanwhile (simple conflict).
 */

import { Injectable } from '@angular/core';
import { SectionDto } from '../../../core/models';

export interface LocalDraft {
  siteId: string;
  pageId: string;
  /** When the draft was written (ISO). */
  savedAt: string;
  /** page.updatedAt of the server version the edits started from. */
  baseUpdatedAt: string;
  sections: SectionDto[];
}

const PREFIX = 'buildy.builder.draft.v1';

@Injectable({ providedIn: 'root' })
export class BuilderDraftStorage {
  private get storage(): Storage | null {
    try {
      return typeof localStorage === 'undefined' ? null : localStorage;
    } catch {
      return null;
    }
  }

  key(siteId: string, pageId: string): string {
    return `${PREFIX}.${siteId}.${pageId}`;
  }

  read(siteId: string, pageId: string): LocalDraft | null {
    const storage = this.storage;
    if (!storage) return null;
    const raw = storage.getItem(this.key(siteId, pageId));
    if (!raw) return null;
    try {
      const parsed = JSON.parse(raw) as Partial<LocalDraft>;
      if (
        parsed?.siteId === siteId &&
        parsed.pageId === pageId &&
        typeof parsed.savedAt === 'string' &&
        typeof parsed.baseUpdatedAt === 'string' &&
        Array.isArray(parsed.sections)
      ) {
        return parsed as LocalDraft;
      }
    } catch {
      // corrupted entry: fall through and remove it
    }
    storage.removeItem(this.key(siteId, pageId));
    return null;
  }

  write(draft: LocalDraft): void {
    try {
      this.storage?.setItem(this.key(draft.siteId, draft.pageId), JSON.stringify(draft));
    } catch {
      // Quota exceeded or storage disabled: autosave to the server still works.
    }
  }

  remove(siteId: string, pageId: string): void {
    this.storage?.removeItem(this.key(siteId, pageId));
  }
}
