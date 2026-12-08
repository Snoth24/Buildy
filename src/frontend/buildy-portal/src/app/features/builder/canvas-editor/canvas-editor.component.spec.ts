import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { MessageService } from 'primeng/api';
import { BuilderComponent } from '../builder.component';
import { BuilderDataSource } from '../data/builder-data-source';
import { BuilderStore } from '../state/builder.store';
import { FakeBuilderDataSource } from '../testing/fake-builder-data-source';
import { CanvasEditorComponent } from './canvas-editor.component';
import { STENCIL_MIME } from './stencils-panel.component';

describe('Canvas editor (Stencils) in the builder', () => {
  let data: FakeBuilderDataSource;

  beforeEach(async () => {
    localStorage.clear();
    data = new FakeBuilderDataSource();
    await TestBed.configureTestingModule({ imports: [BuilderComponent], providers: [provideRouter([]), MessageService] })
      .overrideComponent(BuilderComponent, { set: { providers: [BuilderStore, { provide: BuilderDataSource, useValue: data }] } })
      .compileComponents();
  });

  function render() {
    const fixture = TestBed.createComponent(BuilderComponent);
    fixture.componentRef.setInput('siteId', 'site-1');
    fixture.detectChanges();
    const el: HTMLElement = fixture.nativeElement;
    (el.querySelector('.palette-btn[data-type="canvas"]') as HTMLButtonElement).click();
    fixture.detectChanges();
    return { fixture, el };
  }

  function key(target: EventTarget, k: string): void {
    target.dispatchEvent(new KeyboardEvent('keydown', { key: k, bubbles: true }));
  }

  it('opens the Stencils panel, the artboard and the counter when a canvas section is added', () => {
    const { el } = render();
    expect(el.querySelectorAll('[data-testid^="stencil-"]:not([data-testid="stencil-search"])').length).toBe(12);
    expect(el.querySelector('[data-testid="canvas-artboard"]')).toBeTruthy();
    expect(el.querySelector('[data-testid="canvas-usage"]')?.textContent).toContain('Plan: Free — 0/400 objetos');
  });

  it('adds by click, deletes with the button and with Delete, but not while typing in a field', () => {
    const { fixture, el } = render();
    const usage = () => el.querySelector('[data-testid="canvas-usage"]')!.textContent!.replace(/\s+/g, ' ');

    (el.querySelector('[data-testid="stencil-button"]') as HTMLButtonElement).click();
    (el.querySelector('[data-testid="stencil-text"]') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(el.querySelectorAll('.obj').length).toBe(2);
    expect(usage()).toContain('2/400');

    // Typing in the properties panel never deletes the object.
    const text = el.querySelector('[data-testid="prop-text"]') as HTMLTextAreaElement;
    key(text, 'Backspace');
    fixture.detectChanges();
    expect(el.querySelectorAll('.obj').length).toBe(2);

    key(document.body, 'Delete');
    fixture.detectChanges();
    expect(el.querySelectorAll('.obj').length).toBe(1);
    expect(usage()).toContain('1/400');

    (el.querySelector('[data-testid="canvas-object-button"]') as HTMLElement).dispatchEvent(new FocusEvent('focus'));
    fixture.detectChanges();
    (el.querySelector('[data-testid="inspector-delete"]') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(el.querySelectorAll('.obj').length).toBe(0);
  });

  it('drops a stencil at the pointer position, undoing the zoom', () => {
    const { fixture, el } = render();
    const editor = fixture.debugElement.query(d => d.componentInstance instanceof CanvasEditorComponent).componentInstance as CanvasEditorComponent;
    const store = fixture.debugElement.injector.get(BuilderStore);
    editor.setZoom(0.5);
    fixture.detectChanges();

    const board = el.querySelector('[data-testid="canvas-artboard"]') as HTMLElement;
    vi.spyOn(board, 'getBoundingClientRect').mockReturnValue({ left: 100, top: 50 } as DOMRect);
    const dataTransfer = { types: [STENCIL_MIME], getData: () => 'rectangle', dropEffect: '' } as unknown as DataTransfer;
    const drop = new Event('drop', { bubbles: true, cancelable: true }) as DragEvent;
    Object.defineProperty(drop, 'clientX', { value: 400 });
    Object.defineProperty(drop, 'clientY', { value: 250 });
    Object.defineProperty(drop, 'dataTransfer', { value: dataTransfer });
    board.dispatchEvent(drop);
    fixture.detectChanges();

    // (400-100)/0.5 = 600, (250-50)/0.5 = 400: the object is centered there.
    const o = store.selectedObject()!;
    expect(o.x + o.width / 2).toBeCloseTo(600, 0);
    expect(o.y + o.height / 2).toBeCloseTo(400, 0);
  });

  it('moves an object by dragging, with the screen delta divided by the zoom', () => {
    const { fixture, el } = render();
    const editor = fixture.debugElement.query(d => d.componentInstance instanceof CanvasEditorComponent).componentInstance as CanvasEditorComponent;
    const store = fixture.debugElement.injector.get(BuilderStore);
    (el.querySelector('[data-testid="stencil-rectangle"]') as HTMLButtonElement).click();
    editor.setZoom(2);
    fixture.detectChanges();
    const start = store.selectedObject()!;

    const pointer = (type: string, x: number, y: number) =>
      Object.assign(new Event(type, { bubbles: true }), { pointerId: 1, button: 0, clientX: x, clientY: y }) as unknown as PointerEvent;
    editor.startMove(pointer('pointerdown', 100, 100), start);
    editor.onPointerMove(pointer('pointermove', 160, 140));
    editor.onPointerUp(pointer('pointerup', 160, 140));

    expect(store.selectedObject()).toMatchObject({ x: start.x + 30, y: start.y + 20 });
  });

  it('blocks adding at the plan limit and shows the upgrade action', () => {
    data.objectLimit = 1;
    const { fixture, el } = render();
    (el.querySelector('[data-testid="stencil-rectangle"]') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(el.querySelector('[data-testid="canvas-usage"]')?.textContent).toContain('1/1');
    expect(el.querySelector('[data-testid="canvas-upgrade"]')).toBeTruthy();
    expect((el.querySelector('[data-testid="stencil-note"]') as HTMLButtonElement).disabled).toBe(true);
    expect(el.querySelector('[data-testid="stencils-limit"]')?.textContent).toContain('límite de 1 objetos');
  });
});
