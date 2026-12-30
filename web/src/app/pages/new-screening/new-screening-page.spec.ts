import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { NewScreeningPage } from './new-screening-page';

describe('NewScreeningPage', () => {
  let controller: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
    controller = TestBed.inject(HttpTestingController);
  });

  const setup = async () => {
    const fixture = TestBed.createComponent(NewScreeningPage);
    fixture.detectChanges();
    controller.expectOne('/api/v1/sources').flush([
      {
        code: 'OFAC',
        name: 'OFAC',
        selected: true,
        subjectTypes: ['Company', 'Person'],
        requirements: [],
      },
      { code: 'PJ', name: 'PJ', selected: false, subjectTypes: [], requirements: [] },
    ]);
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture;
  };

  const type = (el: HTMLInputElement, value: string) => {
    el.value = value;
    el.dispatchEvent(new Event('input'));
  };

  it('habilita Buscar al escribir un nombre y solo ofrece las fuentes del cliente', async () => {
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    const button = root.querySelector('button[type=submit]') as HTMLButtonElement;

    expect(button.disabled).toBe(true);
    (root.querySelector('.picker-trigger') as HTMLButtonElement).click();
    fixture.detectChanges();
    expect(root.querySelectorAll('.picker-row input[type=checkbox]').length).toBe(1);
    expect(root.querySelector('.picker-row small')?.textContent).toContain('Nombre o razón social');

    type(root.querySelector('#name') as HTMLInputElement, 'ACME SAC');
    type(root.querySelector('#taxId') as HTMLInputElement, '20100070970');
    await fixture.whenStable();
    fixture.detectChanges();

    expect(button.disabled).toBe(false);
  });

  it('avisa cuántas de las fuentes elegidas se consultarán y por qué las demás no aplican', async () => {
    const fixture = TestBed.createComponent(NewScreeningPage);
    fixture.detectChanges();
    const source = (code: string, country: string, types: string[], taxId = false) => ({
      code,
      name: code,
      country,
      selected: true,
      subjectTypes: types,
      requirements: taxId ? [{ field: 'taxId', description: '' }] : [],
    });
    controller
      .expectOne('/api/v1/sources')
      .flush([
        source('OFAC', 'INT', ['Person', 'Company']),
        source('SMV', 'PE', ['Company']),
        source('SUNAT', 'PE', ['Company'], true),
        source('CGR', 'PE', ['Person']),
        source('SECOP', 'CO', ['Person', 'Company']),
      ]);
    await fixture.whenStable();
    fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;
    const preview = () => root.querySelector('.preview')?.textContent?.replace(/\s+/g, ' ').trim();

    expect(preview()).toBe('Se consultarán 2 de 5 fuentes elegidas.');
    expect(root.querySelector('.not-applicable summary')?.textContent).toContain('3 no aplican');
    const reasons = root.querySelector('.not-applicable ul')?.textContent ?? '';
    expect(reasons).toContain('Falta el número de documento');
    expect(reasons).toContain('No aplica a este tipo de persona');
    expect(reasons).toContain('Solo consulta sujetos de otro país');

    type(root.querySelector('#taxId') as HTMLInputElement, '20100070970');
    await fixture.whenStable();
    fixture.detectChanges();
    expect(preview()).toBe('Se consultarán 3 de 5 fuentes elegidas.');
  });

  it.each(['Exhaustive', 'Custom'])(
    'anticipa la apertura por nombre y envía %s sin cambiar el país',
    async (mode) => {
      const fixture = TestBed.createComponent(NewScreeningPage);
      fixture.detectChanges();
      const source = (code: string, country: string, allowsForeignName: boolean) => ({
        code,
        name: code,
        country,
        selected: true,
        subjectTypes: ['Company'],
        requirements: [],
        allowsForeignName,
      });
      controller
        .expectOne('/api/v1/sources')
        .flush([
          source('OFAC', 'INT', false),
          source('FINRA', 'US', true),
          source('SECOP', 'CO', false),
          { ...source('FBI', 'US', true), subjectTypes: ['Person'] },
          { ...source('SIC', 'CO', true), selected: false },
        ]);
      await fixture.whenStable();
      fixture.detectChanges();
      vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
      const root = fixture.nativeElement as HTMLElement;
      const scope = root.querySelector<HTMLSelectElement>('#scope')!;
      expect(scope.value).toBe('Recommended');
      expect(root.querySelector('.preview')?.textContent).toContain('1 de 4');
      scope.value = mode;
      scope.dispatchEvent(new Event('change'));
      type(root.querySelector('#name') as HTMLInputElement, 'Empresa Uno');
      type(root.querySelector('#taxId') as HTMLInputElement, '20100070970');
      await fixture.whenStable();
      fixture.detectChanges();
      expect(root.querySelector('.preview')?.textContent).toContain('2 de 4');
      expect(root.querySelector('.included')?.textContent).toContain('FINRA');
      expect(root.querySelector('.not-applicable')?.textContent).toContain('SECOP');
      expect(root.querySelector('.not-applicable')?.textContent).toContain('FBI');
      if (mode === 'Custom') {
        root.querySelector<HTMLButtonElement>('.picker-trigger')!.click();
        fixture.detectChanges();
        const row = [...root.querySelectorAll('.picker-row')].find((el) =>
          el.textContent?.includes('OFAC'),
        )!;
        row.querySelector<HTMLInputElement>('input')!.click();
        await fixture.whenStable();
        fixture.detectChanges();
        expect(root.querySelector('.preview')?.textContent).toContain('1 de 3');
      }
      root.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
      const req = controller.expectOne('/api/v1/screenings');
      expect(req.request.body.scope).toBe(mode);
      expect(req.request.body.subject.country).toBe('PE');
      expect(req.request.body.sources).toEqual(
        mode === 'Custom' ? ['FINRA', 'SECOP', 'FBI'] : undefined,
      );
      req.flush({ id: 'scope' });
      await fixture.whenStable();
    },
  );

  it('muestra los tipos de documento según país y tipo de persona', async () => {
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    const options = () =>
      [...(root.querySelector('#documentType') as HTMLSelectElement).options].map((o) => o.value);

    expect(options()).toEqual(['RUC', 'OTRO']);

    const type = root.querySelector('#type') as HTMLSelectElement;
    type.value = 'Person';
    type.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    fixture.detectChanges();
    expect(options()).toEqual(['RUC', 'DNI', 'CE', 'PASAPORTE', 'OTRO']);

    const country = root.querySelector('#country') as HTMLSelectElement;
    country.value = 'BR';
    country.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    fixture.detectChanges();
    expect(options()).toEqual(['CPF', 'OTRO']);
    expect((root.querySelector('#documentType') as HTMLSelectElement).value).toBe('CPF');
  });

  it('trae todas las fuentes marcadas y exige al menos una', async () => {
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    type(root.querySelector('#name') as HTMLInputElement, 'ACME SAC');
    type(root.querySelector('#taxId') as HTMLInputElement, '20100070970');
    await fixture.whenStable();
    fixture.detectChanges();
    const button = root.querySelector('button[type=submit]') as HTMLButtonElement;
    expect(root.querySelector('.counter')?.textContent).toContain('1 de 1');
    // La selección se resume en el botón; la lista no crece con cada fuente marcada.
    expect(root.querySelector('.picker-trigger')?.textContent).toContain('1 seleccionadas');
    expect(root.querySelector('.picked')).toBeNull();
    expect(button.disabled).toBe(false);

    (root.querySelector('.picker-trigger') as HTMLButtonElement).click();
    fixture.detectChanges();
    (root.querySelector('.picker-row input[type=checkbox]') as HTMLInputElement).click();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(button.disabled).toBe(true);
  });

  it('envía el código ISO del país elegido y navega al detalle', async () => {
    const fixture = await setup();
    const router = TestBed.inject(Router);
    const navigate = vi.spyOn(router, 'navigate').mockResolvedValue(true);
    const root = fixture.nativeElement as HTMLElement;

    type(root.querySelector('#name') as HTMLInputElement, ' ACME SAC ');
    const country = root.querySelector('#country') as HTMLSelectElement;
    country.value = 'CO';
    country.dispatchEvent(new Event('change'));
    type(root.querySelector('#taxId') as HTMLInputElement, '20100070970');
    await fixture.whenStable();
    fixture.detectChanges();
    (root.querySelector('button[type=submit]') as HTMLButtonElement).click();

    const req = controller.expectOne('/api/v1/screenings');
    expect(req.request.body).toEqual({
      subject: {
        name: 'ACME SAC',
        type: 'Company',
        country: 'CO',
        taxId: '20100070970',
        documentType: 'NIT',
      },
    });
    req.flush({ id: 'nuevo' });
    await fixture.whenStable();
    expect(navigate).toHaveBeenCalledWith(['/busquedas', 'nuevo']);
  });

  it('ofrece los 249 países ISO y exige elegir uno', async () => {
    const fixture = await setup();
    const root = fixture.nativeElement as HTMLElement;
    const country = root.querySelector('#country') as HTMLSelectElement;
    const button = root.querySelector('button[type=submit]') as HTMLButtonElement;

    expect(country.tagName).toBe('SELECT');
    expect(country.options.length).toBe(250);
    expect(country.value).toBe('PE');

    type(root.querySelector('#name') as HTMLInputElement, 'ACME SAC');
    country.value = '';
    country.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    fixture.detectChanges();
    expect(button.disabled).toBe(true);
  });

  it('manda refresh solo cuando se marca la casilla', async () => {
    const fixture = await setup();
    vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const root = fixture.nativeElement as HTMLElement;

    type(root.querySelector('#name') as HTMLInputElement, 'ACME SAC');
    type(root.querySelector('#taxId') as HTMLInputElement, '20100070970');
    (root.querySelector('input[name=refresh]') as HTMLInputElement).click();
    await fixture.whenStable();
    fixture.detectChanges();
    (root.querySelector('button[type=submit]') as HTMLButtonElement).click();

    const req = controller.expectOne('/api/v1/screenings');
    expect(req.request.body.refresh).toBe(true);
    req.flush({ id: 'nuevo' });
    await fixture.whenStable();
  });
});
