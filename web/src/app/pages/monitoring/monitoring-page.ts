import { Component, DestroyRef, effect, inject, signal, untracked } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { TenantService } from '../../core/tenant/tenant.service';
import { ErrorBanner } from '../../core/ui/error-banner';
import type { MonitoringRun, MonitoringRunPage, MonitoringSchedule } from '../../entities/radar.models';
import { Icon, PageHeader, Toolbar, rangeLabel } from '../../shared/ui';
import { MonitoringChanges } from './monitoring-changes';
import { MonitoringRuns } from './monitoring-runs';
import { emailStatusText } from './monitoring-options';
import { MonitoringScheduleDialog } from './monitoring-schedule-dialog';
import { MonitoringSchedules } from './monitoring-schedules';

const REFRESH_MS = 10_000;

/** Monitoreo periódico del cliente elegido: programaciones, registro de revisiones y cambios por proveedor. */
@Component({
  selector: 'app-monitoring-page',
  imports: [
    ErrorBanner,
    PageHeader,
    Icon,
    Toolbar,
    MonitoringChanges,
    MonitoringRuns,
    MonitoringScheduleDialog,
    MonitoringSchedules,
  ],
  template: `
    <ui-page-header heading="Monitoreo">
      <p>
        Revisa cada cierto tiempo los proveedores de {{ tenant.currentName() }} y te avisa si algo
        cambió.
      </p>
      <ui-toolbar actions>
        @if (!readOnly()) {
          <button type="button" class="btn primary" (click)="editing.set(null); dialog.set(true)">
            <ui-icon name="add" /> Nueva programación
          </button>
        }
        <button type="button" class="btn" [disabled]="running()" (click)="runNow()">
          <ui-icon name="play" /> Revisar ahora
        </button>
      </ui-toolbar>
    </ui-page-header>

    @if (error(); as failure) {
      <app-error-banner [error]="failure" [retryable]="true" (retry)="refresh()" />
    }
    @if (notice(); as text) {
      <p class="alert info" role="status">{{ text }}</p>
    }

    @if (emailWarning(); as warning) {
      <p class="alert error" role="status">{{ warning }}</p>
    }

    <app-monitoring-schedules
      [version]="version()"
      (edit)="editing.set($event); dialog.set(true)"
      (ran)="onRan()"
      (changed)="onChanged($event)"
    />

    @if (dialog()) {
      <app-monitoring-schedule-dialog
        [schedule]="editing()"
        (saved)="onSaved($event)"
        (closed)="dialog.set(false)"
      />
    }

    <app-monitoring-runs
      [runs]="runs()"
      [loading]="loading()"
      [size]="runsSize()"
      [range]="runsRange()"
      [schedules]="schedules()"
      [scheduleId]="scheduleId()"
      (scheduleChange)="onScheduleFilter($event)"
      (open)="selected.set($event)"
      (sizeChange)="onRunsSize($event)"
      (step)="goRuns($event)"
    />

    @if (selected(); as run) {
      <app-monitoring-changes [run]="run" />
    }
  `,
})
export class MonitoringPage {
  private readonly api = inject(RadarApi);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  protected readonly tenant = inject(TenantService);

  protected readonly readOnly = inject(AuthService).isClient;
  protected readonly dialog = signal(false);
  protected readonly editing = signal<MonitoringSchedule | null>(null);
  protected readonly version = signal(0);
  protected readonly schedules = signal<MonitoringSchedule[]>([]);
  protected readonly scheduleId = signal('');
  protected readonly runs = signal<MonitoringRunPage | null>(null);
  protected readonly runsSize = signal(10);
  protected readonly selected = signal<MonitoringRun | null>(null);
  protected readonly loading = signal(true);
  protected readonly running = signal(false);
  protected readonly error = signal<UiError | null>(null);
  protected readonly notice = signal<string | null>(null);
  private timer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.timer));
    effect(() => {
      this.tenant.current();
      untracked(() => {
        this.selected.set(null);
        this.scheduleId.set('');
        void this.loadRuns(0);
        void this.loadSchedules();
        const linked = this.route.snapshot.queryParamMap.get('corrida');
        if (linked) {
          void this.openRun(linked);
        }
      });
    });
  }

  protected emailWarning(): string | null {
    const failing = this.schedules().find(
      (s) => s.enabled && s.emailStatus !== 'Ready' && s.emailStatus !== 'NoRecipients',
    );
    return failing ? emailStatusText(failing.emailStatus, failing.emailMissingSettings).text : null;
  }

  protected onSaved(schedule: MonitoringSchedule): void {
    this.dialog.set(false);
    this.onChanged(`Guardamos la programación «${schedule.name}». Al terminar cada revisión se enviará un correo a los destinatarios.`);
  }

  protected onChanged(text: string): void {
    this.notice.set(text);
    this.version.update((v) => v + 1);
    void this.loadSchedules();
  }

  protected onRan(): void {
    this.notice.set('Lanzamos la revisión. Te avisaremos cuando termine.');
    void this.loadRuns(0);
  }

  protected onScheduleFilter(id: string): void {
    this.scheduleId.set(id);
    void this.loadRuns(0);
  }

  protected runsRange(): string {
    const page = this.runs()?.page;
    return rangeLabel(
      page ? page.number * page.size : 0,
      page?.size ?? 0,
      page?.totalElements ?? 0,
      'revisiones',
    );
  }

  protected refresh(): void {
    void this.loadRuns(this.runs()?.page.number ?? 0);
  }

  protected async runNow(): Promise<void> {
    this.running.set(true);
    this.error.set(null);
    this.notice.set(null);
    try {
      await this.api.runMonitoring();
      this.notice.set('Lanzamos la revisión. Te avisaremos cuando termine.');
      await this.loadRuns(0);
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.running.set(false);
    }
  }

  protected onRunsSize(size: number): void {
    this.runsSize.set(size);
    void this.loadRuns(0);
  }

  protected goRuns(delta: -1 | 1): void {
    void this.loadRuns((this.runs()?.page.number ?? 0) + delta);
  }

  /**
   * Un enlace del correo o de una notificación (`?corrida=<id>`) abre los cambios de esa revisión. Luego se quita del
   * URL para que cambiar de cliente no intente abrirla en otro.
   */
  private async openRun(id: string): Promise<void> {
    try {
      this.selected.set(await this.api.monitoringRun(id));
    } catch (e) {
      this.error.set(uiError(e));
    }
    await this.router.navigate([], {
      queryParams: { corrida: null, cliente: null },
      queryParamsHandling: 'merge',
      replaceUrl: true,
    });
    setTimeout(() => {
      const heading = document.getElementById('changes-title');
      if (heading) {
        heading.tabIndex = -1;
        heading.focus();
      }
    });
  }

  private async loadSchedules(): Promise<void> {
    try {
      this.schedules.set((await this.api.monitoringSchedules(0, 100)).content);
    } catch {
      this.schedules.set([]);
    }
  }

  private async loadRuns(page: number): Promise<void> {
    this.loading.set(true);
    try {
      const data = await this.api.monitoringRuns(page, this.runsSize(), this.scheduleId());
      this.runs.set(data);
      this.schedule(
        data.content.some((run) => run.status === 'Starting' || run.status === 'Running'),
      );
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.loading.set(false);
    }
  }

  private schedule(open: boolean): void {
    clearTimeout(this.timer);
    if (open) {
      this.timer = setTimeout(() => this.refresh(), REFRESH_MS);
    }
  }
}
