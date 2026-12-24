import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import type { NotApplicableSource, SourceSearch } from '../../entities/radar.models';

const REASON: Record<string, string> = {
  SubjectTypeNotSupported: 'tipo de persona',
  CountryMismatch: 'país',
};

/** Cuántas de las fuentes elegidas se consultaron y cuáles no aplican al sujeto (tipo de persona o país). */
@Component({
  selector: 'app-applicability-note',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (selectedCount(); as selected) {
      <p class="muted note" role="status">
        {{ selected }} elegidas: {{ searches().length }} consultadas{{ failedText() }},
        {{ excluded().length }} no aplican (tipo de persona o país).
      </p>
      @if (excluded().length) {
        <details class="note-list">
          <summary>Ver las {{ excluded().length }} que no aplican</summary>
          <ul>
            @for (item of excluded(); track item.source) {
              <li>
                <strong>{{ item.source }}</strong> · {{ reasonLabel(item.reason) }}
              </li>
            }
          </ul>
        </details>
      }
    }
  `,
  styles: `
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
  readonly selectedCount = input<number | null | undefined>();
  readonly notApplicable = input<readonly NotApplicableSource[] | null | undefined>();
  readonly searches = input.required<readonly SourceSearch[]>();

  protected readonly excluded = computed(() => this.notApplicable() ?? []);
  protected readonly failedText = computed(() => {
    const failed = this.searches().filter((search) => search.status === 'Failed').length;
    return failed ? ` (${failed} falló)` : '';
  });

  protected reasonLabel(reason: string): string {
    return REASON[reason] ?? reason;
  }
}
