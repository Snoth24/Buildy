import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { ButtonModule } from 'primeng/button';
import { TagModule } from 'primeng/tag';
import { TableModule } from 'primeng/table';
import { ToggleButtonModule } from 'primeng/togglebutton';
import { FormsModule } from '@angular/forms';
import { MessageService } from 'primeng/api';
import { BuildyApiService } from '../../core/services/buildy-api.service';
import { AuthService } from '../../core/auth/auth.service';
import { TenantService } from '../../core/services/tenant.service';
import { InvoiceDto, PERMISSIONS, PlanDto, SubscriptionDto } from '../../core/models';

@Component({
  selector: 'app-billing',
  standalone: true,
  imports: [FormsModule, ButtonModule, TagModule, TableModule, ToggleButtonModule],
  template: `
    <div class="page-header">
      <div>
        <h1 class="page-title">Planes y Suscripción</h1>
        <p class="page-subtitle">Elige el plan ideal para tus sitios web y límites de negocio</p>
      </div>
      <div class="cycle-toggle">
        <p-toggleButton
          [(ngModel)]="yearly"
          onLabel="Facturación Anual (2 meses gratis)"
          offLabel="Facturación Mensual"
          onIcon="pi pi-calendar"
          offIcon="pi pi-calendar"
        />
      </div>
    </div>

    @if (subscription()) {
      <div class="surface-card active-sub-banner">
        <div>
          <span class="muted">Plan actual:</span>
          <strong>{{ subscription()!.plan.displayName }}</strong>
          <p-tag [value]="subscription()!.status" severity="success" />
        </div>
        <div class="limits-inline">
          <span>Sitios: {{ subscription()!.plan.limits.websites }}</span>
          <span>Almacenamiento: {{ subscription()!.plan.limits.storageMb }} MB</span>
          <span>Dominios propios: {{ subscription()!.plan.limits.customDomains }}</span>
          <span>Laby AI: {{ subscription()!.plan.limits.aiCreditsPerMonth }}/mes</span>
        </div>
      </div>
    }

    <div class="plans-grid">
      @for (plan of plans(); track plan.id) {
        <article class="surface-card plan-card" [class.popular]="plan.isPopular" [class.current]="isCurrentPlan(plan)">
          <div class="plan-top">
            <div>
              <h2>{{ plan.displayName }}</h2>
              <p class="plan-desc">{{ plan.description }}</p>
            </div>
            @if (plan.isPopular) {
              <p-tag value="Más elegido" severity="warn" />
            }
          </div>

          <div class="plan-price">
            <span class="amount">\${{ yearly ? plan.priceYearly : plan.priceMonthly }}</span>
            <span class="period">{{ plan.currency }} / {{ yearly ? 'año' : 'mes' }}</span>
          </div>

          <ul class="feature-list">
            @for (feat of plan.features; track feat.id) {
              <li [class.excluded]="!feat.isIncluded">
                <i [class]="feat.isIncluded ? 'pi pi-check-circle ok' : 'pi pi-times-circle no'"></i>
                <span>{{ feat.displayName }}</span>
              </li>
            }
          </ul>

          <p-button
            [label]="isCurrentPlan(plan) ? 'Plan actual' : 'Seleccionar ' + plan.displayName"
            [disabled]="isCurrentPlan(plan) || !canManageBilling() || changingPlanId() === plan.id"
            [loading]="changingPlanId() === plan.id"
            [severity]="plan.isPopular ? 'primary' : 'secondary'"
            styleClass="w-full"
            (onClick)="selectPlan(plan)"
          />
        </article>
      }
    </div>

    <section class="surface-card invoices-section">
      <h2>Historial de facturas</h2>
      <p-table [value]="invoices()" [tableStyle]="{ 'min-width': '40rem' }">
        <ng-template #header>
          <tr>
            <th>Número</th>
            <th>Descripción</th>
            <th>Total</th>
            <th>Estado</th>
            <th>Fecha</th>
          </tr>
        </ng-template>
        <ng-template #body let-inv>
          <tr>
            <td>{{ inv.number }}</td>
            <td>{{ inv.items[0]?.description ?? 'Suscripción Buildy' }}</td>
            <td>\${{ inv.total }} {{ inv.currency }}</td>
            <td><p-tag [value]="inv.status" severity="success" /></td>
            <td>{{ inv.createdAt.slice(0, 10) }}</td>
          </tr>
        </ng-template>
      </p-table>
    </section>
  `,
  styles: [`
    .active-sub-banner {
      display: flex;
      flex-wrap: wrap;
      justify-content: space-between;
      align-items: center;
      gap: 1rem;
      margin-bottom: 1.5rem;
    }
    .active-sub-banner > div:first-child {
      display: flex;
      align-items: center;
      gap: 0.65rem;
    }
    .muted { color: #64748b; }
    .limits-inline {
      display: flex;
      flex-wrap: wrap;
      gap: 1rem;
      font-size: 0.875rem;
      color: #475569;
    }
    .plans-grid {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(280px, 1fr));
      gap: 1.25rem;
      margin-bottom: 1.5rem;
    }
    .plan-card {
      display: flex;
      flex-direction: column;
      gap: 1rem;
    }
    .plan-card.popular {
      border-color: #4f46e5;
      box-shadow: 0 10px 25px rgba(79, 70, 229, 0.1);
    }
    .plan-card.current {
      background: #f8fafc;
    }
    .plan-top {
      display: flex;
      justify-content: space-between;
      align-items: flex-start;
      gap: 0.5rem;
    }
    .plan-top h2 { margin: 0; font-size: 1.25rem; }
    .plan-desc { margin: 0.25rem 0 0; color: #64748b; font-size: 0.85rem; }
    .plan-price .amount { font-size: 2rem; font-weight: 800; }
    .plan-price .period { color: #64748b; font-size: 0.9rem; margin-left: 0.25rem; }
    .feature-list {
      list-style: none;
      margin: 0;
      padding: 0;
      display: flex;
      flex-direction: column;
      gap: 0.55rem;
      flex: 1;
    }
    .feature-list li {
      display: flex;
      align-items: center;
      gap: 0.5rem;
      font-size: 0.9rem;
    }
    .feature-list li.excluded { color: #94a3b8; }
    .ok { color: #16a34a; }
    .no { color: #94a3b8; }
    .invoices-section h2 { margin: 0 0 1rem; font-size: 1.1rem; }
    .w-full { width: 100%; }
  `]
})
export class BillingComponent implements OnInit {
  private readonly api = inject(BuildyApiService);
  private readonly authService = inject(AuthService);
  private readonly tenantService = inject(TenantService);
  private readonly messageService = inject(MessageService);

