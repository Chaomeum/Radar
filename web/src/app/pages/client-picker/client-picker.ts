import { Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { coverOf } from '../../core/tenant/seal';
import { TenantLogos } from '../../core/tenant/tenant-logos';
import {
  type ProjectOption,
  type TenantOption,
  TenantService,
} from '../../core/tenant/tenant.service';
// Imports directos, no el barrel `shared/ui`: esta pantalla va en el bundle inicial y el barrel arrastraría toda la UI.
import { EmptyState } from '../../shared/ui/empty-state';
import { PageHeader } from '../../shared/ui/page-header';
import { Seal } from '../../shared/ui/seal';

/** Primera pantalla del administrador de EY: paso 1 elige la aplicación y paso 2 el cliente de esa aplicación. */
@Component({
  selector: 'app-client-picker',
  imports: [PageHeader, EmptyState, Seal],
  template: `
    @if (selected(); as project) {
      <ui-page-header heading="Elige un cliente">
        <p>
          Clientes de <strong>{{ project.name }}</strong>. Trabajarás con sus búsquedas, terceros y
          avisos.
        </p>
      </ui-page-header>
      <p><button type="button" class="btn" (click)="app.set(null)">← Cambiar aplicación</button></p>
      <div class="picker-grid">
        @for (t of project.tenants; track t.code) {
          <button type="button" class="picker-card" (click)="choose(project.code, t.code)">
            <span class="picker-avatar seal" aria-hidden="true" [style.--cover]="cover(project)">
              <ui-seal [code]="t.code" [logo]="logo(t)" />
            </span>
            <strong>{{ t.name }}</strong>
            <small>{{ project.name }}</small>
          </button>
        } @empty {
          <ui-empty-state>Esta aplicación todavía no tiene clientes.</ui-empty-state>
        }
      </div>
    } @else {
      <ui-page-header heading="Elige una aplicación">
        <p>
          Primero la aplicación que consume Radar; después, el cliente con el que vas a trabajar.
        </p>
      </ui-page-header>
      <div class="picker-grid">
        @for (project of tenant.projects(); track project.code) {
          <button type="button" class="picker-card" (click)="app.set(project.code)">
            <span class="picker-avatar" aria-hidden="true" [style.--cover]="cover(project)">{{
              project.name.charAt(0).toUpperCase()
            }}</span>
            <strong>{{ project.name }}</strong>
            <small
              >{{ project.tenants.length }}
              {{ project.tenants.length === 1 ? 'cliente' : 'clientes' }}</small
            >
          </button>
        } @empty {
          <ui-empty-state>Aún no hay aplicaciones. Créalas en Clientes y fuentes.</ui-empty-state>
        }
      </div>
    }
  `,
})
export class ClientPicker {
  protected readonly tenant = inject(TenantService);
  private readonly router = inject(Router);
  private readonly logos = inject(TenantLogos);
  protected readonly app = signal<string | null>(null);
  protected readonly selected = computed(
    () => this.tenant.projects().find((p) => p.code === this.app()) ?? null,
  );

  /** Misma tapa y mismo sello (o logo) que en la tarjeta y el selector de contexto. */
  protected readonly cover = (app: ProjectOption) => `var(--cover-${coverOf(app.code, app.color)})`;
  protected readonly logo = (client: TenantOption) =>
    this.logos.src(client.code, client.logoVersion);

  protected choose(project: string, tenant: string): void {
    this.tenant.pick(project, tenant);
    void this.router.navigateByUrl('/inicio');
  }
}
