import { TestBed } from '@angular/core/testing';
import { describeReference, ExecutionReference } from './execution-reference';

describe('Referencia de origen de la ejecución', () => {
  const id = '12345678-1234-1234-1234-123456789012';
  it('explica la referencia del tercero y conserva el valor íntegro al desplegar', () => {
    const fixture = TestBed.createComponent(ExecutionReference);
    fixture.componentRef.setInput('reference', 'supplier:' + id);
    fixture.componentRef.setInput('application', 'Radar');
    fixture.detectChanges();
    const root: HTMLElement = fixture.nativeElement;
    expect(root.querySelector('summary')?.textContent).toBe('Tercero de la cartera');
    expect(root.querySelector('details')?.open).toBe(false);
    root.querySelector('summary')!.click();
    expect(root.querySelector('details')?.open).toBe(true);
    expect(root.querySelector('code')?.textContent).toBe('supplier:' + id);
  });
  it('distingue las referencias externas de los terceros', () => {
    expect(describeReference(null, 'Radar')).toBeNull();
    expect(describeReference('caso-42', 'App')?.label).toBe('caso-42');
    expect(describeReference('supplier:otro', 'App')?.label).toBe('supplier:otro');
    expect(describeReference(id, 'App')?.label).toBe('Referencia externa');
    expect(describeReference('x'.repeat(80), 'App')?.detail).toContain('App');
  });
});
