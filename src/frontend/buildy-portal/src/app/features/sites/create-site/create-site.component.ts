import { Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { TextareaModule } from 'primeng/textarea';
import { TagModule } from 'primeng/tag';
import { MessageService } from 'primeng/api';
import { BuildyApiService } from '../../../core/services/buildy-api.service';
import { AuthService } from '../../../core/auth/auth.service';
import { TenantService } from '../../../core/services/tenant.service';
import { PERMISSIONS, PlanDto, TemplateDto } from '../../../core/models';

@Component({
  selector: 'app-create-site',
  standalone: true,
  imports: [ReactiveFormsModule, ButtonModule, InputTextModule, TextareaModule, TagModule],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Creación Guiada de Sitio</h1>
        <p class="page-subtitle">Elige tu plan, selecciona una plantilla profesional y comienza a editar en segundos</p>
      </div>
      <p-button label="Prefiero usar Laby AI" icon="pi pi-sparkles" severity="help" [outlined]="true" (onClick)="goAi()" />
    </div>

    <!-- Stepper header (Angular Signals + PrimeNG) -->
    <div class="wizard-steps">
      <button type="button" class="step-pill" [class.active]="currentStep() === 1" [class.done]="currentStep() > 1" (click)="goToStep(1)">
        <span class="step-num">1</span>
        <span>Plan ({{ selectedPlan()?.displayName || 'Actual' }})</span>
      </button>
      <button type="button" class="step-pill" [class.active]="currentStep() === 2" [class.done]="currentStep() > 2" (click)="goToStep(2)">
        <span class="step-num">2</span>
        <span>Plantilla ({{ selectedTemplate()?.displayName || 'En blanco' }})</span>
      </button>
      <button type="button" class="step-pill" [class.active]="currentStep() === 3" (click)="goToStep(3)">
        <span class="step-num">3</span>
        <span>Nombre y Subdominio</span>
      </button>
    </div>

    @if (currentStep() === 1) {
      <section class="surface-card">
        <div class="step-head">
          <div>
            <h2>Paso 1: Confirma o elige tu plan</h2>
            <p class="muted">Puedes empezar gratis y escalar en cualquier momento.</p>
          </div>
          <p-button data-testid="plans-continue" label="Continuar a plantillas" icon="pi pi-arrow-right" (onClick)="confirmPlanAndContinue()" [loading]="changingPlan()" />
        </div>

        <div class="plan-picker">
          @for (plan of plans(); track plan.id) {
            <button
              type="button"
              class="picker-card"
              [class.selected]="selectedPlanId() === plan.id"
              [attr.data-testid]="'plan-card-' + plan.id"
              (click)="selectPlan(plan)"
            >
              <div class="picker-top">
                <strong>{{ plan.displayName }}</strong>
                @if (plan.isPopular) {
                  <p-tag value="Recomendado" severity="warn" />
                }
              </div>
              <div class="plan-price">\${{ plan.priceMonthly }} {{ plan.currency }}/mes</div>
              <span class="picker-sub">
                {{ plan.limits.websites }} sitio(s) · {{ plan.limits.storageMb }} MB · {{ plan.limits.customDomains }} dominio(s) propio(s)
              </span>
            </button>
          }
        </div>
      </section>
    }

    @if (currentStep() === 2) {
      <section class="surface-card">
        <div class="step-head">
          <div>
            <h2>Paso 2: Elige tu plantilla de negocio</h2>
            <p class="muted">Todas incluyen páginas editables, WhatsApp y formularios de contacto.</p>
          </div>
          <div class="step-nav">
            <p-button label="Atrás" severity="secondary" [outlined]="true" (onClick)="goToStep(1)" />
            <p-button data-testid="templates-continue" label="Continuar" icon="pi pi-arrow-right" (onClick)="goToStep(3)" />
          </div>
        </div>

        <div class="tpl-picker">
          <button
            type="button"
            class="picker-card"
            [class.selected]="selectedTemplateId() === null"
            data-testid="template-card-blank"
            (click)="selectTemplate(null)"
          >
            <strong>En blanco</strong>
            <span class="picker-sub">Comienza con una portada básica personalizable</span>
          </button>

          @for (tpl of templates(); track tpl.id) {
            <button
              type="button"
              class="picker-card"
              [class.selected]="selectedTemplateId() === tpl.id"
              [attr.data-testid]="'template-card-' + tpl.name"
              (click)="selectTemplate(tpl)"
            >
              <img [src]="tpl.thumbnailUrl" [alt]="tpl.displayName" class="tpl-mini-thumb" />
              <div class="picker-top">
                <strong>{{ tpl.displayName }}</strong>
                <p-tag [value]="tpl.category" severity="info" />
              </div>
              <span class="picker-sub">{{ tpl.description }}</span>
              <span class="tpl-count">{{ tpl.pages.length }} páginas incluidas</span>
            </button>
          }
        </div>
      </section>
    }

    @if (currentStep() === 3) {
      <section class="surface-card step-three">
        <div class="step-head">
          <div>
            <h2>Paso 3: Configura el nombre y subdominio de tu sitio</h2>
            <p class="muted">Tu sitio se creará con contenido editable y podrás publicarlo al instante.</p>
          </div>
          <p-button label="Cambiar plantilla" severity="secondary" [outlined]="true" (onClick)="goToStep(2)" />
        </div>

        <form [formGroup]="form" (ngSubmit)="create()" class="form-stack">
          <div class="field">
            <label for="name">Nombre del sitio / negocio</label>
            <input id="name" pInputText formControlName="name" placeholder="Ej. Veterinaria San Martín" (input)="onNameInput()" />
          </div>

          <div class="field">
            <label for="slug">Subdominio gratuito</label>
            <div class="slug-row">
              <input id="slug" pInputText formControlName="slug" (blur)="checkSlug()" />
              <span class="slug-suffix">.buildy.local</span>
            </div>
            @if (slugAvailable() === true) {
              <small class="ok">Subdominio disponible</small>
            } @else if (slugAvailable() === false) {
              <small class="err">Subdominio no disponible o inválido</small>
            }
          </div>

          <div class="field">
            <label for="description">Descripción corta (SEO inicial)</label>
            <textarea id="description" pTextarea formControlName="description" rows="3" placeholder="¿Qué ofrece tu negocio?"></textarea>
          </div>

          <div class="summary-box">
            <div><strong>Plan:</strong> {{ selectedPlan()?.displayName || 'Actual' }}</div>
            <div><strong>Plantilla:</strong> {{ selectedTemplate()?.displayName || 'En blanco' }}</div>
          </div>

          <p-button
            type="submit"
            data-testid="create-site-submit"
            label="Crear sitio y abrir editor visual"
            icon="pi pi-arrow-right"
            [loading]="creating()"
            [disabled]="form.invalid || creating()"
            styleClass="w-full"
          />
        </form>
      </section>
    }
  `,
  styles: [`
    .wizard-steps {
      display: grid;
      grid-template-columns: repeat(3, 1fr);
      gap: 0.75rem;
      margin-bottom: 1.25rem;
    }
    .step-pill {
      display: flex;
      align-items: center;
      gap: 0.6rem;
      padding: 0.75rem 1rem;
      background: #fff;
      border: 1.5px solid #e2e8f0;
      border-radius: 0.75rem;
      cursor: pointer;
      font-family: inherit;
      font-weight: 600;
      text-align: left;
    }
    .step-pill.active { border-color: #4f46e5; background: #eef2ff; color: #312e81; }
    .step-pill.done { border-color: #16a34a; }
    .step-num {
      width: 26px;
      height: 26px;
      border-radius: 999px;
      background: #e2e8f0;
      display: grid;
      place-items: center;
      font-size: 0.8rem;
      flex-shrink: 0;
    }
    .step-pill.active .step-num { background: #4f46e5; color: #fff; }
    .step-pill.done .step-num { background: #16a34a; color: #fff; }
    .step-head {
      display: flex;
      justify-content: space-between;
      align-items: flex-start;
      flex-wrap: wrap;
      gap: 1rem;
      margin-bottom: 1.25rem;
    }
    h2 { margin: 0; font-size: 1.15rem; }
    .muted { margin: 0.25rem 0 0; color: #64748b; font-size: 0.875rem; }
    .step-nav { display: flex; gap: 0.5rem; }
    .plan-picker, .tpl-picker {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(240px, 1fr));
      gap: 0.9rem;
    }
    .picker-card {
      text-align: left;
      background: #fff;
      border: 1.5px solid #e2e8f0;
      border-radius: 0.75rem;
      padding: 1rem;
      cursor: pointer;
      display: flex;
      flex-direction: column;
      gap: 0.45rem;
      font-family: inherit;
    }
    .picker-card.selected { border-color: #4f46e5; background: #eef2ff; }
    .picker-top { display: flex; justify-content: space-between; align-items: center; gap: 0.4rem; }
    .plan-price { font-size: 1.25rem; font-weight: 800; color: #0f172a; }
    .picker-sub { font-size: 0.82rem; color: #64748b; }
    .tpl-mini-thumb { width: 100%; height: 110px; object-fit: cover; border-radius: 0.45rem; }
    .tpl-count { font-size: 0.78rem; color: #4f46e5; font-weight: 600; }
    .step-three { max-width: 720px; }
    .form-stack { display: flex; flex-direction: column; gap: 1rem; }
    .field { display: flex; flex-direction: column; gap: 0.35rem; }
    .field label { font-size: 0.85rem; font-weight: 600; }
    .slug-row { display: flex; align-items: center; gap: 0.4rem; }
    .slug-row input { flex: 1; }
    .slug-suffix { color: #64748b; font-size: 0.875rem; font-weight: 600; }
    .summary-box {
      background: #f8fafc;
      border: 1px solid #e2e8f0;
      border-radius: 0.5rem;
      padding: 0.75rem 1rem;
      display: flex;
      flex-wrap: wrap;
      gap: 1.5rem;
      font-size: 0.9rem;
    }
    .ok { color: #16a34a; font-weight: 600; }
    .err { color: #dc2626; font-weight: 600; }
    .w-full { width: 100%; }
    @media (max-width: 768px) {
      .wizard-steps { grid-template-columns: 1fr; }
    }
  `]
})
export class CreateSiteComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly api = inject(BuildyApiService);
  private readonly auth = inject(AuthService);
  private readonly tenantService = inject(TenantService);
  private readonly router = inject(Router);
  private readonly msg = inject(MessageService);

  readonly templateId = input<string>();
  readonly onboarding = input<string>();

  readonly currentStep = signal<1 | 2 | 3>(2);
  readonly plans = signal<PlanDto[]>([]);
  readonly currentSubscriptionPlanId = signal<string | null>(null);
  readonly selectedPlanId = signal<string | null>(null);
  readonly templates = signal<TemplateDto[]>([]);
  readonly selectedTemplateId = signal<string | null>(null);
  readonly slugAvailable = signal<boolean | null>(null);
  readonly changingPlan = signal(false);
  readonly creating = signal(false);

  readonly selectedPlan = computed(
    () => this.plans().find(p => p.id === this.selectedPlanId()) ?? null
  );

  readonly selectedTemplate = computed(
    () => this.templates().find(t => t.id === this.selectedTemplateId()) ?? null
  );

  readonly form = this.fb.nonNullable.group({
    name: ['', [Validators.required, Validators.minLength(2)]],
    slug: ['', [Validators.required, Validators.minLength(3)]],
    description: ['']
  });

  ngOnInit(): void {
    if (this.onboarding() === '1') {
      this.currentStep.set(1);
    }

    this.api.getPlans().subscribe(plans => this.plans.set(plans));
    this.api.getSubscription().subscribe(sub => {
      this.currentSubscriptionPlanId.set(sub.planId);
      if (!this.selectedPlanId()) {
        this.selectedPlanId.set(sub.planId);
      }
    });

    this.api.getTemplates().subscribe(res => {
      this.templates.set(res.items);
      const qTpl = this.templateId();
      if (qTpl && res.items.some(t => t.id === qTpl)) {
        this.selectedTemplateId.set(qTpl);
        this.currentStep.set(3);
      } else if (res.items.length > 0) {
        this.selectedTemplateId.set(res.items[0].id);
      }
    });
  }

  goToStep(step: 1 | 2 | 3): void {
    this.currentStep.set(step);
  }

  selectPlan(plan: PlanDto): void {
    this.selectedPlanId.set(plan.id);
  }

  confirmPlanAndContinue(): void {
    const chosenId = this.selectedPlanId();
    if (!chosenId || chosenId === this.currentSubscriptionPlanId() || !this.auth.hasPermission(PERMISSIONS.BILLING_MANAGE)) {
      this.currentStep.set(2);
      return;
    }

    this.changingPlan.set(true);
    this.api.changePlan({ planId: chosenId, billingCycle: 'monthly' }).subscribe({
      next: sub => {
        this.changingPlan.set(false);
        this.currentSubscriptionPlanId.set(sub.planId);
        this.tenantService.updateTenantSettings({
          plan: { id: sub.plan.id, name: sub.plan.name, displayName: sub.plan.displayName }
        });
        this.currentStep.set(2);
      },
      error: () => {
        this.changingPlan.set(false);
      }
    });
  }

  selectTemplate(tpl: TemplateDto | null): void {
    this.selectedTemplateId.set(tpl ? tpl.id : null);
  }

  onNameInput(): void {
    const raw = this.form.controls.name.value;
    const slug = raw
      .toLowerCase()
      .normalize('NFD')
      .replace(/[\u0300-\u036f]/g, '')
      .replace(/[^a-z0-9]+/g, '-')
      .replace(/^-+|-+$/g, '');
    this.form.controls.slug.setValue(slug, { emitEvent: false });
    if (slug.length >= 3) {
      this.checkSlug();
    }
  }

  checkSlug(): void {
    const slug = this.form.controls.slug.value;
    if (!slug || slug.length < 3) {
      this.slugAvailable.set(false);
      return;
    }
    this.api.checkSlugAvailability(slug).subscribe(res => this.slugAvailable.set(res.available));
  }

  create(): void {
    if (this.form.invalid) return;
    this.creating.set(true);
    const raw = this.form.getRawValue();
    this.api
      .createWebsite({
        name: raw.name,
        slug: raw.slug,
        description: raw.description,
        templateId: this.selectedTemplateId() ?? undefined
      })
      .subscribe({
        next: site => {
          this.creating.set(false);
          this.msg.add({
            severity: 'success',
            summary: 'Sitio creado',
            detail: `${site.name} está listo con contenido editable.`
          });
          this.router.navigate(['/builder', site.id]);
        },
        error: () => this.creating.set(false)
      });
  }

  goAi(): void {
    this.router.navigate(['/sites/create-ai']);
  }
}
