import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { IdempotencyKeys } from '../../core/api/idempotency-keys';
import { FechaPipe } from '../../core/format/radar-date';
import { DirtyGuard } from '../../core/ui/dirty-guard';
import { ErrorBanner } from '../../core/ui/error-banner';
import { CountrySelect, SourcePicker } from '../../shared/ui';
import { isCountryCode } from '../../entities/countries';
import { documentTypesFor } from '../../entities/document-types';
import { SUBJECT_TYPE } from '../../entities/labels';
import { NOT_APPLICABLE_REASON, applicability } from '../../entities/source-applicability';
import { sourceParameters } from '../../entities/source-parameters';
import type {
  CreateScreeningRequest,
  SearchScope,
  SourceInfo,
  SubjectType,
} from '../../entities/radar.models';

@Component({
  selector: 'app-new-screening-page',
  imports: [FormsModule, ErrorBanner, SourcePicker, CountrySelect, FechaPipe],
  template: `
    <div class="page-head">
      <div>
        <h1>Nueva búsqueda</h1>
        <p>Ingresa los datos del tercero para iniciar con la búsqueda.</p>
      </div>
    </div>

    @if (error(); as failure) {
      <app-error-banner [error]="failure" [retryable]="true" (retry)="retry()" />
    }

    <form class="card form" (ngSubmit)="submit()" #f="ngForm">
      <p class="hint">Los campos marcados con * son obligatorios.</p>
      <div class="row">
        <div class="field">
          <label for="name">Nombre *</label>
          <input id="name" name="name" [(ngModel)]="name" required maxlength="300" />
        </div>
        <div class="field">
          <label for="type">Tipo *</label>
          <select
            id="type"
            name="type"
            [ngModel]="type()"
            (ngModelChange)="setType($event)"
            required
          >
            <option value="Company">{{ typeLabels.Company }}</option>
            <option value="Person">{{ typeLabels.Person }}</option>
          </select>
        </div>
      </div>
      <div class="row">
        <div class="field">
          <label for="country">País *</label>
          <ui-country-select
            inputId="country"
            [required]="true"
            [value]="country()"
            (valueChange)="setCountry($event)"
          />
        </div>
        <div class="field">
          <label for="documentType">Tipo de documento *</label>
          <select
            id="documentType"
            name="documentType"
            required
            [value]="documentType()"
            (change)="documentType.set($any($event.target).value)"
          >
            @for (d of documentOptions(); track d.code) {
              <option [value]="d.code" [selected]="d.code === documentType()">{{ d.label }}</option>
            }
          </select>
        </div>
        <div class="field">
          <label for="taxId">Número de documento *</label>
          <input
            id="taxId"
            name="taxId"
            [ngModel]="taxId()"
            (ngModelChange)="taxId.set($event)"
            required
            maxlength="30"
          />
        </div>
      </div>

      <fieldset>
        <legend>
          Fuentes *
          <span class="counter">{{ selection().size }} de {{ available().length }}</span>
        </legend>
        @if (available().length === 0) {
          <span class="hint">Tu cliente no tiene fuentes seleccionadas.</span>
        } @else {
          @if (supportsScope()) {
            <div class="field">
              <label for="scope">Alcance de la búsqueda</label>
              <select
                id="scope"
                name="scope"
                [value]="scope()"
                (change)="scope.set($any($event.target).value)"
              >
                <option value="Recommended">Recomendada</option>
                <option value="Exhaustive">Exhaustiva</option>
                <option value="Custom">Personalizada</option>
              </select>
              <span class="hint">
                @switch (scope()) {
                  @case ('Recommended') {
                    Incluye las fuentes internacionales y las del país del tercero.
                  }
                  @case ('Exhaustive') {
                    Incluye también fuentes de otros países que admiten consultas por nombre. Puede
                    tardar más.
                  }
                  @case ('Custom') {
                    Elige las fuentes que quieres evaluar, incluidas las que admiten consultas desde
                    otros países.
                  }
                }
              </span>
            </div>
          }
          @if (scope() === 'Custom' || !supportsScope()) {
            <ui-source-picker
              [sources]="available()"
              [(chosen)]="chosen"
              [showChips]="false"
              [showParameters]="true"
            />
          }
        }
        <span class="hint"
          >El documento identifica al tercero en Radar. Solo algunas fuentes lo usan para buscar o
          verificar coincidencias.</span
        >
        @if (preview(); as p) {
          <p class="preview" role="status">
            Se consultarán {{ p.applicable.length }} de {{ selection().size }} fuentes elegidas.
          </p>
          @if (p.applicable.length) {
            <details class="included">
              <summary>Ver fuentes incluidas y requisitos</summary>
              <ul>
                @for (source of p.applicable; track source.code) {
                  <li>
                    <strong>{{ source.name }}</strong>
                    <span class="hint">· {{ parameters(source).key }}</span>
                  </li>
                }
              </ul>
            </details>
          }
          @if (p.notApplicable.length) {
            <details class="not-applicable">
              <summary>{{ p.notApplicable.length }} no aplican a esta búsqueda</summary>
              <ul>
                @for (n of p.notApplicable; track n.source.code) {
                  <li>
                    <strong>{{ n.source.name }}</strong>
                    <span class="hint"
                      >· {{ reasonLabels[n.reason] }} · {{ parameters(n.source).key }}</span
                    >
                  </li>
                }
              </ul>
            </details>
          }
        }
      </fieldset>

      <div class="live">
        <label class="check">
          <input type="checkbox" name="refresh" [(ngModel)]="refresh" />
          Actualizar con fuentes en vivo
        </label>
        <span class="hint"
          >Consulta directamente las fuentes originales, sin usar últimos resultados
          guardados.</span
        >
        @if (lastUpdate(); as at) {
          <span class="hint">Última actualización de fuentes: {{ at | fecha }}</span>
        }
      </div>

      <div class="actions">
        <button class="btn primary" type="submit" [disabled]="!canSubmit()">
          {{ submitting() ? 'Enviando…' : 'Buscar' }}
        </button>
      </div>
    </form>
  `,
  styles: `
    .form {
      display: grid;
      gap: var(--space-4);
    }
    .row {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(min(100%, 220px), 1fr));
      gap: var(--space-4);
    }
    fieldset {
      border: 1px solid var(--border);
      border-radius: var(--radius-sm);
      display: grid;
      gap: var(--space-3);
      min-width: 0;
    }
    legend {
      font-weight: 600;
      padding: 0 var(--space-2);
    }
    .counter {
      font-weight: 500;
      font-size: 0.75rem;
      color: var(--muted);
      margin-left: var(--space-2);
    }
    .preview {
      margin: 0;
      font-weight: 600;
    }
    details ul {
      margin: var(--space-2) 0 0;
      padding-left: var(--space-4);
      max-height: 14rem;
      overflow: auto;
    }
    .live {
      display: grid;
      gap: var(--space-1);
    }
    .check {
      display: flex;
      gap: var(--space-2);
      align-items: center;
    }
    .hint {
      color: var(--muted);
      font-size: 0.75rem;
    }
    .actions {
      display: flex;
      justify-content: flex-end;
    }
  `,
})
export class NewScreeningPage implements OnInit {
  private readonly api = inject(RadarApi);
  private readonly router = inject(Router);
  private readonly idempotency = new IdempotencyKeys();

