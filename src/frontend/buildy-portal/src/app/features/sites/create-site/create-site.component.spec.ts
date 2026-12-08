import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { MessageService } from 'primeng/api';
import { of } from 'rxjs';
import { CreateSiteComponent } from './create-site.component';
import { BuildyApiService } from '../../../core/services/buildy-api.service';
import { AuthService } from '../../../core/auth/auth.service';
import { TenantService } from '../../../core/services/tenant.service';
import { mockPlans } from '../../../core/http/mock-data-plans';
import { mockSubscription } from '../../../core/http/mock-data-billing';
import { mockTemplates } from '../../../core/http/mock-data-templates-data';
import { mockWebsites } from '../../../core/http/mock-data-websites';

describe('CreateSiteComponent (Tarea 8 - Guided Creation)', () => {
  const createWebsiteSpy = vi.fn(() => of(mockWebsites[0]));

  beforeEach(async () => {
    createWebsiteSpy.mockClear();
    await TestBed.configureTestingModule({
      imports: [CreateSiteComponent],
      providers: [
        provideRouter([]),
        MessageService,
        TenantService,
        {
          provide: AuthService,
          useValue: {
            hasPermission: () => true
          }
        },
        {
          provide: BuildyApiService,
          useValue: {
            getPlans: () => of(mockPlans),
            getSubscription: () => of(mockSubscription),
            changePlan: () => of(mockSubscription),
            getTemplates: () =>
              of({
                items: mockTemplates,
                page: 1,
                pageSize: 20,
                totalItems: mockTemplates.length,
                totalPages: 1
              }),
            checkSlugAvailability: (slug: string) => of({ available: true, slug }),
            createWebsite: createWebsiteSpy
          }
        }
      ]
    }).compileComponents();
  });

  it('starts at plan step in onboarding mode, selects template, and creates editable site', () => {
    const fixture = TestBed.createComponent(CreateSiteComponent);
    fixture.componentRef.setInput('onboarding', '1');
    fixture.detectChanges();

    const cmp = fixture.componentInstance;
    const router = TestBed.inject(Router);
    const navSpy = vi.spyOn(router, 'navigate').mockResolvedValue(true);

    expect(cmp.currentStep()).toBe(1);
    cmp.confirmPlanAndContinue();
    expect(cmp.currentStep()).toBe(2);

    cmp.selectTemplate(mockTemplates[1]);
    cmp.goToStep(3);
    expect(cmp.currentStep()).toBe(3);

    cmp.form.controls.name.setValue('Restaurante El Faro');
    cmp.onNameInput();
    expect(cmp.form.controls.slug.value).toBe('restaurante-el-faro');

    cmp.create();
    expect(createWebsiteSpy).toHaveBeenCalledWith({
      name: 'Restaurante El Faro',
      slug: 'restaurante-el-faro',
      description: '',
      templateId: 'tpl-restaurant'
    });
    expect(navSpy).toHaveBeenCalledWith(['/builder', mockWebsites[0].id]);
  });
});
