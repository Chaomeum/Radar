import { ChangeDetectionStrategy, Component, computed, input, model, signal } from '@angular/core';
import { sourceParameters } from '../../entities/source-parameters';
import { SOURCE_CATEGORY } from '../../entities/labels';
import { countryName } from '../../entities/countries';
import type { SourceInfo } from '../../entities/radar.models';

/** Campos que el selector necesita de una fuente. */
export type PickableSource = Pick<SourceInfo, 'code' | 'name' | 'category'> & {
  country: string | null;
  requirements?: SourceInfo['requirements'];
  subjectTypes?: SourceInfo['subjectTypes'];
};

/** Selector desplegable de fuentes con búsqueda, «marcar todas» y chips de lo elegido. Sin selección = el contenedor decide el significado (`emptySummary`). */
@Component({
  selector: 'ui-source-picker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './source-picker.html',
  styleUrl: './source-picker.scss',
})
export class SourcePicker {
  protected readonly countryName = countryName;
  protected readonly parameters = sourceParameters;
  readonly showParameters = input(false);
  readonly sources = input.required<readonly PickableSource[]>();
  readonly chosen = model<ReadonlySet<string>>(new Set());
  /** Texto del botón cuando no hay ninguna elegida; si se omite, muestra «0 seleccionadas». */
  readonly emptySummary = input<string | null>(null);
  /** Chips con lo elegido bajo el selector; el contenedor puede mostrar su propia tabla. */
  readonly showChips = input(true);

  protected readonly open = signal(false);
  protected readonly query = signal('');

  protected readonly list = computed(() => {
    const q = this.query().trim().toLowerCase();
    return this.sources().filter((s) => !q || `${s.name} ${s.code}`.toLowerCase().includes(q));
  });
  protected readonly picked = computed(() =>
    this.sources().filter((s) => this.chosen().has(s.code)),
  );
  protected readonly allMarked = computed(
    () => this.list().length > 0 && this.list().every((s) => this.chosen().has(s.code)),
  );
  protected readonly summary = computed(() =>
    this.chosen().size
      ? `${this.chosen().size} seleccionadas`
      : (this.emptySummary() ?? '0 seleccionadas'),
  );

  protected category(source: PickableSource): string {
    return SOURCE_CATEGORY[source.category] ?? source.category;
  }

  protected close(event: Event): void {
    this.open.set(false);
    (event.currentTarget as HTMLElement)
      .closest('.picker')
      ?.querySelector<HTMLElement>('.picker-trigger')
      ?.focus();
  }

  protected toggle(code: string): void {
    const next = new Set(this.chosen());
    if (!next.delete(code)) {
      next.add(code);
    }
    this.chosen.set(next);
  }

  protected markAll(): void {
    const next = new Set(this.chosen());
    const unmark = this.allMarked();
    for (const s of this.list()) {
      if (unmark) {
        next.delete(s.code);
      } else {
        next.add(s.code);
      }
    }
    this.chosen.set(next);
  }
}
