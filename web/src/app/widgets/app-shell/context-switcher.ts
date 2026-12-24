import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { coverOf } from '../../core/tenant/seal';
import { TenantLogos } from '../../core/tenant/tenant-logos';
import {
  type ContextRef,
  type ProjectOption,
  type TenantOption,
  TenantService,
} from '../../core/tenant/tenant.service';
import { Seal } from '../../shared/ui/seal';
import { type ContextHit, highlight, searchContexts } from './context-search';

/** Dónde se abre el selector: bajo la tarjeta, a su derecha con la barra reducida o arriba en móvil. */
export interface SwitcherPlace {
  left: number;
  top: number;
  mobile: boolean;
}

type Column = 'apps' | 'clients';

const MARGIN = 12;
const WIDE = 680;
const NARROW = 360;
const MAX_HEIGHT = 560;

const clamp = (value: number, max: number) => Math.max(0, Math.min(value, max));

/**
 * Selector de contexto, cargado bajo demanda por `ContextCard`. Para EY: aplicaciones a la izquierda, sus clientes a
 * la derecha y una búsqueda que cruza todas; el cliente ve una lista plena de sus clientes. Todo se maneja desde el
 * campo de búsqueda (combobox con `aria-activedescendant`); `closed` indica si el foco vuelve a la tarjeta.
 */
@Component({
  selector: 'app-context-switcher',
  imports: [NgTemplateOutlet, RouterLink, Seal],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './context-switcher.html',
  styleUrl: './context-switcher.scss',
  host: { style: 'display: contents', '(keydown.escape)': 'onEscape($event)' },
})
export class ContextSwitcher {
  protected readonly tenant = inject(TenantService);
  private readonly logos = inject(TenantLogos);
  private readonly injector = inject(Injector);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  readonly origin = input.required<HTMLElement>();
  readonly panelId = input.required<string>();
  readonly place = input<SwitcherPlace>({ left: 0, top: 0, mobile: false });
  /** Personal de EY: columnas, códigos y recientes. */
  readonly ey = input(true);
  /** Puede agregar clientes: «+ Agregar» siempre a la vista, aunque la aplicación ya tenga clientes. */
  readonly admin = input(false);
  readonly closed = output<boolean>();
  readonly chosen = output<ContextRef>();

  protected readonly query = signal('');
  protected readonly preview = signal(this.tenant.project());
  protected readonly column = signal<Column>('clients');
  protected readonly clientIndex = signal(0);
  protected readonly hitIndex = signal(0);

  protected readonly columns = computed(() => this.ey() && !this.query().trim());
  protected readonly apps = computed(() => this.tenant.projects());
  protected readonly previewApp = computed(
    () => this.apps().find((p) => p.code === this.preview()) ?? null,
  );
  protected readonly appIndex = computed(() =>
    Math.max(
      0,
      this.apps().findIndex((p) => p.code === this.preview()),
    ),
  );
  protected readonly hits = computed(() =>
    this.columns() ? [] : searchContexts(this.apps(), this.query(), this.ey()),
  );
  protected readonly recents = computed(() =>
    this.ey()
      ? this.tenant.recents().flatMap(({ project, tenant }) => {
          const app = this.apps().find((p) => p.code === project);
          const client = app?.tenants.find((t) => t.code === tenant);
          return app && client ? [{ app, client }] : [];
        })
      : [],
  );

  protected readonly listbox = computed(() =>
    !this.columns()
      ? `${this.panelId()}-hits`
      : this.column() === 'apps'
        ? `${this.panelId()}-apps`
        : `${this.panelId()}-clients`,
  );
  protected readonly activeId = computed(() => {
    if (!this.columns()) {
      return this.hits().length ? this.optionId('h', this.hitIndex()) : null;
    }
    return this.column() === 'apps'
      ? this.optionId('a', this.appIndex())
      : this.previewApp()?.tenants.length
        ? this.optionId('c', this.clientIndex())
        : null;
  });

  protected readonly style = computed(() => {
    const { left, top, mobile } = this.place();
    const width = Math.min(this.ey() ? WIDE : NARROW, innerWidth - 2 * MARGIN);
    const x = mobile ? (innerWidth - width) / 2 : clamp(left, innerWidth - width - MARGIN);
    const y = mobile ? MARGIN : Math.max(MARGIN, top);
    return {
      left: `${Math.max(MARGIN, x)}px`,
      top: `${y}px`,
      width: `${width}px`,
      'max-height': `${Math.min(MAX_HEIGHT, innerHeight - y - MARGIN)}px`,
    };
  });

  protected readonly cover = (app: ProjectOption) => `var(--cover-${coverOf(app.code, app.color)})`;
  protected readonly logo = (client: TenantOption) =>
    this.logos.src(client.code, client.logoVersion);
  protected readonly mark = highlight;

