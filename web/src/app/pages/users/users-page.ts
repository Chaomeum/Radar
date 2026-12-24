import { FechaPipe } from '../../core/format/radar-date';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { ConfirmService } from '../../core/ui/confirm.service';
import { ErrorBanner } from '../../core/ui/error-banner';
import {
  EmptyState,
  FilterBar,
  FilterDrawer,
  FilterField,
  PageHeader,
  Pager,
  PagingState,
  SearchBox,
  activeFilters,
} from '../../shared/ui';
import { AuthService } from '../../core/auth/auth.service';
import type { PortalUser } from '../../entities/auth.models';
import { UsersInviteForm } from './users-invite-form';

@Component({
  selector: 'app-users-page',
  imports: [
    FechaPipe,
    ErrorBanner,
    PageHeader,
    EmptyState,
    Pager,
    FilterBar,
    FilterDrawer,
    FilterField,
    UsersInviteForm,
    SearchBox,
  ],
  template: `
    <ui-page-header heading="Usuarios">
      <p>
        Solo entran a Radar las personas invitadas aquí, con su cuenta de EY. El administrador ve y gestiona todo; el cliente solo ve los datos de su cliente; el operador busca y consulta en todos los clientes.
      </p>
    </ui-page-header>
    @if (error(); as failure) {
      <app-error-banner [error]="failure" [retryable]="true" (retry)="retry()" />
    }

    <app-users-invite-form [tenants]="tenants()" (invited)="onInvited()" (failed)="error.set($event)" />

    <ui-filter-bar>
      <ui-search-box
        label="Buscar usuario"
        placeholder="Buscar usuario por correo o nombre"
        inputId="user-search"
        [value]="query()"
        (valueChange)="setQuery($event)"
      />
      <ui-filter-drawer [count]="activeCount()" (cleared)="clear()">
        <ui-filter-field label="Rol" controlId="user-role">
          <select id="user-role" [value]="roleFilter()" (change)="setRoleFilter($any($event.target).value)">
            <option value="">Todos los roles</option>
            <option value="Operator">Operador</option>
            <option value="Admin">Administrador</option>
            <option value="Client">Cliente</option>
          </select>
        </ui-filter-field>
        <ui-filter-field label="Acceso" controlId="user-access">
          <select id="user-access" [value]="accessFilter()" (change)="setAccessFilter($any($event.target).value)">
            <option value="">Todos</option>
            <option value="active">Activos</option>
            <option value="inactive">Desactivados</option>
          </select>
        </ui-filter-field>
      </ui-filter-drawer>
    </ui-filter-bar>
    @if (loading()) {
      <ui-empty-state [live]="true">Cargando usuarios…</ui-empty-state>
    } @else {
      <div class="table-card">
        <div class="scroll">
          <table aria-label="Usuarios">
            <thead>
              <tr>
                <th scope="col">Correo</th>
                <th scope="col">Nombre</th>
                <th scope="col">Rol</th>
                <th scope="col">Clientes</th>
                <th scope="col">Último ingreso</th>
                <th scope="col">Acceso</th>
              </tr>
            </thead>
            <tbody>
              @for (user of usersPage().rows; track user.id) {
                <tr>
                  <td>{{ user.email }}</td>
                  <td>{{ user.displayName }}</td>
                  <td>
                    <select
                      [attr.aria-label]="'Rol de ' + user.email"
                      [value]="user.role"
                      (change)="change(user, { role: $any($event.target).value })"
                    >
                      @if (user.role === 'Client') {
                        <option value="Client" selected>Cliente</option>
                      }
                      <option value="Admin" [selected]="user.role === 'Admin'">Administrador</option>
                      <option value="Operator" [selected]="user.role === 'Operator'">Operador</option>                    </select>
                  </td>
                  <td>
                    @if (user.role === 'Client' && tenants().length) {
                      <select
                        [attr.aria-label]="'Cliente de ' + user.email"
                        (change)="change(user, { tenants: [$any($event.target).value] })"
                      >
                        @for (t of tenants(); track t.code) {
                          <option [value]="t.code" [selected]="user.tenants?.includes(t.code)">{{ t.name }}</option>
                        }
                      </select>
                    } @else {
                      {{ tenantNames(user) }}
                    }
                  </td>
                  <td>{{ user.lastLoginAt ? (user.lastLoginAt | fecha) : 'Nunca' }}</td>
                  <td>
                    <button
                      type="button"
                      class="btn"
                      [disabled]="user.email === auth.me()?.email"
                      (click)="change(user, { isActive: !user.isActive })"
                    >
                      {{ user.isActive ? 'Desactivar' : 'Activar' }}
                    </button>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <ui-pager
          [label]="usersPage().label"
          [page]="usersPage().page"
          [pages]="usersPage().pages"
          [size]="usersPage().size"
          (sizeChange)="paging.setSize('users', $event)"
          (step)="paging.step('users', $event, usersPage())"
        />
      </div>
    }
  `,
})
export class UsersPage implements OnInit {
  private readonly api = inject(RadarApi);
  private readonly confirm = inject(ConfirmService);
  protected readonly auth = inject(AuthService);

