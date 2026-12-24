import {
  Component,
  DestroyRef,
  OnInit,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { RadarApi, errorMessage } from '../../core/api/radar-api';
import { FechaPipe } from '../../core/format/radar-date';
import { ConfirmService } from '../../core/ui/confirm.service';
import { DirtyGuard } from '../../core/ui/dirty-guard';
import { countryName } from '../../entities/countries';
import { SOURCE_CATEGORY } from '../../entities/labels';
import type { SourceInfo } from '../../entities/radar.models';
import { SourceEndpoints } from './source-endpoints';
import { isInternational } from './sources-catalogue';

type Draft = Pick<SourceInfo, 'description' | 'cacheTtlHours' | 'timeoutSeconds'>;

const REQUIREMENT: Record<string, string> = { country: 'País', taxId: 'Documento' };

/**
 * Detalle de una fuente en el panel lateral: configuración, direcciones y, solo para quien administra,
 * guardar, habilitar o deshabilitar y eliminar. Avisa a la página de cada cambio para que actualice su tabla.
 */
@Component({
  selector: 'app-source-panel',
  imports: [FechaPipe, SourceEndpoints],
  templateUrl: './source-panel.html',
  styleUrls: ['../tenants/drawer.scss', './source-panel.scss'],
})
export class SourcePanel implements OnInit {
  readonly source = input.required<SourceInfo>();
  /** Editar, deshabilitar y eliminar exigen Sources.Manage; el operador solo lee. */
  readonly canManage = input(false);
  readonly changed = output<SourceInfo>();
  readonly removed = output<string>();

  private readonly api = inject(RadarApi);
  private readonly confirm = inject(ConfirmService);

  protected readonly draft = signal<Draft>({
    description: '',
    cacheTtlHours: 0,
    timeoutSeconds: 1,
  });
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly copied = signal(false);
  protected readonly dirty = computed(() => {
    const s = this.source();
    const d = this.draft();
    return (
      d.description !== s.description ||
      d.cacheTtlHours !== s.cacheTtlHours ||
      d.timeoutSeconds !== s.timeoutSeconds
    );
  });
  protected readonly active = computed(() => this.source().isActive !== false);
  protected readonly scope = computed(() =>
    isInternational(this.source()) ? 'Internacional' : countryName(this.source().country),
  );
  protected readonly category = computed(
    () => SOURCE_CATEGORY[this.source().category] ?? this.source().category,
  );
  protected readonly subjects = computed(() =>
    this.source()
      .subjectTypes.map((t) => (t === 'Company' ? 'Personas jurídicas' : 'Personas naturales'))
      .join(' y '),
  );
  protected readonly requirements = computed(
    () =>
      this.source()
        .requirements.map((r) => REQUIREMENT[r.field] ?? r.field)
        .join(', ') || '—',
  );

  constructor() {
    inject(DirtyGuard).register(() => this.dirty(), inject(DestroyRef));
  }

  ngOnInit(): void {
    const { description, cacheTtlHours, timeoutSeconds } = this.source();
    this.draft.set({ description, cacheTtlHours, timeoutSeconds });
  }

  protected patch(change: Partial<Draft>): void {
    this.draft.update((d) => ({ ...d, ...change }));
  }

  protected copy(): void {
    void navigator.clipboard?.writeText(this.source().code).then(() => {
      this.copied.set(true);
      setTimeout(() => this.copied.set(false), 1500);
    });
  }

  protected async save(event: Event): Promise<void> {
    event.preventDefault();
    if (!this.dirty() || this.busy()) {
      return;
    }
    const draft = this.draft();
    await this.run(async () => {
      const updated = await this.api.updateSource(this.source().code, draft);
      this.draft.update((d) => ({ ...d, description: updated.description }));
      this.changed.emit({
        ...this.source(),
        ...draft,
        description: updated.description,
        updatedAt: new Date().toISOString(),
      });
    });
  }

  protected async toggleActive(): Promise<void> {
    const source = this.source();
    const enable = !this.active();
    if (
      !enable &&
      !(await this.confirm.ask({
        title: `Deshabilitar ${source.name}`,
        message: `La fuente ${source.code} deja de consultarse para todos los clientes y se quita de sus selecciones. Puedes volver a habilitarla cuando quieras.`,
        confirmLabel: 'Deshabilitar fuente',
      }))
    ) {
      return;
    }
    await this.run(async () => {
      await this.api.updateSource(source.code, { isActive: enable });
      this.changed.emit({ ...this.source(), isActive: enable });
    });
  }

  protected async remove(): Promise<void> {
    const source = this.source();
    const confirmed = await this.confirm.ask({
      title: `Eliminar ${source.name}`,
      message: `Se elimina la fuente ${source.code} del catálogo. Esta acción no se puede deshacer.`,
      confirmLabel: 'Eliminar fuente',
    });
    if (confirmed) {
      await this.run(async () => {
        await this.api.deleteSource(source.code);
        this.removed.emit(source.code);
      });
    }
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await action();
    } catch (e) {
      this.error.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
