import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PageHeader } from '../../shared/ui';

/** Destino de quien abre una sección de administración sin ser administrador. */
@Component({
  selector: 'app-forbidden-page',
  imports: [PageHeader, RouterLink],
  template: `
    <ui-page-header heading="Acceso prohibido">
      <p>Esta sección es solo para administradores de EY. Tu rol no tiene permiso para usarla.</p>
    </ui-page-header>
    <a class="btn primary" routerLink="/inicio">Volver al inicio</a>
  `,
})
export class ForbiddenPage {}
