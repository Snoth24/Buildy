/**
 * Confirmation dialog of a critical platform action: states the effect, requires a reason of
 * 5-500 characters (stored in the audit) and an explicit acknowledgement. The host runs the
 * call on (confirmed) and closes it, or keeps it open with an error message.
 */

import { ChangeDetectionStrategy, Component, computed, effect, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';

export const REASON_MIN = 5;
export const REASON_MAX = 500;

export interface ReasonDialogAction {
  title: string;
  effect: string;
  /** Who or what is affected, e.g. "Tenant Veterinaria Patitas". */
  target: string;
  danger?: boolean;
}

@Component({
  selector: 'app-reason-dialog',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, ButtonModule, DialogModule],
  template: `
    <p-dialog [visible]="!!action()" (visibleChange)="$event || cancel()" [modal]="true" [closable]="!busy()"
              [header]="action()?.title ?? ''" [style]="{ width: 'min(520px, 95vw)' }">
      @if (action(); as a) {
        <p class="effect" data-testid="dialog-effect">{{ a.effect }}</p>
        <p class="target">{{ a.target }}</p>
        <label class="full">Motivo (obligatorio, queda en la auditoría)
          <textarea rows="3" [maxLength]="max" [ngModel]="reason()" (ngModelChange)="reason.set($event ?? '')" name="reason" data-testid="dialog-reason"></textarea>
        </label>
        <label class="check">
          <input type="checkbox" [ngModel]="acknowledged()" (ngModelChange)="acknowledged.set(!!$event)" name="ack" data-testid="dialog-ack" />
          Entiendo el efecto de esta acción
        </label>
        @if (error(); as e) { <p class="error" role="alert" data-testid="dialog-error">{{ e }}</p> }
        <div class="actions">
          <p-button label="Volver" [text]="true" (onClick)="cancel()" [disabled]="busy()" />
          <p-button [label]="busy() ? 'Procesando…' : 'Confirmar acción'" [severity]="a.danger ? 'danger' : 'primary'"
                    (onClick)="submit()" [disabled]="!canRun()" data-testid="dialog-run" />
        </div>
      }
    </p-dialog>
  `,
  styles: [`
    .effect { margin-top: 0; }
    .target { font-size: 0.8rem; color: #64748b; }
    label { display: flex; flex-direction: column; gap: 0.2rem; font-size: 0.8rem; color: #475569; margin-top: 0.5rem; }
    label.check { flex-direction: row; align-items: center; gap: 0.4rem; }
    textarea { width: 100%; box-sizing: border-box; border: 1px solid #cbd5e1; border-radius: 0.4rem; padding: 0.4rem 0.5rem; font: inherit; }
    .error { color: #b91c1c; font-size: 0.85rem; }
    .actions { display: flex; justify-content: flex-end; gap: 0.5rem; margin-top: 1rem; }
  `]
})
export class ReasonDialogComponent {
  readonly action = input<ReasonDialogAction | null>(null);
  readonly busy = input(false);
  readonly error = input<string | null>(null);
  readonly confirmed = output<string>();
  readonly cancelled = output<void>();

  readonly max = REASON_MAX;
  readonly reason = signal('');
  readonly acknowledged = signal(false);
  readonly canRun = computed(() => {
    const length = this.reason().trim().length;
    return !this.busy() && this.acknowledged() && length >= REASON_MIN && length <= REASON_MAX;
  });

  constructor() {
    // A new action always starts empty.
    effect(() => {
      this.action();
      this.reason.set('');
      this.acknowledged.set(false);
    });
  }

  submit(): void {
    if (this.canRun()) this.confirmed.emit(this.reason().trim());
  }

  cancel(): void {
    if (!this.busy()) this.cancelled.emit();
  }
}