  protected readonly users = signal<PortalUser[]>([]);
  protected readonly paging = new PagingState();
  protected readonly query = signal('');
  protected readonly roleFilter = signal('');
  protected readonly accessFilter = signal('');
  protected readonly activeCount = computed(() =>
    activeFilters([this.roleFilter(), this.accessFilter()]),
  );
  private readonly visible = computed(() => {
    const q = this.query().trim().toLowerCase();
    const role = this.roleFilter();
    const access = this.accessFilter();
    return this.users().filter(
      (u) =>
        (!q || `${u.email} ${u.displayName}`.toLowerCase().includes(q)) &&
        (!role || u.role === role) &&
        (!access || (access === 'active') === u.isActive),
    );
  });
  protected readonly usersPage = computed(() =>
    this.paging.view('users', this.visible(), 'usuarios'),
  );

  protected setQuery(value: string): void {
    this.query.set(value);
    this.paging.reset('users');
  }

  protected setRoleFilter(value: string): void {
    this.roleFilter.set(value);
    this.paging.reset('users');
  }

  protected setAccessFilter(value: string): void {
    this.accessFilter.set(value);
    this.paging.reset('users');
  }

  protected clear(): void {
    this.roleFilter.set('');
    this.accessFilter.set('');
    this.paging.reset('users');
  }
  protected readonly loading = signal(true);
  protected readonly error = signal<UiError | null>(null);

  protected readonly tenants = signal<{ code: string; name: string }[]>([]);

  protected tenantNames(user: PortalUser): string {
    const names = (user.tenants ?? []).map((code) => this.tenants().find((t) => t.code === code)?.name ?? code);
    return names.join(', ') || (user.role === 'Client' ? 'Sin cliente' : 'Todos');
  }

  ngOnInit(): void {
    void this.load();
  }

  protected onInvited(): void {
    this.error.set(null);
    void this.load();
  }
  protected async change(
    user: PortalUser,
    changes: { role?: string; isActive?: boolean; tenants?: string[] },
  ): Promise<void> {
    if (changes.isActive === false) {
      const confirmed = await this.confirm.ask({
        title: `Desactivar a ${user.displayName || user.email}`,
        message: `${user.email} no podrá entrar a Radar hasta que lo actives de nuevo.`,
        confirmLabel: 'Desactivar usuario',
      });
      if (!confirmed) {
        return;
      }
    }
    this.error.set(null);
    try {
      await this.api.updateUser(user.id, changes);
    } catch (error) {
      this.error.set(uiError(error));
    }
    await this.load();
  }

  protected retry(): void {
    this.error.set(null);
    void this.load();
  }

  private async load(): Promise<void> {
    try {
      this.users.set(await this.api.users());
      this.tenants.set(await this.api.adminTenants());
    } catch (error) {
      this.error.set(uiError(error));
    } finally {
      this.loading.set(false);
    }
  }
}
