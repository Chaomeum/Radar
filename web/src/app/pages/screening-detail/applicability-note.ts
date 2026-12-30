import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import type { Screening } from '../../entities/radar.models';

const REASON: Record<string, string> = {
  SubjectTypeNotSupported: 'tipo de persona',
  CountryMismatch: 'país',
};

/** Cuántas de las fuentes elegidas se consultaron y cuáles no aplican al sujeto (tipo de persona o país). */
@Component({
  selector: 'app-applicability-note',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (screening().coverage; as c) {
      <div class="note" role="status">
        <strong>Cobertura de fuentes</strong>
        <p>
          @if (c.selected != null && c.excluded != null) {
            Elegidas {{ c.selected }} · Excluidas {{ c.excluded }} ·
          } @else {
            Selección original sin registro ·
          }
          Planificadas {{ c.planned }}
        </p>
        <p>Completadas · Sin caché {{ c.fresh }} · Desde caché {{ c.cached }}</p>
        <p class="muted">
          Omitidas {{ c.skipped }} · Con error {{ c.failed }} · Expiradas {{ c.expired }} ·
          Canceladas {{ c.cancelled }} · En curso {{ c.inProgress }}
        </p>
        @if (c.reconciled === false) {
          <p class="alert warn">
            El total elegido difiere de la suma de fuentes planificadas y excluidas.
          </p>
        }
      </div>
    } @else if (screening().selectedCount != null) {
      <p class="muted note" role="status">
        Elegidas {{ screening().selectedCount }} · Excluidas {{ excluded().length }} · Planificadas
        {{ screening().searches.length }}
      </p>
    }
    @if (excluded().length) {
      <details class="note-list">
        <summary>Ver fuentes excluidas ({{ excluded().length }})</summary>
        <ul>
          @for (item of excluded(); track item.source) {
            <li>
              <strong>{{ item.source }}</strong> · {{ reasonLabel(item.reason) }}
            </li>
          }
        </ul>
      </details>
    }
  `,
  styles: `
    .note p {
      margin: var(--space-1) 0;
    }
    .note {
      margin: 0 0 var(--space-3);
    }
    .note-list {
      margin: 0 0 var(--space-3);
    }
    .note-list ul {
      margin: var(--space-2) 0 0;
      padding-left: var(--space-5);
    }
  `,
})
export class ApplicabilityNote {
  readonly screening = input.required<Screening>();
  protected readonly excluded = computed(() => this.screening().notApplicable ?? []);

  protected reasonLabel(reason: string): string {
    return REASON[reason] ?? reason;
  }
}
