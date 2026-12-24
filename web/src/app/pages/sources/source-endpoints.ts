import {
  Component,
  ElementRef,
  Injector,
  OnInit,
  afterNextRender,
  inject,
  input,
  signal,
  viewChild,
} from '@angular/core';
import { RadarApi, type UiError, errorMessage, uiError } from '../../core/api/radar-api';
import '../../core/api/admin-error-messages';
import { FechaPipe } from '../../core/format/radar-date';
import { ConfirmService } from '../../core/ui/confirm.service';
import { ErrorBanner } from '../../core/ui/error-banner';
import { EmptyState } from '../../shared/ui/empty-state';
import { Pager } from '../../shared/ui/pager';
import type { SourceChange, SourceChangePage, SourceEndpoint } from '../../entities/radar.models';

const HISTORY_SIZE = 10;
const STALE =
  'Otra persona cambió esta fuente mientras la editabas. Recargamos las direcciones; revisa y repite el cambio.';

/** The query string may carry tokens: it never reaches a message the user can copy into a ticket or a log. */
function withoutQuery(message: string): string {
  return message.replace(/\?[^\s"')]*/g, '?…');
}

/** Direcciones que consulta una fuente: lista, historial y, solo para quien administra, editar y restaurar. */
@Component({
  selector: 'app-source-endpoints',
  imports: [FechaPipe, ErrorBanner, EmptyState, Pager],
  template: `
    @if (notice(); as text) {
      <div class="alert info" role="status">{{ text }}</div>
    }
    @if (error(); as failure) {
      <app-error-banner [error]="failure" [retryable]="true" (retry)="load()" />
    }
    @if (loading()) {
      <ui-empty-state [live]="true">Cargando direcciones…</ui-empty-state>
    } @else if (notFound()) {
      <ui-empty-state>La fuente no existe.</ui-empty-state>
    } @else {
      <h3>Direcciones</h3>
      @if (!endpoints().length) {
        <ui-empty-state>Esta fuente no tiene direcciones configurables.</ui-empty-state>
      } @else {
        <ul class="endpoints" aria-label="Direcciones de la fuente">
          @for (e of endpoints(); track e.key; let i = $index) {
            <li class="endpoint">
              <div class="endpoint-head">
                <code>{{ e.key }}</code>
                <span class="badge" [class.info]="e.isDefault">
                  {{
                    e.isDefault === undefined
                      ? 'Sin valor inicial'
                      : e.isDefault
                        ? 'Por defecto'
                        : 'Modificada'
                  }}
                </span>
                @if (canManage() && editingKey() !== e.key) {
                  <span class="endpoint-actions">
                    <button
                      type="button"
                      class="btn"
                      [attr.aria-label]="'Editar ' + e.key"
                      (click)="startEdit(e)"
                    >
                      Editar
                    </button>
                    <button
                      type="button"
                      class="btn"
                      [attr.aria-label]="'Restaurar ' + e.key"
                      [disabled]="e.isDefault !== false"
                      (click)="restore(e)"
                    >
                      Restaurar
                    </button>
                  </span>
                }
              </div>
              @if (editingKey() === e.key) {
                <form class="form" [attr.aria-label]="'Editar ' + e.key" (submit)="save($event)">
                  @if (editError(); as message) {
                    <div class="alert error" role="alert">{{ message }}</div>
                  }
                  <div class="field">
                    <label [for]="'endpoint-url-' + i">Dirección (URL)</label>
                    <input
                      #urlInput
                      [id]="'endpoint-url-' + i"
                      type="url"
                      name="url"
                      required
                      autocomplete="off"
                      spellcheck="false"
                      [attr.aria-describedby]="'endpoint-hint-' + i"
                      [value]="draft()"
                      (input)="draft.set($any($event.target).value)"
                    />
                    <span class="hint" [id]="'endpoint-hint-' + i">
                      http o https, sin usuario ni contraseña, en un dominio que la fuente ya usa o que la instalación
                      permite.
                    </span>
                  </div>
                  <div class="bar">
                    <button type="button" class="btn" (click)="cancelEdit()">Cancelar</button>
                    <button type="submit" class="btn primary" [disabled]="saving()">
                      {{ saving() ? 'Guardando…' : 'Guardar' }}
                    </button>
                  </div>
                </form>
              } @else {
                <p class="url">{{ e.url }}</p>
                @if (e.updatedAt) {
                  <p class="when">Último cambio {{ e.updatedAt | fecha }} · {{ e.updatedBy ?? '—' }}</p>
                }
              }
            </li>
          }
        </ul>
      }
      <h3>Historial</h3>
      <div class="table-card">
        <div class="scroll">
          <table aria-label="Historial de direcciones">
            <thead>
              <tr>
                <th scope="col">Fecha</th>
                <th scope="col">Quién</th>
                <th scope="col">Clave</th>
                <th scope="col">Antes</th>
                <th scope="col">Después</th>
              </tr>
            </thead>
            <tbody>
              @for (c of changes(); track c.id) {
                <tr>
                  <td>{{ c.changedAt | fecha }}</td>
                  <td>{{ c.changedBy ?? '—' }}</td>
                  <td>
                    <code>{{ c.key }}</code>
                  </td>
                  <td class="url-cell">{{ c.oldValue ?? '—' }}</td>
                  <td class="url-cell">{{ c.newValue ?? '—' }}</td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="5">
                    <ui-empty-state>Todavía no hay cambios.</ui-empty-state>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <ui-pager
          [label]="rangeText()"
          [page]="historyPage()"
          [pages]="historyPages()"
          [size]="10"
          [sizes]="[10]"
          (step)="goTo(historyPage() + $event)"
        />
      </div>
    }
  `,
  styles: `
    .endpoints {
      list-style: none;
      margin: 0;
      padding: 0;
      border: 1px solid var(--border);
      border-radius: var(--radius-md);
      background: var(--surface);
    }
    .endpoint {
      display: grid;
      gap: var(--space-2);
      padding: var(--space-3) var(--space-4);
    }
    .endpoint + .endpoint {
      border-top: 1px solid var(--border);
    }
    .endpoint-head {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--space-2);
      min-height: 40px;
    }
    .endpoint-actions {
      display: flex;
      gap: var(--space-2);
      margin-inline-start: auto;
    }
    .endpoint p {
      margin: 0;
    }
    // Las URLs son datos: monoespaciadas y con su propia línea para que se lean completas.
    .url {
      font-family: var(--mono);
      font-size: 0.8125rem;
      overflow-wrap: anywhere;
    }
    .when {
      color: var(--muted);
      font-size: 0.8125rem;
    }
    .endpoint .bar {
      margin-top: 0;
      padding-top: 0;
      border-top: 0;
    }
    .endpoint .form {
      gap: var(--space-3);
    }
    .url-cell {
      min-width: 140px;
      white-space: normal;
      overflow-wrap: anywhere;
    }
    h3 {
      margin: var(--space-3) 0 var(--space-2);
    }
  `,
})
export class SourceEndpoints implements OnInit {
  readonly code = input.required<string>();
  /** Editar y restaurar exigen Sources.Manage; el operador solo lee. */
  readonly canManage = input(false);

  private readonly api = inject(RadarApi);
  private readonly confirm = inject(ConfirmService);
  private readonly injector = inject(Injector);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly urlInput = viewChild<ElementRef<HTMLInputElement>>('urlInput');

  protected readonly endpoints = signal<SourceEndpoint[]>([]);
  protected readonly changes = signal<SourceChange[]>([]);
  protected readonly historyPage = signal(0);
  protected readonly historyPages = signal(1);
  protected readonly rangeText = signal('');
  protected readonly loading = signal(true);
  protected readonly notFound = signal(false);
  protected readonly error = signal<UiError | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly editingKey = signal<string | null>(null);
  protected readonly draft = signal('');
  protected readonly editError = signal<string | null>(null);
  protected readonly saving = signal(false);
  private version: string | undefined;

  ngOnInit(): void {
    void this.load();
  }

  protected async load(): Promise<void> {
    this.error.set(null);
    this.notFound.set(false);
    this.loading.set(!this.endpoints().length);
    try {
      const [list, history, version] = await Promise.all([
        this.api.sourceEndpoints(this.code()),
        this.api.sourceEndpointChanges(this.code(), this.historyPage(), HISTORY_SIZE),
        this.currentVersion(),
      ]);
      this.endpoints.set(list);
      this.version = version;
      this.showHistory(history);
    } catch (e) {
      const failure = uiError(e);
      if (failure.status === 404) {
        this.notFound.set(true);
      } else {
        this.error.set({ ...failure, message: withoutQuery(failure.message) });
      }
    } finally {
      this.loading.set(false);
    }
  }

  protected goTo(page: number): void {
    this.historyPage.set(Math.min(Math.max(page, 0), this.historyPages() - 1));
    void this.load();
  }

  protected startEdit(endpoint: SourceEndpoint): void {
    this.notice.set(null);
    this.editError.set(null);
    this.draft.set(endpoint.url);
    this.editingKey.set(endpoint.key);
    afterNextRender(() => this.urlInput()?.nativeElement.focus(), { injector: this.injector });
  }

  protected cancelEdit(): void {
    this.closeEdit();
  }

  /** Closes the form and gives focus back to the "Editar" button that opened it. */
  private closeEdit(): void {
    const key = this.editingKey();
    this.editingKey.set(null);
    if (!key) {
      return;
    }
    afterNextRender(
      () =>
        [...this.host.nativeElement.querySelectorAll<HTMLButtonElement>('button[aria-label]')]
          .find((b) => b.getAttribute('aria-label') === `Editar ${key}`)
          ?.focus(),
      { injector: this.injector },
    );
  }

  protected async save(event: Event): Promise<void> {
    event.preventDefault();
    const key = this.editingKey();
    if (!key) {
      return;
    }
    this.saving.set(true);
    this.editError.set(null);
    try {
      await this.api.changeSourceEndpoint(this.code(), key, this.draft().trim(), this.version);
      this.closeEdit();
      this.notice.set('Dirección actualizada.');
      await this.load();
    } catch (e) {
      if (!(await this.handleStale(e))) {
        this.editError.set(withoutQuery(errorMessage(e)));
      }
    } finally {
      this.saving.set(false);
    }
  }

  protected async restore(endpoint: SourceEndpoint): Promise<void> {
    const confirmed = await this.confirm.ask({
      title: `Restaurar ${endpoint.key}`,
      message: `La dirección ${endpoint.key} de la fuente ${this.code()} vuelve a su valor por defecto.`,
      confirmLabel: 'Restaurar dirección',
    });
    if (!confirmed) {
      return;
    }
    this.notice.set(null);
    try {
      await this.api.restoreSourceEndpoint(this.code(), endpoint.key, this.version);
      this.notice.set('Dirección restaurada.');
      await this.load();
    } catch (e) {
      if (!(await this.handleStale(e))) {
        this.error.set({ ...uiError(e), message: withoutQuery(errorMessage(e)) });
      }
    }
  }

  /** On 412 the source changed under the user: reload what is on screen and say so. */
  private async handleStale(e: unknown): Promise<boolean> {
    if (uiError(e).status !== 412) {
      return false;
    }
    this.editingKey.set(null);
    await this.load();
    this.notice.set(STALE);
    return true;
  }

  private async currentVersion(): Promise<string | undefined> {
    if (!this.canManage()) {
      return undefined;
    }
    const sources = await this.api.adminSources().catch(() => []);
    return sources.find((s) => s.code === this.code())?.version;
  }

  private showHistory(history: SourceChangePage): void {
    this.changes.set(history.content);
    this.historyPages.set(Math.max(1, history.page.totalPages));
    const from = history.page.totalElements ? history.page.number * history.page.size + 1 : 0;
    const to = history.page.number * history.page.size + history.content.length;
    this.rangeText.set(`${from}–${to} de ${history.page.totalElements} cambios`);
  }
}
