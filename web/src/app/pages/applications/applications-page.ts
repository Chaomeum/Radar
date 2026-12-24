import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import '../../core/api/admin-error-messages';
import { COVERS, coverOf } from '../../core/tenant/seal';
import { TenantService } from '../../core/tenant/tenant.service';
import { ErrorBanner } from '../../core/ui/error-banner';
import type { ApplicationAdmin, ApplicationColor } from '../../entities/radar.models';
import { Dialog, EmptyState, Icon, PageHeader, Pager, PagingState, SearchBox, Switch, Toolbar } from '../../shared/ui';
import { RowAction, RowActions } from '../../shared/ui';
import { ApplicationApiKeys } from './application-api-keys';

const CODE_PATTERN = /^[a-z0-9]+(-[a-z0-9]+)*$/;

const COLOR_NAMES: Record<ApplicationColor, string> = {
  navy: 'Azul marino',
  burgundy: 'Burdeos',
  forest: 'Verde bosque',
  plum: 'Ciruela',
  teal: 'Petróleo',
  umber: 'Tierra',
};

/** Maestro de aplicaciones que pueden conectarse a Radar: alta, edición y activación (solo administradores). */
@Component({
  selector: 'app-applications-page',
  imports: [FormsModule, ErrorBanner, Dialog, EmptyState, Icon, PageHeader, Pager, SearchBox, Switch, Toolbar, RowAction, RowActions, ApplicationApiKeys],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './applications-page.html',
  styleUrls: ['../tenants/drawer.scss', './applications-page.scss'],
})
export class ApplicationsPage implements OnInit {
  private readonly api = inject(RadarApi);
  private readonly tenant = inject(TenantService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly items = signal<ApplicationAdmin[]>([]);
  protected readonly loading = signal(true);
  protected readonly saving = signal(false);
  protected readonly error = signal<UiError | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly query = signal('');
  protected readonly toggling = signal<ReadonlySet<string>>(new Set());
  protected readonly optimistic = signal<Record<string, boolean>>({});
  protected readonly editing = signal<ApplicationAdmin | 'new' | null>(null);
  protected readonly keysFor = signal<ApplicationAdmin | null>(null);
  protected readonly paging = new PagingState();

  protected code = '';
  protected name = '';
  protected description = '';
  /** Clave de la paleta; vacío: «Automático», el color sale del código. */
  protected color: ApplicationColor | '' = '';
  protected readonly colors = COVERS.map((key) => ({ key, label: COLOR_NAMES[key] }));
  protected readonly cover = (code: string, color?: string | null) =>
    `var(--cover-${coverOf(code, color)})`;

  protected readonly rows = computed(() => {
    const q = this.query().trim().toLowerCase();
    return this.items().filter((a) => !q || `${a.code} ${a.name} ${a.description ?? ''}`.toLowerCase().includes(q));
  });
  protected readonly page = computed(() => this.paging.view('apps', this.rows(), 'aplicaciones'));
  protected readonly isNew = computed(() => this.editing() === 'new');

  ngOnInit(): void {
    void this.load().then(() => this.openKeysFromLink());
  }

  /** `?claves=<aplicación>` (desde Clientes y fuentes) abre de una vez el panel de claves de esa aplicación. */
  private openKeysFromLink(): void {
    const code = this.route.snapshot.queryParamMap.get('claves');
    if (!code) {
      return;
    }
    this.keysFor.set(this.items().find((a) => a.code === code) ?? null);
    void this.router.navigate([], {
      queryParams: { claves: null },
      queryParamsHandling: 'merge',
      replaceUrl: true,
    });
  }

  protected isActive(app: ApplicationAdmin): boolean {
    return this.optimistic()[app.code] ?? app.isActive;
  }

  protected canSave(): boolean {
    const nameOk = !!this.name.trim();
    return this.isNew() ? nameOk && CODE_PATTERN.test(this.code.trim()) : nameOk;
  }

  protected setQuery(value: string): void {
    this.query.set(value);
    this.paging.reset('apps');
  }

  protected startNew(): void {
    this.code = '';
    this.name = '';
    this.description = '';
    this.color = '';
    this.editing.set('new');
  }

  protected startEdit(app: ApplicationAdmin): void {
    this.code = app.code;
    this.name = app.name;
    this.description = app.description ?? '';
    this.color = app.color ?? '';
    this.editing.set(app);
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
    this.error.set(null);
    try {
      const name = this.name.trim();
      const description = this.description.trim();
      const color = this.color || null;
      if (target === 'new') {
        await this.api.createApplication(this.code.trim(), name, description || undefined, color);
        this.notice.set(`Aplicación «${name}» creada.`);
      } else {
        await this.api.updateApplication(target.code, { name, description, color });
        this.notice.set(`Aplicación «${name}» actualizada.`);
      }
      this.editing.set(null);
      await this.load();
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.saving.set(false);
    }
  }

  /** Aplica el cambio de inmediato; si falla, vuelve al valor anterior y muestra el error. */
  protected async toggle(app: ApplicationAdmin, isActive: boolean): Promise<void> {
    if (isActive === this.isActive(app) || this.toggling().has(app.code)) {
      return;
    }
    this.optimistic.update((o) => ({ ...o, [app.code]: isActive }));
    this.toggling.update((ids) => new Set(ids).add(app.code));
    this.error.set(null);
    try {
      await this.api.updateApplication(app.code, { isActive });
      this.notice.set(`Aplicación «${app.name}» ${isActive ? 'activada' : 'desactivada'}.`);
      await this.load();
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.optimistic.update(({ [app.code]: _, ...rest }) => rest);
      this.toggling.update((ids) => {
        const next = new Set(ids);
        next.delete(app.code);
        return next;
      });
    }
  }

  protected async load(): Promise<void> {
    try {
      const items = await this.api.adminApplications();
      this.items.set(items);
      // El selector de contexto toma el color de aquí sin esperar a recargar el portal.
      this.tenant.setProjects(
        this.tenant
          .projects()
          .map((p) => ({ ...p, color: items.find((a) => a.code === p.code)?.color ?? null })),
      );
      this.error.set(null);
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.loading.set(false);
    }
  }
}
