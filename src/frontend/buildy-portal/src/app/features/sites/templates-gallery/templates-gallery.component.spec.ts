import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { of } from 'rxjs';
import { TemplatesGalleryComponent } from './templates-gallery.component';
import { BuildyApiService } from '../../../core/services/buildy-api.service';
import { mockTemplates } from '../../../core/http/mock-data-templates-data';

describe('TemplatesGalleryComponent (Tarea 8)', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [TemplatesGalleryComponent],
      providers: [
        provideRouter([]),
        {
          provide: BuildyApiService,
          useValue: {
            getTemplates: () =>
              of({
                items: mockTemplates,
                page: 1,
                pageSize: 20,
                totalItems: mockTemplates.length,
                totalPages: 1
              })
          }
        }
      ]
    }).compileComponents();
  });

  it('loads 5 multi-page templates, filters by category, and opens live preview', () => {
    const fixture = TestBed.createComponent(TemplatesGalleryComponent);
    fixture.detectChanges();
    const cmp = fixture.componentInstance;

    expect(cmp.templates().length).toBe(5);
    expect(cmp.templates().every(t => t.pages.length >= 3)).toBe(true);

    cmp.selectedCategory.set('restaurant');
    expect(cmp.filteredTemplates().map(t => t.id)).toEqual(['tpl-restaurant']);

    cmp.openPreview(mockTemplates[0]);
    expect(cmp.previewTemplate()?.id).toBe('tpl-vet');
    expect(cmp.previewSections().length).toBeGreaterThan(0);
  });

  it('navigates to guided site creation with selected templateId', () => {
    const fixture = TestBed.createComponent(TemplatesGalleryComponent);
    fixture.detectChanges();
    const router = TestBed.inject(Router);
    const navSpy = vi.spyOn(router, 'navigate').mockResolvedValue(true);

    fixture.componentInstance.useTemplate(mockTemplates[2]);
    expect(navSpy).toHaveBeenCalledWith(['/sites/create'], {
      queryParams: { templateId: 'tpl-consultorio' }
    });
  });
});
