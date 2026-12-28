import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { expectNoA11yViolations } from '../../../testing/a11y';
import { SourcesReadonlyPage } from './sources-readonly-page';

describe('SourcesReadonlyPage', () => {
  it('lista las fuentes del cliente sin controles de edición', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const controller = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(SourcesReadonlyPage);
    fixture.detectChanges();
    controller.expectOne('/api/v1/sources').flush([
      {
        code: 'SUNAT',
        name: 'SUNAT',
        description: 'Registro tributario',
        country: 'PE',
        category: 'Tax',
        selected: true,
        isActive: true,
        websiteUrl: 'https://www.sunat.gob.pe',
      },
      { code: 'x', name: 'Otra', description: '', country: null, category: 'Tax', selected: false },
    ]);
    await new Promise((resolve) => setTimeout(resolve));
    fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.querySelectorAll('tbody tr').length).toBe(1);
    expect(root.textContent).toContain('Perú');
    expect(root.querySelector('details summary')?.textContent).toContain(
      'RUC válido de 11 dígitos',
    );
    expect(root.querySelector('tbody button, tbody input[type=checkbox]')).toBeNull();
    const link = root.querySelector('tbody a') as HTMLAnchorElement;
    expect(link.getAttribute('href')).toBe('https://www.sunat.gob.pe');
    expect(link.target).toBe('_blank');
    expect(link.rel).toBe('noopener noreferrer');
    controller.expectNone((r) => r.url.includes('/endpoints'));
    await expectNoA11yViolations(fixture);
  });
});
