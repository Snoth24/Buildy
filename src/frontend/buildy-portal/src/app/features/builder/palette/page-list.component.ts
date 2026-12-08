/**
 * Pages of the site: switch the page being edited or create a new one
 * (the API validates PlanLimit.PagesPerWebsite and answers with ProblemDetails).
 */

import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { BuilderStore } from '../state/builder.store';

@Component({
  selector: 'app-builder-page-list',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, ButtonModule, InputTextModule],
  template: `
    <div class="head">
      <h3>Páginas</h3>
      <p-button icon="pi pi-plus" size="small" [text]="true" (onClick)="adding.set(!adding())" ariaLabel="Agregar página" />
    </div>

    @if (adding()) {
      <form class="add-form" (ngSubmit)="create()">
        <input pInputText name="title" [(ngModel)]="newTitle" placeholder="Nombre de la página" maxlength="80" autofocus />
        <p-button type="submit" label="Crear" size="small" [loading]="creating()" />
      </form>
      @if (error()) { <small class="error">{{ error() }}</small> }
    }

    <div class="pages">
      @for (p of store.pages(); track p.id) {
        <button
          type="button"
          class="page-pill"
          [class.active]="store.activePage()?.id === p.id"
          (click)="store.selectPage(p.id)"
        >
          <i class="pi" [class.pi-home]="p.isHome" [class.pi-file]="!p.isHome"></i>
          <span>{{ p.title }}</span>
          @if (store.dirtyPageIds().has(p.id)) { <span class="dot" title="Cambios sin guardar"></span> }
        </button>
      }
    </div>
  `,
  styles: [`
    :host { display: block; }
    .head { display: flex; justify-content: space-between; align-items: center; }
    h3 { margin: 0; font-size: 0.95rem; }
    .add-form { display: flex; gap: 0.35rem; margin: 0.4rem 0; }
    .add-form input { flex: 1; min-width: 0; }
    .error { color: #b91c1c; font-size: 0.75rem; }
    .pages { display: flex; flex-direction: column; gap: 0.35rem; margin-top: 0.4rem; }
    .page-pill {
      display: flex;
      align-items: center;
      gap: 0.45rem;
      text-align: left;
      padding: 0.45rem 0.65rem;
      border: 1px solid #e2e8f0;
      border-radius: 0.45rem;
      background: #fff;
      cursor: pointer;
      font-family: inherit;
      color: #0f172a;
    }
    .page-pill.active { background: #eef2ff; border-color: #4f46e5; color: #4f46e5; font-weight: 600; }
    .page-pill span:first-of-type { flex: 1; }
    .dot { width: 0.5rem; height: 0.5rem; border-radius: 50%; background: #f59e0b; }
  `]
})
export class PageListComponent {
  readonly store = inject(BuilderStore);
  readonly adding = signal(false);
  readonly creating = signal(false);
  readonly error = signal<string | null>(null);
  newTitle = '';

  create(): void {
    this.creating.set(true);
    this.error.set(null);
    this.store.addPage(this.newTitle).subscribe({
      next: () => {
        this.creating.set(false);
        this.adding.set(false);
        this.newTitle = '';
      },
      error: (err: unknown) => {
        this.creating.set(false);
        const problem = err instanceof HttpErrorResponse ? (err.error as { detail?: string } | null) : null;
        this.error.set(problem?.detail ?? 'No se pudo crear la página.');
      }
    });
  }
}
