import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { FechaPipe } from '../../core/format/radar-date';
import { TenantService } from '../../core/tenant/tenant.service';
import { ErrorBanner } from '../../core/ui/error-banner';
import { EMAIL_STATUS } from '../../entities/labels';
import type { EmailDelivery, EmailDeliveryPage } from '../../entities/radar.models';
import {
  EmptyState,
  FilterBar,
  FilterDrawer,
  FilterField,
  LatestRequest,
  Pager,
  activeFilters,
  rangeLabel,
} from '../../shared/ui';

/** Correos de resumen del monitoreo enviados al equipo del cliente: cuándo, a quién, con qué asunto y adjunto. */
@Component({
  selector: 'app-deliveries-table',
  imports: [FechaPipe, ErrorBanner, EmptyState, Pager, FilterBar, FilterDrawer, FilterField],
  template: `
    <section class="section" aria-labelledby="deliveries-heading">
      <h2 id="deliveries-heading" class="section-title">Correos enviados</h2>
      <p class="lead">
        Resúmenes de monitoreo que Radar envió por correo a tu equipo, con su adjunto.
      </p>
      <ui-filter-bar>
        <ui-filter-drawer [count]="activeCount()" (cleared)="clear()">
          <ui-filter-field label="Desde" controlId="d-from">
            <input
              id="d-from"
              type="date"
              [value]="from()"
              (change)="setFrom($any($event.target).value)"
            />
          </ui-filter-field>
          <ui-filter-field label="Hasta" controlId="d-to">
            <input
              id="d-to"
              type="date"
              [value]="to()"
              (change)="setTo($any($event.target).value)"
            />
          </ui-filter-field>
        </ui-filter-drawer>
      </ui-filter-bar>
      @if (error(); as failure) {
        <app-error-banner [error]="failure" [retryable]="true" (retry)="load(0)" />
      }
      <div class="table-card">
        @if (loading()) {
          <ui-empty-state [live]="true">Cargando…</ui-empty-state>
        } @else if (!data()?.content?.length) {
          <ui-empty-state>No se enviaron correos en el período.</ui-empty-state>
        } @else {
          <div class="scroll">
            <table aria-label="Correos enviados">
              <thead>
                <tr>
                  <th scope="col">Enviado</th>
                  <th scope="col">Destinatario</th>
                  <th scope="col">Estado</th>
                  <th scope="col">Asunto</th>
                  <th scope="col">Adjunto</th>
                </tr>
              </thead>
              <tbody>
                @for (d of data()!.content; track d.id) {
                  <tr>
                    <td>{{ d.sentAt ?? d.createdAt | fecha: 'datetime' }}</td>
                    <td>{{ d.recipient }}</td>
                    <td>
                      <span class="badge" [class]="tone(d)">{{ label(d) }}</span>
                    </td>
                    <td>{{ d.subject }}</td>
                    <td>{{ d.attachmentName ?? '—' }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          <ui-pager
            [label]="range()"
            [page]="data()!.page.number"
            [pages]="data()!.page.totalPages"
            [size]="size()"
            (sizeChange)="onSize($event)"
            (step)="go($event)"
          />
        }
      </div>
    </section>
  `,
  styles: `
    .section {
      margin-top: var(--space-5);
    }
    .section-title {
      margin-bottom: var(--space-1);
    }
    .lead {
      margin: 0 0 var(--space-3);
      color: var(--muted);
    }
  `,
})
export class DeliveriesTable {
  private readonly api = inject(RadarApi);
  private readonly tenant = inject(TenantService);
  protected readonly data = signal<EmailDeliveryPage | null>(null);
  protected readonly size = signal(10);
  protected readonly from = signal('');
  protected readonly to = signal('');
  protected readonly activeCount = computed(() => activeFilters([this.from(), this.to()]));
  private readonly latest = new LatestRequest();
  protected readonly loading = signal(true);
  protected readonly error = signal<UiError | null>(null);

  constructor() {
    effect(() => {
      this.tenant.current();
      untracked(() => void this.load(0));
    });
  }

  protected label(d: EmailDelivery): string {
    return EMAIL_STATUS[d.status].label;
  }

  protected tone(d: EmailDelivery): string {
    return EMAIL_STATUS[d.status].tone;
  }

  protected range(): string {
    const page = this.data()?.page;
    return rangeLabel(
      page ? page.number * page.size : 0,
      page?.size ?? 0,
      page?.totalElements ?? 0,
      'envíos',
    );
  }

  protected setFrom(value: string): void {
    this.from.set(value);
    void this.load(0);
  }

  protected setTo(value: string): void {
    this.to.set(value);
    void this.load(0);
  }

  protected clear(): void {
    this.from.set('');
    this.to.set('');
    void this.load(0);
  }

  protected onSize(size: number): void {
    this.size.set(size);
    void this.load(0);
  }

  protected go(delta: -1 | 1): void {
    void this.load((this.data()?.page.number ?? 0) + delta);
  }

  protected async load(page: number): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    try {
      const result = await this.latest.run((signal) =>
        this.api.emailDeliveries(page, this.size(), this.from() || null, this.to() || null, signal),
      );
      if (result) {
        this.data.set(result);
        this.loading.set(false);
      }
    } catch (e) {
      this.error.set(uiError(e));
      this.loading.set(false);
    }
  }
}
