import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { TagModule } from 'primeng/tag';
import { MessageService } from 'primeng/api';
import { AuthService } from '../../../core/auth/auth.service';
import { TenantService } from '../../../core/services/tenant.service';

@Component({
  selector: 'app-profile',
  standalone: true,
  imports: [ReactiveFormsModule, ButtonModule, InputTextModule, TagModule],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Mi Perfil</h1>
        <p class="page-subtitle">Administra tu nombre visible y revisa tu rol y permisos en el tenant activo</p>
      </div>
    </div>

    <div class="profile-grid">
      <section class="surface-card">
        <h2>Datos de la cuenta</h2>
        <form [formGroup]="form" (ngSubmit)="save()" class="form-stack">
          <div class="field">
            <label for="displayName">Nombre visible</label>
            <input id="displayName" pInputText formControlName="displayName" />
          </div>

          <div class="field">
            <label for="email">Correo electrónico</label>
            <input id="email" pInputText [value]="user()?.email ?? ''" disabled />
          </div>

          <div class="actions">
            <p-button
              type="submit"
              label="Guardar cambios"
              icon="pi pi-check"
              [loading]="saving()"
              [disabled]="form.invalid || saving()"
            />
          </div>
        </form>
      </section>

      <section class="surface-card">
        <h2>Tenant y Permisos</h2>
        @if (tenant()) {
          <div class="meta-block">
            <div class="meta-label">Organización</div>
            <div class="meta-value">{{ tenant()!.name }} ({{ tenant()!.slug }})</div>
          </div>
        }
        @if (user()) {
          <div class="meta-block">
            <div class="meta-label">Tenant ID</div>
            <div class="meta-value"><code>{{ user()!.tenantId }}</code></div>
          </div>
          <div class="meta-block">
            <div class="meta-label">Rol en el tenant</div>
            <div class="tag-list">
              <p-tag [value]="user()!.role" severity="info" />
            </div>
          </div>
        }
        <div class="meta-block">
          <div class="meta-label">Permisos derivados</div>
          <div class="tag-list">
            @for (perm of permissions(); track perm) {
              <p-tag [value]="perm" severity="secondary" />
            }
          </div>
        </div>
      </section>
    </div>
  `,
  styles: [`
    .profile-grid {
      display: grid;
      grid-template-columns: 1.2fr 1fr;
      gap: 1.25rem;
    }
    h2 { margin: 0 0 1rem; font-size: 1.1rem; }
    .form-stack { display: flex; flex-direction: column; gap: 1rem; }
    .field { display: flex; flex-direction: column; gap: 0.35rem; }
    .field label { font-size: 0.85rem; font-weight: 600; }
    .meta-block { margin-bottom: 1rem; }
    .meta-label { font-size: 0.8rem; color: #64748b; margin-bottom: 0.35rem; }
    .meta-value { font-weight: 600; }
    .tag-list { display: flex; flex-wrap: wrap; gap: 0.4rem; }
    @media (max-width: 900px) {
      .profile-grid { grid-template-columns: 1fr; }
    }
  `]
})
export class ProfileComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly authService = inject(AuthService);
  private readonly tenantService = inject(TenantService);
  private readonly messageService = inject(MessageService);

  readonly user = this.authService.user;
  readonly tenant = this.tenantService.currentTenant;
  readonly permissions = this.authService.permissions;
  readonly saving = signal(false);

  readonly form = this.fb.nonNullable.group({
    displayName: ['', [Validators.required, Validators.maxLength(200)]]
  });

  ngOnInit(): void {
    const u = this.user();
    if (u) {
      this.form.patchValue({ displayName: u.displayName });
    }
    this.authService.loadProfile().subscribe({
      next: profile => {
        this.form.patchValue({ displayName: profile.displayName });
      }
    });
  }

  save(): void {
    if (this.form.invalid) return;
    this.saving.set(true);
    this.authService.updateProfile(this.form.getRawValue()).subscribe({
      next: () => {
        this.saving.set(false);
        this.messageService.add({
          severity: 'success',
          summary: 'Perfil actualizado',
          detail: 'Tu nombre visible ha sido guardado.'
        });
      },
      error: () => this.saving.set(false)
    });
  }
}
