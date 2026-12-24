import type { ComponentFixture } from '@angular/core/testing';
import axe from 'axe-core';

/**
 * Falla la prueba si axe-core encuentra violaciones de accesibilidad en el fixture.
 * En jsdom no hay layout ni pintura, así que se omiten las reglas que dependen de ellos. Tampoco se entra en los
 * iframes (jsdom no los carga); el elemento `<iframe>` sí se revisa (p. ej. `frame-title`).
 */
export async function expectNoA11yViolations(fixture: ComponentFixture<unknown>): Promise<void> {
  fixture.detectChanges();
  const results = await axe.run(fixture.nativeElement as HTMLElement, {
    iframes: false,
    rules: { 'color-contrast': { enabled: false }, region: { enabled: false } },
  });
  const report = results.violations.map(
    (v) => `${v.id} (${v.impact}): ${v.help}\n${v.nodes.map((n) => `  ${n.target.join(' ')}`).join('\n')}`,
  );
  expect(report).toEqual([]);
}
