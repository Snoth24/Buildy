import { TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { ReasonDialogComponent } from './reason-dialog.component';

describe('ReasonDialogComponent (SA-09)', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [ReasonDialogComponent], providers: [provideNoopAnimations()] }).compileComponents();
  });

  it('emits the trimmed reason only with 5-500 characters and the acknowledgement, and resets per action', () => {
    const fixture = TestBed.createComponent(ReasonDialogComponent);
    const cmp = fixture.componentInstance;
    const emitted: string[] = [];
    cmp.confirmed.subscribe(reason => emitted.push(reason));
    fixture.componentRef.setInput('action', { title: 'Suspender', effect: 'x', target: 'Tenant A' });
    fixture.detectChanges();

    cmp.reason.set('ok  ');
    cmp.acknowledged.set(true);
    cmp.submit();
    cmp.reason.set('  Motivo válido  ');
    cmp.acknowledged.set(false);
    cmp.submit();
    expect(emitted).toEqual([]);

    cmp.acknowledged.set(true);
    cmp.submit();
    expect(emitted).toEqual(['Motivo válido']);

    cmp.reason.set('x'.repeat(501));
    expect(cmp.canRun()).toBe(false);

    fixture.componentRef.setInput('busy', true);
    cmp.reason.set('Motivo válido');
    expect(cmp.canRun()).toBe(false);

    fixture.componentRef.setInput('busy', false);
    fixture.componentRef.setInput('action', { title: 'Reactivar', effect: 'y', target: 'Tenant A' });
    fixture.detectChanges();
    expect(cmp.reason()).toBe('');
    expect(cmp.acknowledged()).toBe(false);
  });
});
