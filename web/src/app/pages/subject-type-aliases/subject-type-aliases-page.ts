import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { type UiError, plainError, uiError } from '../../core/api/radar-api';
import '../../core/api/admin-error-messages';
import { SubjectTypeAliasesApi } from '../../core/api/subject-type-aliases-api';
import { ConfirmService } from '../../core/ui/confirm.service';
import { ErrorBanner } from '../../core/ui/error-banner';
import type { SubjectType, SubjectTypeAlias } from '../../entities/radar.models';
import {
  Dialog,
  EmptyState,
  Icon,
  PageHeader,
  Pager,
  PagingState,
  RowAction,
  RowActions,
  Toolbar,
} from '../../shared/ui';

const MAX_ALIAS_LENGTH = 100;
const RESERVED_KEYS = ['company', 'person'];

export const TYPE_LABELS: Readonly<Record<SubjectType, string>> = {
  Person: 'Persona natural',
  Company: 'Empresa',
};

/** Misma clave que calcula la API: sin tildes, en minúsculas y solo letras y números. */
export function normalizeAlias(value: string): string {
  return value
    .normalize('NFD')
    .replace(/\p{M}/gu, '')
    .toLowerCase()
    .replace(/[^\p{L}\p{N}]/gu, '');
}

/** Alias con los que las aplicaciones integradas nombran el tipo de sujeto; Radar los traduce al recibir la solicitud (solo administradores). */
@Component({
  selector: 'app-subject-type-aliases-page',
  imports: [
    FormsModule,
    ErrorBanner,
    Dialog,
    EmptyState,
    Icon,
    PageHeader,
    Pager,
    Toolbar,
    RowAction,
    RowActions,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './subject-type-aliases-page.html',
  styleUrls: ['../tenants/drawer.scss', './subject-type-aliases-page.scss'],
})
export class SubjectTypeAliasesPage implements OnInit {
  private readonly api = inject(SubjectTypeAliasesApi);
  private readonly confirm = inject(ConfirmService);

  protected readonly items = signal<SubjectTypeAlias[]>([]);
  protected readonly loading = signal(true);
  protected readonly saving = signal(false);
  protected readonly error = signal<UiError | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly filter = signal<SubjectType | ''>('');
  protected readonly editing = signal<SubjectTypeAlias | 'new' | null>(null);
  protected readonly formError = signal<string | null>(null);
  protected readonly alias = signal('');
  protected type: SubjectType | '' = '';
  protected readonly paging = new PagingState();
  protected readonly typeLabels = TYPE_LABELS;
  protected readonly types: readonly SubjectType[] = ['Person', 'Company'];
  protected readonly maxLength = MAX_ALIAS_LENGTH;

  protected readonly rows = computed(() => {
    const type = this.filter();
    return this.items()
      .filter((a) => !type || a.type === type)
      .sort((a, b) => a.alias.localeCompare(b.alias, 'es'));
  });
  protected readonly page = computed(() => this.paging.view('aliases', this.rows(), 'alias'));
  protected readonly isNew = computed(() => this.editing() === 'new');
  protected readonly key = computed(() => normalizeAlias(this.alias()));
  protected readonly keyProblem = computed(() => {
    const typed = this.alias().trim();
    if (!typed) {
      return null;
    }
    if (typed.length > MAX_ALIAS_LENGTH) {
      return `Usa hasta ${MAX_ALIAS_LENGTH} caracteres.`;
    }
    const key = this.key();
    if (!key) {
      return 'Escribe al menos una letra o un número.';
    }
    if (RESERVED_KEYS.includes(key)) {
      return 'Radar ya acepta «Company» y «Person»; elige otro valor.';
    }
    return null;
  });

  ngOnInit(): void {
    void this.load();
  }

  protected formatDate(value: string): string {
    return new Date(value).toLocaleString('es', { dateStyle: 'short', timeStyle: 'short' });
  }

  protected canSave(): boolean {
    return !!this.alias().trim() && !!this.type && !this.keyProblem();
  }

  protected setFilter(value: string): void {
    this.filter.set(value as SubjectType | '');
    this.paging.reset('aliases');
  }

  protected startNew(): void {
    this.alias.set('');
    this.type = '';
    this.formError.set(null);
    this.editing.set('new');
  }

  protected startEdit(item: SubjectTypeAlias): void {
    this.alias.set(item.alias);
    this.type = item.type;
    this.formError.set(null);
    this.editing.set(item);
  }

  protected close(): void {
    this.editing.set(null);
  }

  protected async save(): Promise<void> {
    const target = this.editing();
    if (!target || !this.canSave() || this.saving()) {
      return;
    }
    this.saving.set(true);
    this.formError.set(null);
    const input = { alias: this.alias().trim(), type: this.type as SubjectType };
    try {
      if (target === 'new') {
        await this.api.create(input);
        this.notice.set(`Alias «${input.alias}» agregado.`);
      } else {
        await this.api.update(target.id, input);
        this.notice.set(`Alias «${input.alias}» actualizado.`);
      }
      this.editing.set(null);
      await this.load();
    } catch (e) {
      this.formError.set(this.saveMessage(e));
    } finally {
      this.saving.set(false);
    }
  }

  protected async remove(item: SubjectTypeAlias): Promise<void> {
    const confirmed = await this.confirm.ask({
      title: 'Eliminar alias',
      message: `Radar dejará de traducir «${item.alias}» y las solicitudes que lo envíen responderán 400. Las búsquedas ya creadas no cambian.`,
      confirmLabel: 'Eliminar',
    });
    if (!confirmed) {
      return;
    }
    this.error.set(null);
    try {
      await this.api.remove(item.id);
      this.notice.set(`Alias «${item.alias}» eliminado.`);
      await this.load();
    } catch (e) {
      this.error.set(uiError(e));
    }
  }

  protected async load(): Promise<void> {
    try {
      this.items.set(await this.api.list());
      this.error.set(null);
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.loading.set(false);
    }
  }

  /** Mensaje del formulario por `code`; el 409 nombra el alias que ya cubre ese valor. */
  private saveMessage(e: unknown): string {
    const body = e instanceof HttpErrorResponse ? (e.error as { code?: string } | null) : null;
    if (body?.code === 'SUBJECT_TYPE_ALIAS_EXISTS') {
      const key = this.key();
      const existing = this.items().find((a) => a.normalizedAlias === key);
      return existing
        ? `Ya existe el alias «${existing.alias}», que se interpreta como ${TYPE_LABELS[existing.type]}. Radar ignora mayúsculas, tildes, espacios y símbolos.`
        : 'Ya existe un alias equivalente. Radar ignora mayúsculas, tildes, espacios y símbolos.';
    }
    if (body?.code === 'SUBJECT_TYPE_ALIAS_INVALID') {
      return 'El alias no es válido: usa hasta 100 caracteres con letras o números, elige un tipo y no uses «Company» ni «Person».';
    }
    if (body?.code === 'SUBJECT_TYPE_ALIAS_NOT_FOUND') {
      return 'El alias ya no existe; cierra el panel y actualiza la lista.';
    }
    return (e instanceof HttpErrorResponse ? uiError(e) : plainError(String(e))).message;
  }
}
