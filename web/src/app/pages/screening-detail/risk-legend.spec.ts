import { ComponentFixture, TestBed } from '@angular/core/testing';
import { expectNoA11yViolations } from '../../../testing/a11y';
import { RiskLegend } from './risk-legend';

const categories = Array.from({ length: 14 }, (_, i) => ({
  number: 14 - i,
  code: `Cat${14 - i}`,
  name: `Categoría ${14 - i}`,
  definition: `Definición ${14 - i}`,
  defaultSeverity: 'Medium',
}));

describe('RiskLegend', () => {
  const render = (): ComponentFixture<RiskLegend> => {
    const fixture = TestBed.createComponent(RiskLegend);
    fixture.componentRef.setInput('categories', categories);
    fixture.detectChanges();
    return fixture;
  };

  it('muestra tres tablas en orden: nivel de riesgo, categoría de riesgo y rol en la nota', () => {
    const root = render().nativeElement as HTMLElement;

    const tables = [...root.querySelectorAll('table')].map((t) => t.getAttribute('aria-label'));
    expect(tables).toEqual(['Nivel de riesgo', 'Categoría de riesgo', 'Rol en la nota']);
    expect([...root.querySelectorAll('h4')].map((h) => h.textContent)).toEqual([
      '¿Cómo se calcula el nivel de riesgo?',
      'Nivel de riesgo',
      'Categoría de riesgo',
      'Rol en la nota',
    ]);
  });

  it('define los cuatro niveles, los cinco roles y pagina las categorías por número', () => {
    const root = render().nativeElement as HTMLElement;
    const [levels, cats, roles] = [...root.querySelectorAll('table')];

    expect(
      [...levels.querySelectorAll('tbody tr')].map((r) =>
        r.querySelector('td')!.textContent!.trim(),
      ),
    ).toEqual(['Riesgo alto', 'Riesgo medio', 'Riesgo bajo', 'Sin severidad asignada']);
    expect(
      [...roles.querySelectorAll('tbody tr')].map((r) =>
        r.querySelector('td')!.textContent!.trim(),
      ),
    ).toEqual(['Sentenciado', 'Acusado', 'Investigado', 'Mencionado', 'Víctima']);
    expect(cats.querySelectorAll('tbody tr').length).toBe(10);
    expect(cats.querySelector('tbody td')!.textContent).toContain('Categoría 1');
    expect(root.querySelector('ui-pager')).not.toBeNull();
  });

  it('explica la relevancia en la leyenda', () => {
    const text = (render().nativeElement as HTMLElement).querySelector('.relevance')!.textContent!;
    expect(text).toContain('Relevancia');
    expect(text).toContain('similitud del nombre');
  });

  it('no tiene violaciones de accesibilidad (axe)', async () => {
    await expectNoA11yViolations(render());
  });
});
