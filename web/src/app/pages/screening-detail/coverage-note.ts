import { Component, input } from '@angular/core';
import { SEARCH_STATUS } from '../../entities/labels';
import type {
  Finding,
  Screening,
  SourceOutcome,
  SubjectResults,
} from '../../entities/radar.models';

export function identityNote(finding: Finding, source: string): string | null {
  switch (finding.identityEvidence) {
    case 'DocumentMatch':
      return 'Documento coincidente en la fuente.';
    case 'Insufficient':
      return 'Faltan datos para verificar la identidad.';
    case 'NameOnly':
      if (source === 'FINRA') return 'Solo nombre. Verifica el número CRD en BrokerCheck.';
      if (source === 'WBDEBARRED') return 'Solo nombre. El Banco Mundial no verificó el RUC.';
      return 'Solo nombre. Verifica la identidad en la ficha de la fuente.';
    default:
      return null;
  }
}

function reviewNote(outcome: SourceOutcome | null): string | null {
  const result = outcome?.result;
  if (!result || outcome.status !== 'Completed') return 'Consulta sin resultado completo.';
  switch (outcome.reviewCode) {
    case 'VerifyIdentity':
      return 'Identidad pendiente de verificación. Contrasta el registro con otro identificador antes de atribuir el hallazgo.';
    case 'VerifySubjectType':
      return 'Verifica el tipo de sujeto. El nombre figura en otra categoría de OFAC. La identidad no está confirmada.';
    case 'VerifyNewsContext':
      return 'Revisa el rol del tercero y el estado del caso en la evidencia de noticias.';
    case 'ProcessingLimit':
      return 'Se alcanzó un límite de procesamiento de noticias.';
    case 'MissingSeverity':
      return 'Hay coincidencias sin severidad determinada.';
    case 'PartialResult':
      return 'La fuente respondió parcialmente.';
    default:
      if (outcome.reviewCode) return 'Resultado pendiente de revisión.';
      if (result.isPartial) return 'La fuente respondió parcialmente.';
      if (
        ((result.hasMatches || result.matchCount > 0) && !result.findings.length) ||
        result.findings.some((f) => !['High', 'Medium', 'Low'].includes(f.severity ?? ''))
      ) {
        return 'Hay coincidencias sin severidad determinada.';
      }
      return null;
  }
}

export function coverage(screening: Screening | null, subject: SubjectResults | null) {
  const outcomes = new Map((subject?.sources ?? []).map((o) => [o.source, o]));
  const items = (screening?.searches ?? []).map((search) => {
    const outcome = outcomes.get(search.source) ?? null;
    return { search, outcome, review: subject ? reviewNote(outcome) : null };
  });
  const requiresReview =
    screening?.coverage?.reconciled === false ||
    screening?.status === 'CompletedWithErrors' ||
    !items.length ||
    items.some((item) => item.search.status !== 'Completed' || item.review !== null);
  return { items, requiresReview };
}

@Component({
  selector: 'app-coverage-note',
  styles: `
    .warn {
      background: var(--note-bg);
      color: var(--note-ink);
    }
    ul {
      margin: var(--space-2) 0 0;
    }
  `,
  template: ` <div class="alert warn" role="status">
    Evaluación pendiente de revisión. El nivel refleja únicamente los hallazgos disponibles.
    @if (!items().length) {
      No hay fuentes evaluadas.
    } @else {
      <ul>
        @for (item of items(); track item.search.id) {
          @if (item.review; as note) {
            <li>
              {{ item.outcome?.sourceName ?? item.search.source }} ·
              {{
                item.search.errorCode === 'Cancelled'
                  ? 'Cancelada'
                  : item.search.status === 'Completed'
                    ? note
                    : statuses[item.search.status].label
              }}
            </li>
          }
        }
      </ul>
    }
  </div>`,
})
export class CoverageNote {
  readonly items = input.required<ReturnType<typeof coverage>['items']>();
  protected readonly statuses = SEARCH_STATUS;
}
