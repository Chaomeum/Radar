import { Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { filter, map } from 'rxjs';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { ConfirmService } from '../../core/ui/confirm.service';
import { DirtyGuard } from '../../core/ui/dirty-guard';
import { ErrorBanner } from '../../core/ui/error-banner';
import { TenantService } from '../../core/tenant/tenant.service';
import { toProjects } from '../../core/tenant/to-projects';
import type {
  ApplicationAdmin,
  LinkedTenant,
  SourceAdmin,
  TenantAdmin,
} from '../../entities/radar.models';
import { sameSet, toggled } from './set-utils';
import { AddClientForm } from './add-client-form';
import { ClientLogo, type LogoChange } from './client-logo';
import { CountryNamePipe, Dialog, EmptyState, FilterBar, FilterDrawer, FilterField, Icon } from '../../shared/ui';
import { PageHeader, Pager, PagingState, SearchBox, SourcePicker, Toolbar } from '../../shared/ui';
import { SOURCE_CATEGORY } from '../../entities/labels';

const CODE_PATTERN = /^[a-z0-9]+(-[a-z0-9]+)*$/;

type Mode = 'view' | 'addClient';
@Component({
  selector: 'app-tenants-page',
  imports: [
    FormsModule,
    RouterLink,
    ErrorBanner,
    SourcePicker,
    AddClientForm,
    ClientLogo,
    CountryNamePipe,
    Dialog,
    EmptyState, FilterBar, Icon,
    PageHeader, Pager, SearchBox, Toolbar,
  ],
  templateUrl: './tenants-page.html',
  styleUrl: './tenants-page.scss',
})
export class TenantsPage implements OnInit {
  private readonly api = inject(RadarApi);
  private readonly confirm = inject(ConfirmService);
  private readonly tenantService = inject(TenantService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly dirtyGuard = inject(DirtyGuard);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly tenants = signal<TenantAdmin[]>([]);
  protected readonly applications = signal<ApplicationAdmin[]>([]);
  protected readonly sources = signal<SourceAdmin[]>([]);
  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly error = signal<UiError | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly mode = signal<Mode>('view');
  protected readonly copied = signal<string | null>(null);
  private readonly appCode = signal<string | null>(null);
  private readonly clientCode = signal<string | null>(null);
  protected readonly selectedApp = computed(() => this.applications().find((a) => a.code === this.appCode()) ?? null);
  protected readonly selectedClient = computed(() => this.selectedApp()?.tenants.find((t) => t.code === this.clientCode()) ?? null);
  protected readonly activeApplications = computed(() => this.applications().filter((a) => a.isActive));
  protected readonly availableTenants = computed(() => {
    const linked = new Set(this.selectedApp()?.tenants.map((t) => t.code));
    return this.tenants().filter((t) => t.isActive && !linked.has(t.code));
  });

  protected name = '';
  protected isActive = true;
  constructor() {
    this.dirtyGuard.register(
      () => (this.drawer() && (this.dirty() || this.dirtyProject())) || !!this.newName.trim(),
      this.destroyRef,
    );
  }
  protected readonly pickedList = computed(() =>
    this.sources().filter((s) => this.chosen().has(s.code)),
  );
  protected readonly chosen = signal<ReadonlySet<string>>(new Set());
  protected newName = '';
  protected newCode = '';
  protected existingCode = '';
  protected readonly toggle = toggled;
  protected readonly codeValid = () => CODE_PATTERN.test(this.newCode.trim());
  protected readonly canCreate = () => !!this.newName.trim() && this.codeValid();
  protected readonly canAddClient = () => !!this.appCode() && (!!this.existingCode || this.canCreate());

  // Métodos y no computed: name e isActive no son signals.
  protected readonly dirty = () => {
    const client = this.selectedClient();
    return (
      !!client &&
      (this.name.trim() !== client.name ||
        this.isActive !== client.isActive ||
        !sameSet(this.chosen(), client.sources))
    );
  };
  protected readonly dirtyProject = () => {
    const app = this.selectedApp();
    return !!app && (this.name.trim() !== app.name || this.isActive !== app.isActive);
  };
  ngOnInit(): void {
    const loaded = this.load();
    // `?agregar=<aplicación>` (desde el selector de contexto) abre el alta de cliente; también con la página ya abierta.
    this.route.queryParamMap
      .pipe(
        map((params) => params.get('agregar')),
        filter((code): code is string => !!code),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((code) => void this.addFromLink(code, loaded));
  }

  private async addFromLink(code: string, loaded: Promise<void>): Promise<void> {
    await loaded;
    await this.router.navigate([], {
      queryParams: { agregar: null },
      queryParamsHandling: 'merge',
      replaceUrl: true,
    });
    if (await this.dirtyGuard.confirmDiscard()) {
      this.startAddClient(this.activeApplications().find((a) => a.code === code));
    }
  }
  protected isProject(app: ApplicationAdmin): boolean {
    return this.mode() === 'view' && this.appCode() === app.code && !this.clientCode();
  }

  protected readonly query = signal('');
  protected readonly filterApp = signal('');
  protected readonly drawer = signal(false);
  protected readonly paging = new PagingState();
  protected readonly groupsPage = computed(() =>
    this.paging.view('clients', this.groups(), 'proyectos'),
  );
  protected readonly pickedPage = computed(() =>
    this.paging.view('picked', this.pickedList(), 'fuentes'),
  );

  /** Fuentes del cliente que siguen activas en el catálogo (las deshabilitadas no cuentan). */
  protected activeCount(client: LinkedTenant): number {
    const active = new Set(this.sources().map((s) => s.code));
    return client.sources.filter((code) => active.has(code)).length;
  }

  protected setQuery(value: string): void {
    this.query.set(value);
    this.paging.reset('clients');
  }

  protected setFilterApp(value: string): void {
    this.filterApp.set(value);
    this.paging.reset('clients');
  }

  /** Un grupo por proyecto (aplicación) con sus clientes; con búsqueda solo quedan los que tienen coincidencias. */
  protected readonly groups = computed(() => {
    const q = this.query().trim().toLowerCase();
    const only = this.filterApp();
    return this.applications()
      .filter((app) => !only || app.code === only)
      .map((app) => ({
        app,
        clients: app.tenants.filter((t) => !q || `${t.name} ${t.code}`.toLowerCase().includes(q)),
      }))
      .filter((group) => !q || group.clients.length > 0);
  });
  private readonly collapsed = signal<ReadonlySet<string>>(new Set());

  /** Con una búsqueda activa los grupos se muestran abiertos: no se esconde una coincidencia. */
  protected isOpen(code: string): boolean {
    return !!this.query().trim() || !this.collapsed().has(code);
  }

  protected toggleGroup(code: string): void {
    this.collapsed.update((current) => toggled(current, code));
  }

  protected openProject(app: ApplicationAdmin): void {
    this.selectProject(app);
    this.drawer.set(true);
  }

  protected openClient(app: ApplicationAdmin, client: LinkedTenant): void {
    this.selectClient(app, client);
    this.drawer.set(true);
  }

  protected closeDrawer(): void {
    this.drawer.set(false);
    this.mode.set('view');
    this.notice.set(null);
  }

  protected isClient(app: ApplicationAdmin, client: LinkedTenant): boolean {
    return (
      this.mode() === 'view' && this.appCode() === app.code && this.clientCode() === client.code
    );
  }

  protected selectProject(app: ApplicationAdmin): void {
    this.mode.set('view');
    this.appCode.set(app.code);
    this.clientCode.set(null);
    this.name = app.name;
    this.isActive = app.isActive;
    this.notice.set(null);
  }

  protected selectClient(app: ApplicationAdmin, client: LinkedTenant): void {
    this.mode.set('view');
    this.appCode.set(app.code);
    this.clientCode.set(client.code);
    this.name = client.name;
    this.isActive = client.isActive;
    this.chosen.set(new Set(client.sources));
    this.notice.set(null);
  }

  protected startAddClient(app?: ApplicationAdmin): void {
    this.resetForm();
    const apps = this.applications().filter((a) => a.isActive);
    const preset = app ?? apps.find((a) => a.code === this.filterApp()) ?? (apps.length === 1 ? apps[0] : null);
    this.appCode.set(preset?.code ?? null);
    this.clientCode.set(null);
    this.mode.set('addClient');
    this.drawer.set(true);
  }

  protected initial(name: string): string {
    return name.trim().charAt(0).toUpperCase() || '?';
  }

  protected copy(code: string): void {
    void navigator.clipboard?.writeText(code).then(() => {
      this.copied.set(code);
      setTimeout(() => this.copied.set(null), 1500);
    });
  }

  protected category(source: SourceAdmin): string {
    return SOURCE_CATEGORY[source.category] ?? source.category;
  }

  protected pickApplication(code: string): void {
    this.appCode.set(code || null);
    this.existingCode = '';
  }

  protected async addClient(): Promise<void> {
    const app = this.selectedApp();
    if (!app || !this.canAddClient()) {
      return;
    }
    await this.run(async () => {
      let code = this.existingCode;
      if (!code) {
        const created = await this.api.createTenant(this.newCode.trim(), this.newName.trim());
        code = created.code;
      }
      await this.api.linkApplicationTenants(app.code, [...app.tenants.map((t) => t.code), code]);
      this.resetForm();
      await this.load(app.code, code);
      this.notice.set('Cliente agregado. Elige sus fuentes y guarda.');
    });
  }

  protected async saveClient(client: LinkedTenant): Promise<void> {
    const app = this.selectedApp();
    if (!app || !this.dirty()) {
      return;
    }
    await this.run(async () => {
      const name = this.name.trim();
      if (name !== client.name || this.isActive !== client.isActive) {
        await this.api.updateTenant(client.code, { name, isActive: this.isActive });
      }
      if (!sameSet(this.chosen(), client.sources)) {
        await this.api.replaceApplicationTenantSources(app.code, client.code, [...this.chosen()]);
      }
      await this.load(app.code, client.code);
      this.drawer.set(false);
      this.notice.set('Cambios guardados.');
    });
  }

  protected async saveProject(app: ApplicationAdmin): Promise<void> {
    if (!this.dirtyProject()) {
      return;
    }
    await this.run(async () => {
      await this.api.updateApplication(app.code, {
        name: this.name.trim(),
        isActive: this.isActive,
      });
      await this.load(app.code);
      this.drawer.set(false);
      this.notice.set('Cambios guardados.');
    });
  }

  protected async removeClient(client: LinkedTenant): Promise<void> {
    const app = this.selectedApp();
    if (!app) {
      return;
    }
    const confirmed = await this.confirm.ask({
      title: `Quitar ${client.name} de ${app.name}`,
      message: `${app.name} dejará de consultar a ${client.name} y se pierde la selección de fuentes de ese cliente en este proyecto.`,
      confirmLabel: 'Quitar cliente',
    });
    if (!confirmed) {
      return;
    }
    await this.run(async () => {
      const remaining = app.tenants.filter((t) => t.code !== client.code).map((t) => t.code);
      await this.api.linkApplicationTenants(app.code, remaining);
      await this.load(app.code);
      this.drawer.set(false);
      this.notice.set(`${client.name} ya no se consulta desde ${app.name}.`);
    });
  }

  private resetForm(): void {
    this.newName = '';
    this.newCode = '';
    this.existingCode = '';
    this.mode.set('view');
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    this.notice.set(null);
    try {
      await action();
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected retry(): void {
    this.error.set(null);
    void this.load();
  }

  protected logoChanged({ code, logoVersion }: LogoChange): void {
    this.tenants.update((all) => all.map((t) => (t.code === code ? { ...t, logoVersion } : t)));
    this.tenantService.setProjects(toProjects(this.applications(), this.tenants()));
  }

  private async load(selectApp?: string, selectClient?: string): Promise<void> {
    try {
      const [tenants, applications, sources] = await Promise.all([
        this.api.adminTenants(),
        this.api.adminApplications(),
        this.api.adminSources(),
      ]);
      this.tenants.set(tenants);
      this.applications.set(applications);
      this.sources.set(sources.filter((s) => s.isActive));
      this.tenantService.setProjects(toProjects(applications, tenants));
      this.restoreSelection(applications, selectApp, selectClient);
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.loading.set(false);
    }
  }

  private restoreSelection(
    applications: ApplicationAdmin[],
    selectApp?: string,
    selectClient?: string,
  ): void {
    const app =
      applications.find((a) => a.code === (selectApp ?? this.appCode())) ?? applications[0];
    if (!app) {
      this.appCode.set(null);
      this.clientCode.set(null);
      return;
    }
    const wanted = selectApp ? selectClient : this.clientCode();
    const client = app.tenants.find((t) => t.code === wanted);
    if (client) {
      this.selectClient(app, client);
    } else {
      this.selectProject(app);
    }
  }
}