  constructor() {
    inject(DirtyGuard).register(() => this.dirty(), inject(DestroyRef));
  }

  protected readonly typeLabels = SUBJECT_TYPE;
  protected name = '';
  protected readonly taxId = signal('');
  protected refresh = false;
  protected readonly type = signal<SubjectType>('Company');
  protected readonly country = signal('PE');
  protected readonly documentType = signal('RUC');

  protected readonly available = signal<SourceInfo[]>([]);
  protected readonly chosen = signal<ReadonlySet<string>>(new Set());
  protected readonly scope = signal<SearchScope>('Recommended');
  protected readonly supportsScope = computed(() =>
    this.available().some((s) => s.allowsForeignName !== undefined),
  );
  protected readonly selection = computed(() =>
    this.scope() === 'Custom' || !this.supportsScope()
      ? this.chosen()
      : new Set(this.available().map((s) => s.code)),
  );
  protected readonly parameters = sourceParameters;
  protected readonly submitting = signal(false);
  protected readonly error = signal<UiError | null>(null);

  protected readonly documentOptions = computed(() =>
    documentTypesFor(this.country(), this.type()),
  );
  protected readonly reasonLabels = NOT_APPLICABLE_REASON;
  /** Qué fuentes de las elegidas consultaría el servidor para este tercero (mismas reglas que el planificador). */
  protected readonly preview = computed(() => {
    const chosen = this.selection();
    const sources = this.available().filter((s) => chosen.has(s.code));
    return sources.length
      ? applicability(
          sources,
          { type: this.type(), country: this.country(), taxId: this.taxId() },
          this.scope(),
        )
      : null;
  });
  /** La actualización más reciente de las fuentes del cliente (última consulta en vivo registrada). */
  protected readonly lastUpdate = computed(
    () =>
      this.available()
        .map((s) => s.lastRetrievedAt)
        .filter((at): at is string => !!at)
        .sort()
        .at(-1) ?? null,
  );

