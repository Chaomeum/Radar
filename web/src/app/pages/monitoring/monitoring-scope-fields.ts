import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  effect,
  inject,
  model,
  signal,
  untracked,
} from '@angular/core';
import { RadarApi } from '../../core/api/radar-api';
import { COUNTRIES } from '../../entities/countries';
import { SECTORS, THIRD_PARTY_TYPES } from '../../entities/inventory';
import { RISK_LEVEL } from '../../entities/labels';
import type { MonitoringScope } from '../../entities/radar.models';
import { CountrySelect, LatestRequest } from '../../shared/ui';

type ListKey = 'thirdPartyTypes' | 'sectors' | 'countries' | 'riskLevels' | 'personTypes';

const PREVIEW_DELAY_MS = 250;

/** Alcance de una programación: todos los proveedores o filtros por catálogo, con el conteo estimado de incluidos. */
@Component({
  selector: 'app-monitoring-scope-fields',
  imports: [CountrySelect],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <fieldset class="scope">
      <legend>Alcance</legend>
      <div class="modes" role="radiogroup" aria-label="Qué proveedores se revisan">
        <label class="mode">
          <input type="radio" name="scope-mode" [checked]="scope().all" (change)="setAll(true)" />
          Todos los proveedores
        </label>
        <label class="mode">
          <input type="radio" name="scope-mode" [checked]="!scope().all" (change)="setAll(false)" />
          Filtrar por…
        </label>
      </div>
      @if (!scope().all) {
        <div class="groups">
          <fieldset class="group">
            <legend>Tipo de tercero</legend>
            @for (t of thirdPartyTypes; track t[0]) {
              <label class="check">
                <input type="checkbox" [checked]="has('thirdPartyTypes', t[0])" (change)="toggle('thirdPartyTypes', t[0])" />
                <span>{{ t[1] }}</span>
              </label>
            }
          </fieldset>
          <fieldset class="group">
            <legend>Nivel de riesgo actual</legend>
            @for (r of risks; track r[0]) {
              <label class="check">
                <input type="checkbox" [checked]="has('riskLevels', r[0])" (change)="toggle('riskLevels', r[0])" />
                <span>{{ r[1] }}</span>
              </label>
            }
          </fieldset>
          <fieldset class="group">
            <legend>Tipo de persona</legend>
            <label class="check">
              <input type="checkbox" [checked]="has('personTypes', 'Company')" (change)="toggle('personTypes', 'Company')" />
              <span>Empresa</span>
            </label>
            <label class="check">
              <input type="checkbox" [checked]="has('personTypes', 'Person')" (change)="toggle('personTypes', 'Person')" />
              <span>Persona natural</span>
            </label>
          </fieldset>
          <fieldset class="group wide">
            <legend>Sector</legend>
            <div class="checks">
              @for (s of sectors; track s[0]) {
                <label class="check">
                  <input type="checkbox" [checked]="has('sectors', s[0])" (change)="toggle('sectors', s[0])" />
                  <span>{{ s[1] }}</span>
                </label>
              }
            </div>
          </fieldset>
          <div class="group wide field">
            <label for="scope-country">País</label>
            <ui-country-select inputId="scope-country" [value]="''" (valueChange)="addCountry($event)" />
            @if (scope().countries.length) {
              <ul class="chips" aria-label="Países incluidos">
                @for (code of scope().countries; track code) {
                  <li class="chip">
                    {{ countryName(code) }}
                    <button type="button" [attr.aria-label]="'Quitar ' + countryName(code)" (click)="toggle('countries', code)">×</button>
                  </li>
                }
              </ul>
            }
          </div>
        </div>
      }
      <p class="count" role="status" aria-live="polite">
        @if (suppliers() === null) {
          Calculando proveedores incluidos…
        } @else if (!scope().all && !hasFilters()) {
          Elige al menos un filtro o revisa todos los proveedores.
        } @else {
          <strong>{{ suppliers() }}</strong> {{ suppliers() === 1 ? 'proveedor incluido' : 'proveedores incluidos' }}
        }
      </p>
    </fieldset>
  `,
  styles: `
    .scope,
    .group {
      display: grid;
      align-content: start;
      gap: var(--space-2);
      min-width: 0;
      margin: 0;
    }
    .scope {
      gap: var(--space-3);
    }
    .modes {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-4);
    }
    .mode,
    .check {
      display: flex;
      align-items: center;
      gap: var(--space-2);
      font-weight: 400;
    }
    .groups {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(200px, 1fr));
      gap: var(--space-4);
    }
    .wide {
      grid-column: 1 / -1;
    }
    .checks {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(190px, 1fr));
      gap: var(--space-1) var(--space-3);
    }
    .chip button {
      border: 0;
      background: transparent;
      color: inherit;
      cursor: pointer;
    }
    .count {
      margin: 0;
      color: var(--muted);
    }
  `,
})
export class MonitoringScopeFields {
  private readonly api = inject(RadarApi);
  private readonly latest = new LatestRequest();
  private timer: ReturnType<typeof setTimeout> | undefined;

  /** Alcance en edición (`[(scope)]`). */
  readonly scope = model.required<MonitoringScope>();

  protected readonly thirdPartyTypes = Object.entries(THIRD_PARTY_TYPES);
  protected readonly sectors = Object.entries(SECTORS);
  protected readonly risks = Object.entries(RISK_LEVEL).map(([code, r]) => [code, r.label] as const);
  protected readonly suppliers = signal<number | null>(null);

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      clearTimeout(this.timer);
      this.latest.cancel();
    });
    effect(() => {
      const scope = this.scope();
      untracked(() => this.preview(scope));
    });
  }

  protected has(key: ListKey, value: string): boolean {
    return this.scope()[key].includes(value);
  }

  protected hasFilters(): boolean {
    const s = this.scope();
    return !!(s.thirdPartyTypes.length || s.sectors.length || s.countries.length || s.riskLevels.length || s.personTypes.length);
  }

  protected setAll(all: boolean): void {
    this.scope.update((s) => ({ ...s, all }));
  }

  protected toggle(key: ListKey, value: string): void {
    this.scope.update((s) => ({
      ...s,
      [key]: s[key].includes(value) ? s[key].filter((v) => v !== value) : [...s[key], value],
    }));
  }

  protected addCountry(code: string): void {
    if (code && !this.has('countries', code)) {
      this.toggle('countries', code);
    }
  }

  protected countryName(code: string): string {
    return COUNTRIES.find((c) => c.code === code)?.name ?? code;
  }

  private preview(scope: MonitoringScope): void {
    clearTimeout(this.timer);
    if (!scope.all && !this.hasFilters()) {
      this.latest.cancel();
      this.suppliers.set(0);
      return;
    }
    this.suppliers.set(null);
    this.timer = setTimeout(() => {
      void this.latest
        .run(() => this.api.previewMonitoringScope(scope))
        .then((r) => r && this.suppliers.set(r.suppliers))
        .catch(() => this.suppliers.set(0));
    }, PREVIEW_DELAY_MS);
  }
}
