import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { MessageService } from 'primeng/api';
import { BuilderComponent } from './builder.component';
import { BuilderDataSource } from './data/builder-data-source';
import { SECTION_SCHEMAS } from './schema/section-schema';
import { BuilderStore } from './state/builder.store';
import { FakeBuilderDataSource } from './testing/fake-builder-data-source';

describe('BuilderComponent (Tarea 9 - Constructor visual)', () => {
  let data: FakeBuilderDataSource;

  beforeEach(async () => {
    localStorage.clear();
    data = new FakeBuilderDataSource();
    await TestBed.configureTestingModule({
      imports: [BuilderComponent],
      providers: [provideRouter([]), MessageService]
    })
      .overrideComponent(BuilderComponent, {
        set: { providers: [BuilderStore, { provide: BuilderDataSource, useValue: data }] }
      })
      .compileComponents();
  });

  function render() {
    const fixture = TestBed.createComponent(BuilderComponent);
    fixture.componentRef.setInput('siteId', 'site-1');
    fixture.detectChanges();
    return fixture;
  }

  it('renders the palette with all section types, the canvas and the inspector', () => {
    const fixture = render();
    const el: HTMLElement = fixture.nativeElement;

    expect(el.querySelectorAll('.palette-btn').length).toBe(SECTION_SCHEMAS.length);
    expect(el.querySelectorAll('.canvas-section').length).toBe(3);
    expect(el.querySelector('app-section-inspector h3')?.textContent).toContain('Portada');
  });

  it('adds a section from the palette and edits it from the inspector with live preview', () => {
    const fixture = render();
    const el: HTMLElement = fixture.nativeElement;

    (el.querySelector('.palette-btn[data-type="cta"]') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(el.querySelectorAll('.canvas-section').length).toBe(4);
    expect(el.querySelector('app-section-inspector h3')?.textContent).toContain('Llamado');

    const input = el.querySelector('app-section-inspector input[id$="-title"]') as HTMLInputElement;
    input.value = 'Agenda tu cita hoy';
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    const selected = el.querySelector('.canvas-section.selected') as HTMLElement;
    expect(selected.textContent).toContain('Agenda tu cita hoy');
    expect(el.querySelector('.save-status')?.getAttribute('data-state')).toBe('dirty');
  });

  it('switches the responsive viewport and preview mode', () => {
    const fixture = render();
    const el: HTMLElement = fixture.nativeElement;
    const store = fixture.debugElement.injector.get(BuilderStore);

    store.viewport.set('mobile');
    fixture.detectChanges();
    expect(el.querySelector('.canvas-frame')?.getAttribute('data-viewport')).toBe('mobile');

    store.setSectionVisible('s-footer', false);
    store.previewMode.set(true);
    fixture.detectChanges();
    expect(el.querySelector('app-section-inspector')).toBeNull();
    expect(el.querySelectorAll('app-section-renderer').length).toBe(2);
  });

  it('shows the conflict banner and resolves it', async () => {
    const fixture = render();
    const store = fixture.debugElement.injector.get(BuilderStore);
    store.updateProp('s-hero', 'headline', 'Local');
    data.touchOnServer('page-home');
    await store.flush();
    fixture.detectChanges();

    const el: HTMLElement = fixture.nativeElement;
    expect(el.textContent).toContain('fue modificada en otra sesión');

    store.useServerVersion();
    fixture.detectChanges();
    expect(el.textContent).not.toContain('fue modificada en otra sesión');
  });
});