  protected readonly countryValid = () => isCountryCode(this.country());
  /** Hay datos escritos que se perderían al cambiar de cliente o de proyecto. */
  protected readonly dirty = () =>
    !this.submitting() && !!(this.name.trim() || this.taxId().trim() || this.refresh);
  protected readonly canSubmit = () =>
    !this.submitting() &&
    !!this.name.trim() &&
    !!this.taxId().trim() &&
    !!this.documentType() &&
    this.countryValid() &&
    !!this.preview()?.applicable.length;

  protected setType(type: SubjectType): void {
    this.type.set(type);
    this.syncDocumentType();
  }

  protected setCountry(code: string): void {
    this.country.set(code);
    this.syncDocumentType();
  }

  /** Si el documento elegido ya no aplica al país o al tipo de persona, pasa al primero que sí aplica. */
  private syncDocumentType(): void {
    const options = this.documentOptions();
    if (!options.some((d) => d.code === this.documentType())) {
      this.documentType.set(options[0].code);
    }
  }

  ngOnInit(): void {
    this.loadSources();
  }

  /** Reintenta lo que falló: enviar la búsqueda (con la misma Idempotency-Key) o cargar las fuentes. */
  protected retry(): void {
    if (this.available().length) {
      void this.submit();
    } else {
      this.error.set(null);
      this.loadSources();
    }
  }

  private loadSources(): void {
    void this.api
      .sources()
      .then((all) => {
        const mine = all.filter((s) => s.selected && s.isActive !== false);
        this.available.set(mine);
        this.chosen.set(new Set(mine.map((s) => s.code)));
      })
      .catch((e) => this.error.set(uiError(e)));
  }

  protected async submit(): Promise<void> {
    if (!this.canSubmit()) {
      return;
    }
    this.submitting.set(true);
    this.error.set(null);
    const all = this.scope() !== 'Custom' && this.selection().size === this.available().length;
    const request: CreateScreeningRequest = {
      subject: {
        name: this.name.trim(),
        type: this.type(),
        country: this.country(),
        taxId: this.taxId().trim(),
        documentType: this.documentType(),
      },
      ...(this.scope() === 'Recommended' ? {} : { scope: this.scope() }),
      ...(all ? {} : { sources: [...this.selection()] }),
      ...(this.refresh ? { refresh: true } : {}),
    };
    try {
      const created = await this.api.createScreening(request, this.idempotency.keyFor(request));
      this.idempotency.release();
      await this.router.navigate(['/busquedas', created.id]);
    } catch (e) {
      this.error.set(uiError(e));
      this.submitting.set(false);
    }
  }
}
