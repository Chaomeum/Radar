import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { expectNoA11yViolations } from '../../../testing/a11y';
import { AuthService } from '../../core/auth/auth.service';
import { PowerBiPage } from './power-bi-page';

describe('PowerBiPage', () => {
  function render(vista: string, client: boolean) {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: { isClient: signal(client) } },
      ],
    });
    const fixture = TestBed.createComponent(PowerBiPage);
    fixture.componentRef.setInput('vista', vista);
    fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;
    const tabs = [...root.querySelectorAll('nav.tabs a')].map((a) => a.getAttribute('href'));
    const active = root.querySelector('nav.tabs a[aria-current="page"]')?.getAttribute('href');
    const frame = root.querySelector('iframe') as HTMLIFrameElement;
    return { fixture, tabs, active, frame };
  }

  it('al personal EY le muestra las cuatro maquetas incrustadas con su rol', async () => {
    const { fixture, tabs, active, frame } = render('estados', false);
    expect(tabs).toEqual([
      '/tableros/terceros',
      '/tableros/uso',
      '/tableros/estados',
      '/tableros/calidad',
    ]);
    expect(active).toBe('/tableros/estados');
    expect(frame.getAttribute('src')).toBe('maquetas/power-bi/estados.html?embed=1&rol=staff');
    expect(frame.title).toBe('Maqueta: Estados');
    await expectNoA11yViolations(fixture);
  });

  it('al cliente solo le muestra sus tableros y lo devuelve a Terceros si pide uno interno', () => {
    const { tabs, active, frame } = render('calidad', true);
    expect(tabs).toEqual(['/tableros/terceros', '/tableros/uso']);
    expect(active).toBe('/tableros/terceros');
    expect(frame.getAttribute('src')).toBe('maquetas/power-bi/terceros.html?embed=1&rol=client');
  });

  it('una vista desconocida abre Terceros', () => {
    const { frame } = render('../../config.json', false);
    expect(frame.getAttribute('src')).toBe('maquetas/power-bi/terceros.html?embed=1&rol=staff');
  });
});
