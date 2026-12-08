/**
 * "Plan: {nombre} — {actual}/{límite} objetos" for the website, with an upgrade call to action
 * when the limit is reached. The count is the working copy (all pages); it equals the saved
 * usage once changes are saved. The limit comes from the API (Billing catalog).
 */

import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { BuilderStore } from '../state/builder.store';

@Component({
  selector: 'app-canvas-usage',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  template: `
    <div class="usage" [class.full]="store.objectLimitReached()" data-testid="canvas-usage" role="status" aria-live="polite">
      <span class="count">{{ text() }}</span>
      @if (store.objectLimitReached()) {
        <a class="cta" routerLink="/billing" data-testid="canvas-upgrade">Mejorar plan</a>
      }
    </div>
  `,
  styles: [`
    .usage { display: inline-flex; align-items: center; gap: 0.6rem; font-size: 0.8rem; color: #334155;
      background: #f1f5f9; border: 1px solid #e2e8f0; border-radius: 999px; padding: 0.25rem 0.75rem; }
    .usage.full { background: #fef2f2; border-color: #fecaca; color: #991b1b; }
    .count { white-space: nowrap; }
    .cta { font-weight: 600; color: #fff; background: #4f46e5; border-radius: 999px; padding: 0.15rem 0.65rem; text-decoration: none; white-space: nowrap; }
    .cta:hover, .cta:focus-visible { background: #4338ca; }
  `]
})
export class CanvasUsageComponent {
  readonly store = inject(BuilderStore);

  /** "Plan: Free — 12/400 objetos" (no limit configured: "12 objetos"). */
  readonly text = computed(() => {
    const plan = this.store.objectPlanName();
    const limit = this.store.objectLimit();
    const count = limit === null ? `${this.store.siteObjectCount()} objetos` : `${this.store.siteObjectCount()}/${limit} objetos`;
    return plan ? `Plan: ${plan} — ${count}` : count;
  });
}
