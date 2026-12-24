import {
  ChangeDetectionStrategy,
  Component,
  OnInit,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import '../../core/api/admin-error-messages';
import { ConfirmService } from '../../core/ui/confirm.service';
import { ErrorBanner } from '../../core/ui/error-banner';
import type {
  ApiKeyIssued,
  ApiKeyRole,
  ApiKeyStatus,
  ApiKeyView,
} from '../../entities/radar.models';
import { Dialog } from '../../shared/ui/dialog';
import { EmptyState } from '../../shared/ui/empty-state';
import { Pager } from '../../shared/ui/pager';
import { PagingState } from '../../shared/ui/paging';
import { relativeTime } from './key-dates';

const MAX_ACTIVE = 2;
const DEFAULT_DAYS = 180;
const MAX_DAYS = 365;

const ROLES: readonly { role: ApiKeyRole; label: string }[] = [
  { role: 'Screenings.Create', label: 'Crear búsquedas' },
  { role: 'Screenings.Read', label: 'Consultar búsquedas' },
  { role: 'Sources.Select', label: 'Elegir fuentes' },
];

const SHORT_ROLES: Record<string, string> = {
  'Screenings.Create': 'Crear',
  'Screenings.Read': 'Consultar',
  'Sources.Select': 'Fuentes',
};

const STATUS_LABELS: Record<ApiKeyStatus, string> = {
  Active: 'Activa',
  Expired: 'Vencida',
  Revoked: 'Revocada',
};

/** Claves de API de una aplicación (ADR 0013): lista, emisión (el secreto se muestra una sola vez) y revocación. */
@Component({
  selector: 'app-application-api-keys',
  imports: [FormsModule, ErrorBanner, Dialog, EmptyState, Pager],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './application-api-keys.html',
  styleUrls: ['../tenants/drawer.scss', './application-api-keys.scss'],
})
export class ApplicationApiKeys implements OnInit {
  private readonly api = inject(RadarApi);
  private readonly confirm = inject(ConfirmService);

  readonly code = input.required<string>();
  readonly name = input.required<string>();
  readonly closed = output<void>();

  protected readonly roles = ROLES;
  protected readonly maxDays = MAX_DAYS;
  protected readonly maxActive = MAX_ACTIVE;
  protected readonly paging = new PagingState();
  protected readonly keys = signal<ApiKeyView[]>([]);
  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly error = signal<UiError | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly selected = signal<ReadonlySet<ApiKeyRole>>(new Set());
  protected readonly days = signal(DEFAULT_DAYS);
  protected readonly copied = signal(false);
  protected readonly formOpen = signal(false);
  /** Secreto recién emitido: vive solo mientras el diálogo está abierto. */
  protected readonly issued = signal<ApiKeyIssued | null>(null);

  protected readonly page = computed(() => this.paging.view('keys', this.keys(), 'claves'));
  protected readonly activeCount = computed(
    () => this.keys().filter((k) => k.status === 'Active').length,
  );
  protected readonly limitReached = computed(() => this.activeCount() >= MAX_ACTIVE);
  protected readonly daysValid = computed(
    () => Number.isInteger(this.days()) && this.days() >= 1 && this.days() <= MAX_DAYS,
  );
  protected readonly canIssue = computed(
    () => !this.limitReached() && this.selected().size > 0 && this.daysValid() && !this.busy(),
  );

  ngOnInit(): void {
    void this.load();
  }

  protected date(value: string, time = false): string {
    return new Date(value).toLocaleString(
      'es',
      time ? { dateStyle: 'short', timeStyle: 'short' } : { dateStyle: 'short' },
    );
  }

  protected relative(value: string): string {
    return relativeTime(value, new Date());
  }

  protected rolesLine(roles: readonly string[]): string {
    return roles.map((r) => SHORT_ROLES[r] ?? r).join(' · ');
  }

  protected rolesTitle(roles: readonly string[]): string {
    return roles.map((r) => this.roleLabel(r)).join(', ');
  }

  protected created(key: ApiKeyView): string {
    return `Creada el ${this.date(key.createdAt, true)} por ${key.createdBy}`;
  }

  protected statusLabel(status: ApiKeyStatus): string {
    return STATUS_LABELS[status];
  }

  protected roleLabel(role: string): string {
    return ROLES.find((r) => r.role === role)?.label ?? role;
  }

  protected toggleRole(role: ApiKeyRole, checked: boolean): void {
    this.selected.update((current) => {
      const next = new Set(current);
      if (checked) {
        next.add(role);
      } else {
        next.delete(role);
      }
      return next;
    });
  }

  protected setDays(value: string): void {
    this.days.set(value.trim() === '' ? Number.NaN : Number(value));
  }

  protected async issue(): Promise<void> {
    if (!this.canIssue()) {
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    this.notice.set(null);
    try {
      const roles = ROLES.map((r) => r.role).filter((r) => this.selected().has(r));
      this.issued.set(await this.api.issueApiKey(this.code(), roles, this.days()));
      this.selected.set(new Set());
      this.days.set(DEFAULT_DAYS);
      this.formOpen.set(false);
      await this.load();
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected closeIssued(): void {
    this.issued.set(null);
    this.copied.set(false);
  }

  protected async copyIssued(): Promise<void> {
    const key = this.issued()?.key;
    if (!key) {
      return;
    }
    try {
      await navigator.clipboard.writeText(key);
      this.copied.set(true);
    } catch {
      this.copied.set(false);
    }
  }

  protected async revoke(key: ApiKeyView): Promise<void> {
    const confirmed = await this.confirm.ask({
      title: 'Revocar clave',
      message: `La clave ${key.keyId} de «${this.name()}» dejará de funcionar de inmediato y no se puede reactivar.`,
      confirmLabel: 'Revocar',
    });
    if (!confirmed) {
      return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.api.revokeApiKey(this.code(), key.id);
      this.notice.set(`Clave ${key.keyId} revocada.`);
      await this.load();
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected async load(): Promise<void> {
    try {
      const keys = await this.api.apiKeys(this.code());
      this.keys.set([...keys].sort((a, b) => b.createdAt.localeCompare(a.createdAt)));
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.loading.set(false);
    }
  }
}
