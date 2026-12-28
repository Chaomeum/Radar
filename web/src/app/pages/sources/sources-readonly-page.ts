import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { ErrorBanner } from '../../core/ui/error-banner';
import { sourceParameters } from '../../entities/source-parameters';
import { appliesTo } from '../../entities/source-applicability';
import { SOURCE_CATEGORY } from '../../entities/labels';
import type { SourceCategory, SourceInfo } from '../../entities/radar.models';
import { CountryNamePipe, EmptyState, PageHeader, Pager, PagingState } from '../../shared/ui';

/** Vista de solo lectura de las fuentes de un cliente: solo el administrador de EY decide cuáles tiene. */
@Component({
  selector: 'app-sources-readonly-page',
  imports: [ErrorBanner, PageHeader, EmptyState, CountryNamePipe, Pager],
  template: `
    <ui-page-header heading="Fuentes">
      <p>Consulta los datos que utiliza cada fuente. EY gestiona esta lista.</p>
    </ui-page-header>
    @if (error(); as failure) {
      <app-error-banner [error]="failure" [retryable]="true" (retry)="load()" />
    }
    @if (loading()) {
      <ui-empty-state [live]="true">Cargando fuentes…</ui-empty-state>
    } @else if (!rows().length) {
      <ui-empty-state>Tu cliente aún no tiene fuentes asignadas.</ui-empty-state>
    } @else {
      <div class="table-card">
        <div class="scroll">
          <table aria-label="Fuentes disponibles">
            <thead>
              <tr>
                <th scope="col">Nombre</th>
                <th scope="col">Categoría</th>
                <th scope="col">País</th>
                <th scope="col">Descripción</th>
                <th scope="col">Estado</th>
                <th scope="col">Sitio oficial</th>
              </tr>
            </thead>
            <tbody>
              @for (s of sourcesPage().rows; track s.code) {
                <tr>
                  <td>
                    <strong>{{ s.name }}</strong>
                  </td>
                  <td>
                    <span class="badge info">{{ category(s.category) }}</span>
                  </td>
                  <td>{{ s.country ? (s.country | countryName) : 'Internacional' }}</td>
                  <td>
                    {{ s.description }}
                    <details>
                      <summary>Datos de consulta · {{ parameters(s).key }}</summary>
                      @if (appliesTo(s); as type) {
                        <p>
                          Tipo de sujeto ·
                          {{ type === 'Ambas' ? 'Persona natural o jurídica' : type }}
                        </p>
                      }
                      <p>{{ parameters(s).guidance }}</p>
                    </details>
                  </td>
                  <td>
                    <span class="badge" [class]="s.isActive === false ? 'neutral' : 'success'">
                      {{ s.isActive === false ? 'Deshabilitada' : 'Activa' }}
                    </span>
                  </td>
                  <td>
                    @if (s.websiteUrl) {
                      <a
                        [href]="s.websiteUrl"
                        target="_blank"
                        rel="noopener noreferrer"
                        [attr.aria-label]="
                          'Sitio oficial de ' + s.name + ' (se abre en una pestaña nueva)'
                        "
                      >
                        Sitio oficial
                      </a>
                    } @else {
                      —
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <ui-pager
          [label]="sourcesPage().label"
          [page]="sourcesPage().page"
          [pages]="sourcesPage().pages"
          [size]="sourcesPage().size"
          (sizeChange)="paging.setSize('sources', $event)"
          (step)="paging.step('sources', $event, sourcesPage())"
        />
      </div>
    }
  `,
})
export class SourcesReadonlyPage implements OnInit {
  private readonly api = inject(RadarApi);
  protected readonly sources = signal<SourceInfo[]>([]);
  protected readonly rows = computed(() => this.sources().filter((s) => s.selected !== false));
  protected readonly paging = new PagingState();
  protected readonly sourcesPage = computed(() =>
    this.paging.view('sources', this.rows(), 'fuentes'),
  );
  protected readonly loading = signal(true);
  protected readonly error = signal<UiError | null>(null);

  protected readonly parameters = sourceParameters;
  protected readonly appliesTo = appliesTo;
  protected category = (key: string) => SOURCE_CATEGORY[key as SourceCategory] ?? key;

  ngOnInit(): void {
    void this.load();
  }

  protected async load(): Promise<void> {
    this.error.set(null);
    try {
      this.sources.set(await this.api.sources());
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.loading.set(false);
    }
  }
}
