import { ChangeDetectionStrategy, Component } from '@angular/core';

/** Shown when the operator's roles open no section of the panel. */
@Component({
  selector: 'app-platform-no-access',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="box" data-testid="no-access">
      <h1>Sin secciones disponibles</h1>
      <p>Tu acceso de plataforma no incluye ninguna sección de este panel. Pide a un superadmin que revise tus roles.</p>
    </section>
  `,
  styles: [`
    .box { max-width: 520px; margin: 3rem auto; background: #fff; border: 1px solid #e2e8f0; border-radius: 0.6rem; padding: 1.5rem; }
    h1 { font-size: 1.1rem; margin: 0 0 0.5rem; }
    p { margin: 0; color: #475569; font-size: 0.9rem; }
  `]
})
export class PlatformNoAccessComponent {}
