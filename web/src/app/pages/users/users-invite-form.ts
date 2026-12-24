import { ChangeDetectionStrategy, Component, DestroyRef, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { DirtyGuard } from '../../core/ui/dirty-guard';
import { Icon } from '../../shared/ui';

const ROLE_HELP: Record<string, string> = {
  Client: 'Cliente: solo ve los datos del cliente que le asignes.',
  Admin: 'Administrador: ve y gestiona todo, incluidos usuarios y fuentes.',
  Operator: 'Operador: busca y consulta en todos los clientes, sin administrar.',
};

/** Tarjeta «Invitar usuario»: correo, nombre, rol y, para el rol Cliente, el cliente al que pertenece (obligatorio). */
@Component({
  selector: 'app-users-invite-form',
  imports: [FormsModule, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <form class="invite table-card" aria-labelledby="invite-title" (ngSubmit)="invite()">
      <h2 id="invite-title" class="card-title">Invitar usuario</h2>
      <div class="grid">
        <div class="field">
          <label for="inv-email">Correo</label>
          <input id="inv-email" type="email" name="email" placeholder="correo@ey.com" required [(ngModel)]="email" />
        </div>
        <div class="field">
          <label for="inv-name">Nombre</label>
          <input id="inv-name" type="text" name="displayName" placeholder="Nombre" [(ngModel)]="displayName" />
        </div>
        <div class="field">
          <label for="inv-role">Rol</label>
          <select id="inv-role" name="role" [(ngModel)]="role">
            <option value="Client">Cliente</option>
            <option value="Admin">Administrador</option>
            <option value="Operator">Operador</option>
          </select>
        </div>
        @if (role === 'Client') {
          <div class="field">
            <label for="inv-tenant">Cliente al que pertenece</label>
            <select id="inv-tenant" name="tenant" required [(ngModel)]="tenantCode">
              <option value="">Elige un cliente</option>
              @for (t of tenants(); track t.code) {
                <option [value]="t.code">{{ t.name }}</option>
              }
            </select>
          </div>
        }
        <div class="submit">
          <button class="btn primary" type="submit" [disabled]="!canInvite() || saving()">
            <ui-icon name="add" /> Invitar
          </button>
        </div>
      </div>
      <p class="help" role="note">{{ help() }}</p>
    </form>
  `,
  styles: `
    :host {
      display: block;
      margin-bottom: var(--space-4);
    }
    .invite {
      display: grid;
      gap: var(--space-3);
      padding-bottom: var(--space-4);
    }
    .grid {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(220px, 1fr));
      align-items: end;
      gap: var(--space-3) var(--space-4);
      padding: 0 var(--space-4);
    }
    .field {
      display: grid;
      gap: var(--space-1);
      min-width: 0;
    }
    .field label {
      font-size: 0.8125rem;
      font-weight: 600;
    }
    .submit {
      display: flex;
    }
    .help {
      margin: 0;
      padding: 0 var(--space-4);
      color: var(--muted);
      font-size: 0.8125rem;
    }
  `,
})
export class UsersInviteForm {
  private readonly api = inject(RadarApi);

  /** Clientes (tenants) entre los que se puede elegir; solo los ve un administrador. */
  readonly tenants = input<{ code: string; name: string }[]>([]);
  /** Se invitó a alguien: la lista debe recargarse. */
  readonly invited = output<void>();
  /** La invitación falló. */
  readonly failed = output<UiError>();

  protected readonly saving = signal(false);
  protected email = '';
  protected displayName = '';
  protected role = 'Client';
  protected tenantCode = '';

  constructor() {
    inject(DirtyGuard).register(() => !!this.email.trim() || !!this.displayName.trim(), inject(DestroyRef));
  }

  protected help(): string {
    return ROLE_HELP[this.role] ?? '';
  }

  protected canInvite(): boolean {
    return !!this.email.trim() && (this.role !== 'Client' || !!this.tenantCode);
  }

  protected async invite(): Promise<void> {
    if (!this.canInvite()) {
      return;
    }
    this.saving.set(true);
    try {
      await this.api.inviteUser({
        email: this.email.trim(),
        displayName: this.displayName.trim(),
        role: this.role,
        ...(this.role === 'Client' ? { tenants: [this.tenantCode] } : {}),
      });
      this.email = '';
      this.displayName = '';
      this.invited.emit();
    } catch (error) {
      this.failed.emit(uiError(error));
    } finally {
      this.saving.set(false);
    }
  }
}