  constructor() {
    const app = this.previewApp();
    const index = app?.tenants.findIndex((t) => t.code === this.tenant.current()) ?? -1;
    this.clientIndex.set(Math.max(0, index));
    this.column.set(app?.tenants.length ? 'clients' : 'apps');
    afterNextRender(() => {
      this.input()?.focus();
      this.scrollActive();
    });
  }

  protected optionId(kind: 'a' | 'c' | 'h', index: number): string {
    return `${this.panelId()}-${kind}${index}`;
  }

  protected isCurrent(app: ProjectOption, code: string): boolean {
    return app.code === this.tenant.project() && code === this.tenant.current();
  }

  protected onInput(value: string): void {
    this.query.set(value);
    this.hitIndex.set(0);
  }

  protected onKey(event: KeyboardEvent): void {
    if (event.key === 'Escape') {
      event.preventDefault();
      event.stopPropagation();
      if (this.query()) {
        this.onInput('');
      } else {
        this.closed.emit(true);
      }
      return;
    }
    const step = { ArrowDown: 1, ArrowUp: -1 }[event.key] ?? 0;
    if (!this.columns()) {
      if (step) {
        this.hitIndex.update((i) => clamp(i + step, this.hits().length - 1));
      } else if (event.key === 'Enter') {
        // Elegir cierra (y destruye) el panel: no queda nada que desplazar.
        event.preventDefault();
        this.pickHit(this.hits()[this.hitIndex()]);
        return;
      } else {
        return;
      }
      event.preventDefault();
      this.scrollActive();
      return;
    }
    const app = this.previewApp();
    const clients = app?.tenants ?? [];
    if (step && this.column() === 'apps') {
      this.previewAt(this.appIndex() + step);
    } else if (step) {
      this.clientIndex.update((i) => clamp(i + step, clients.length - 1));
    } else if (event.key === 'ArrowRight' || (event.key === 'Enter' && this.column() === 'apps')) {
      if (clients.length) {
        this.column.set('clients');
      }
    } else if (event.key === 'ArrowLeft') {
      this.column.set('apps');
    } else if (event.key === 'Enter' && app && clients.length) {
      event.preventDefault();
      this.choose(app.code, clients[this.clientIndex()].code);
      return;
    } else {
      return;
    }
    event.preventDefault();
    this.scrollActive();
  }

  /** Pasar el puntero por una aplicación ya muestra sus clientes. */
  protected hoverApp(index: number): void {
    if (index !== this.appIndex()) {
      this.previewAt(index);
      this.column.set('apps');
    }
  }

  protected openApp(index: number): void {
    this.previewAt(index);
    this.column.set(this.previewApp()?.tenants.length ? 'clients' : 'apps');
    this.input()?.focus();
  }

  protected pickHit(hit: ContextHit | undefined): void {
    if (!hit) {
      return;
    }
    if (hit.kind === 'client') {
      this.choose(hit.app.code, hit.client.code);
      return;
    }
    this.onInput('');
    this.openApp(this.apps().indexOf(hit.app));
    this.scrollActive();
  }

  protected choose(project: string, tenant: string): void {
    this.chosen.emit({ project, tenant });
  }

  /** Tab fuera del panel lo cierra; la tarjeta se encarga de su propio clic (alternar). */
  protected onFocusOut(event: FocusEvent): void {
    const next = event.relatedTarget as Node | null;
    if (next && !this.element()?.contains(next) && next !== this.origin()) {
      this.closed.emit(false);
    }
  }

  /** Escape cierra solo el selector, no el panel de navegación móvil que lo contiene. */
  protected onEscape(event: Event): void {
    event.stopPropagation();
    this.closed.emit(true);
  }

  private previewAt(index: number): void {
    const app = this.apps()[clamp(index, this.apps().length - 1)];
    if (!app) {
      return;
    }
    this.preview.set(app.code);
    const current = app.tenants.findIndex((t) => this.isCurrent(app, t.code));
    this.clientIndex.set(Math.max(0, current));
    if (!app.tenants.length) {
      this.column.set('apps');
    }
  }

  private scrollActive(): void {
    afterNextRender(
      () => {
        const root = this.element();
        const id = this.activeId();
        if (id) {
          root?.querySelector(`#${CSS.escape(id)}`)?.scrollIntoView({ block: 'nearest' });
        }
        // En móvil las aplicaciones son una fila de chips: la elegida también se ve.
        root?.querySelector('.previewed')?.scrollIntoView({ block: 'nearest', inline: 'nearest' });
      },
      { injector: this.injector },
    );
  }

  private element(): HTMLElement | null {
    return this.host.nativeElement.querySelector<HTMLElement>('.ctx');
  }

  private input(): HTMLInputElement | null {
    return this.host.nativeElement.querySelector<HTMLInputElement>('.ctx-search input');
  }
}