  yearly = false;
  readonly plans = signal<PlanDto[]>([]);
  readonly subscription = signal<SubscriptionDto | null>(null);
  readonly invoices = signal<InvoiceDto[]>([]);
  readonly changingPlanId = signal<string | null>(null);
  readonly canManageBilling = computed(() => this.authService.hasPermission(PERMISSIONS.BILLING_MANAGE));

  ngOnInit(): void {
    this.api.getPlans().subscribe(plans => this.plans.set(plans));
    this.api.getSubscription().subscribe(sub => this.subscription.set(sub));
    this.api.getInvoices().subscribe(res => this.invoices.set(res.items));
  }

  isCurrentPlan(plan: PlanDto): boolean {
    return this.subscription()?.planId === plan.id;
  }

  selectPlan(plan: PlanDto): void {
    this.changingPlanId.set(plan.id);
    this.api
      .changePlan({
        planId: plan.id,
        billingCycle: this.yearly ? 'yearly' : 'monthly'
      })
      .subscribe({
        next: updated => {
          this.subscription.set(updated);
          this.tenantService.updateTenantSettings({
            plan: { id: plan.id, name: plan.name, displayName: plan.displayName }
          });
          this.changingPlanId.set(null);
          this.messageService.add({
            severity: 'success',
            summary: 'Plan actualizado',
            detail: `Ahora estás en el plan ${plan.displayName}.`
          });
        },
        error: () => this.changingPlanId.set(null)
      });
  }
}
