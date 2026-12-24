import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { expectNoA11yViolations } from '../../../testing/a11y';
import { ForbiddenPage } from './forbidden-page';

describe('ForbiddenPage', () => {
  it('explica que la sección es solo para administradores y ofrece volver al inicio', async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(ForbiddenPage);
    fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;
    expect(root.textContent).toContain('Acceso prohibido');
    expect(root.querySelector('a[href="/inicio"]')).not.toBeNull();
    await expectNoA11yViolations(fixture);
  });
});
