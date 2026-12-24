import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RadarApi } from '../../core/api/radar-api';
import { AuthService } from '../../core/auth/auth.service';
import { TenantService } from '../../core/tenant/tenant.service';
import { toProjects } from '../../core/tenant/to-projects';
import { DEV_PERSONAS } from '../../../environments/dev-auth';

/**
 * Herramienta de desarrollo local (no existe en QA ni en producción): elegir la identidad con la que se ve el portal y,
 * sin login, cargar las aplicaciones y clientes reales de Radar en el selector de contexto. Llega diferida, fuera del
 * arranque del portal.
 */
@Component({
  selector: 'app-dev-bar',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'dev-bar', role: 'region', 'aria-label': 'Herramientas de desarrollo' },
  template: `
    <span>Entorno local</span>
    <label for="persona">Ver como</label>
    <select
      id="persona"
      [value]="auth.persona()"
      (change)="auth.switchPersona($any($event.target).value)"
    >
      @for (p of personas; track p.email) {
        <option [value]="p.email" [selected]="p.email === auth.persona()">{{ p.label }}</option>
      }
    </select>
  `,
  styles: `
    :host {
      position: fixed;
      right: 14px;
      bottom: 14px;
      z-index: 50;
      display: flex;
      align-items: center;
      gap: var(--space-2);
      padding: 6px 6px 6px 12px;
      border-radius: 999px;
      background: var(--surface);
      box-shadow:
        0 0 0 1px var(--pop-ring),
        var(--pop-shadow);
      font-size: 0.75rem;
      color: var(--muted);
    }
    label {
      padding-left: var(--space-2);
      border-left: 1px solid var(--border);
      color: var(--text);
      font-weight: 500;
    }
    select {
      width: auto;
      height: 28px;
      min-height: 0;
      padding-block: 0;
      border-radius: 999px;
      font-size: 0.75rem;
    }
    @media (max-width: 900px) {
      span {
        display: none;
      }
    }
  `,
})
export class DevBar {
  protected readonly auth = inject(AuthService);
  protected readonly personas = DEV_PERSONAS;

  constructor() {
    const tenant = inject(TenantService);
    if (this.auth.isClient()) {
      return;
    }
    // Sin login, los proyectos y sus clientes salen del catálogo real de Radar; si falla se queda el de desarrollo.
    const api = inject(RadarApi);
    void Promise.all([api.adminApplications(), api.adminTenants()])
      .then(([applications, tenants]) => {
        const projects = toProjects(applications, tenants);
        if (projects.length) {
          tenant.setProjects(projects);
        }
        tenant.adopt(new URLSearchParams(location.search).get('cliente'));
      })
      .catch(() => undefined);
  }
}
