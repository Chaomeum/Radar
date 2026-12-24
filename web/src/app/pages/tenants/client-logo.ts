import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { ERROR_MESSAGES, RadarApi, uiError } from '../../core/api/radar-api';
import '../../core/api/admin-error-messages';
import { coverOf } from '../../core/tenant/seal';
import { TenantLogos } from '../../core/tenant/tenant-logos';
import { ConfirmService } from '../../core/ui/confirm.service';
import type { ApplicationAdmin, TenantAdmin } from '../../entities/radar.models';
import { Seal } from '../../shared/ui/seal';

const MAX_BYTES = 256 * 1024;
const TYPES = ['image/png', 'image/jpeg', 'image/webp'];

/** Cambio de logo de un cliente: la versión nueva, o `null` si se quitó. */
export interface LogoChange {
  code: string;
  logoVersion: string | null;
}

/**
 * Logo de un cliente en el panel de Clientes: vista previa sobre la tapa de la aplicación elegida, subir, cambiar o
 * quitar. El logo es del cliente, así que se ve igual en todas sus aplicaciones; sin logo se ve su sello.
 */
@Component({
  selector: 'app-client-logo',
  imports: [Seal],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <fieldset>
      <legend>Logo</legend>
      <div class="row">
        <span class="badge" [style.--cover]="cover()">
          <ui-seal [code]="code()" [lines]="2" [logo]="src()" />
        </span>
        <div class="copy">
          <p class="hint" [id]="hintId">
            PNG, JPEG o WebP de hasta 256 KB, mejor cuadrado. Se ve en el selector de contexto de
            todas las aplicaciones del cliente; sin logo se ve su sello.
          </p>
          <div class="actions">
            <label class="btn" [class.busy]="busy()">
              <input
                type="file"
                class="sr"
                [accept]="types"
                [disabled]="busy()"
                [attr.aria-describedby]="hintId"
                (change)="upload($event)"
              />
              {{ version() ? 'Cambiar logo' : 'Subir logo' }}
            </label>
            @if (version()) {
              <button type="button" class="btn" [disabled]="busy()" (click)="remove()">
                Quitar
              </button>
            }
          </div>
          @if (error(); as message) {
            <p class="error" role="alert">{{ message }}</p>
          }
        </div>
      </div>
    </fieldset>
  `,
  styles: `
    fieldset {
      margin: 0;
      padding: 0;
      border: 0;
    }
    legend {
      margin-bottom: var(--space-3);
      padding: 0;
      font-weight: 600;
    }
    .row {
      display: flex;
      align-items: flex-start;
      gap: var(--space-4);
    }
    .badge {
      display: block;
      flex: none;
      width: 64px;
      height: 64px;
      padding: 5px;
      border-radius: 50%;
      background: var(--cover);
      color: var(--on-cover);
    }
    .badge ui-seal {
      width: 100%;
      height: 100%;
    }
    .copy {
      display: grid;
      gap: var(--space-2);
      min-width: 0;
    }
    .hint {
      margin: 0;
      color: var(--muted);
      font-size: 0.8125rem;
    }
    .actions {
      display: flex;
      flex-wrap: wrap;
      gap: var(--space-2);
    }
    .btn:has(input:focus-visible) {
      outline: 2px solid var(--focus-ink);
      outline-offset: 2px;
      box-shadow: var(--focus-ring);
    }
    .btn.busy {
      opacity: 0.55;
      cursor: progress;
    }
    .sr {
      position: absolute;
      width: 1px;
      height: 1px;
      overflow: hidden;
      clip: rect(0 0 0 0);
    }
    .error {
      margin: 0;
      color: var(--danger);
      font-size: 0.8125rem;
    }
  `,
})
export class ClientLogo {
  private readonly api = inject(RadarApi);
  private readonly logos = inject(TenantLogos);
  private readonly confirm = inject(ConfirmService);

  readonly code = input.required<string>();
  readonly name = input('');
  readonly app = input<ApplicationAdmin | null>(null);
  /** Lista de clientes de la administración: de ahí sale la versión del logo. */
  readonly tenants = input<readonly TenantAdmin[]>([]);
  readonly changed = output<LogoChange>();

  protected readonly types = TYPES.join(',');
  protected readonly hintId = `client-logo-${Math.random().toString(36).slice(2)}`;
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly version = computed(
    () => this.tenants().find((t) => t.code === this.code())?.logoVersion ?? null,
  );
  protected readonly src = computed(() => this.logos.src(this.code(), this.version()));
  protected readonly cover = computed(() => {
    const app = this.app();
    return `var(--cover-${coverOf(app?.code ?? '', app?.color)})`;
  });

  protected async upload(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file || this.busy()) {
      return;
    }
    // La API valida igual; aquí se evita subir lo que de seguro rechazará.
    if (!TYPES.includes(file.type)) {
      this.error.set(ERROR_MESSAGES['TENANT_LOGO_UNSUPPORTED']);
      return;
    }
    if (file.size > MAX_BYTES) {
      this.error.set(ERROR_MESSAGES['TENANT_LOGO_TOO_LARGE']);
      return;
    }
    await this.run(async () => {
      const saved = await this.api.uploadTenantLogo(this.code(), file, file.name);
      this.changed.emit({ code: this.code(), logoVersion: saved.logoVersion ?? null });
    });
  }

  protected async remove(): Promise<void> {
    const ok = await this.confirm.ask({
      title: 'Quitar logo',
      message: `${this.name() || this.code()} volverá a verse con su sello en todas sus aplicaciones.`,
      confirmLabel: 'Quitar logo',
    });
    if (ok) {
      await this.run(async () => {
        await this.api.deleteTenantLogo(this.code());
        this.changed.emit({ code: this.code(), logoVersion: null });
      });
    }
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await action();
    } catch (e) {
      this.error.set(uiError(e).message);
    } finally {
      this.busy.set(false);
    }
  }
}
