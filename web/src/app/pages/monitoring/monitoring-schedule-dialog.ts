import { ChangeDetectionStrategy, Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RadarApi, type UiError, uiError } from '../../core/api/radar-api';
import { AuthService } from '../../core/auth/auth.service';
import { ErrorBanner } from '../../core/ui/error-banner';
import type {
  MonitoringFrequency,
  MonitoringSchedule,
  MonitoringScheduleInput,
  MonitoringScope,
} from '../../entities/radar.models';
import { Dialog, Switch } from '../../shared/ui';
import { MonitoringEmail } from './monitoring-email';
import { FREQUENCIES, TIME_ZONES, WEEKDAYS } from './monitoring-options';
import { MonitoringScopeFields } from './monitoring-scope-fields';

const EMAIL_PATTERN = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
const NAME_MAX = 80;

const EVERYTHING = (): MonitoringScope => ({
  all: true,
  thirdPartyTypes: [],
  sectors: [],
  countries: [],
  riskLevels: [],
  personTypes: [],
});

/** Diálogo para crear o editar una programación de monitoreo (nombre, alcance, frecuencia, correo y estado). */
@Component({
  selector: 'app-monitoring-schedule-dialog',
  imports: [FormsModule, Dialog, Switch, ErrorBanner, MonitoringEmail, MonitoringScopeFields],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ui-dialog [heading]="schedule() ? 'Editar programación' : 'Nueva programación'" width="min(720px, 100%)" (closed)="closed.emit()">
      <form class="form" (ngSubmit)="save()">
        @if (error(); as failure) {
          <app-error-banner [error]="failure" />
        }
        <div class="field">
          <label for="sch-name">Nombre</label>
          <input id="sch-name" name="name" maxlength="80" required [(ngModel)]="name" aria-describedby="sch-name-hint" />
          <small id="sch-name-hint" class="hint">Por ejemplo «Críticos» o «Resto». Debe ser único por cliente.</small>
          @if (submitted() && !nameValid()) {
            <small class="error" role="alert">Escribe un nombre de 1 a 80 caracteres.</small>
          }
        </div>
        <app-monitoring-scope-fields [(scope)]="scope" />
        <div class="form-grid">
          <div class="field">
            <label for="sch-frequency">Frecuencia</label>
            <select id="sch-frequency" name="frequency" [(ngModel)]="frequency">
              @for (f of frequencies; track f.value) {
                <option [value]="f.value">{{ f.label }}</option>
              }
            </select>
          </div>
          @if (frequency === 'Weekly' || frequency === 'Biweekly') {
            <div class="field">
              <label for="sch-weekday">Día de la semana</label>
              <select id="sch-weekday" name="dayOfWeek" [(ngModel)]="dayOfWeek">
                @for (day of weekdays; track $index) {
                  <option [ngValue]="$index">{{ day }}</option>
                }
              </select>
            </div>
          }
          @if (frequency === 'Monthly') {
            <div class="field">
              <label for="sch-monthday">Día del mes</label>
              <input id="sch-monthday" type="number" name="dayOfMonth" min="1" max="31" [(ngModel)]="dayOfMonth" />
            </div>
          }
          <div class="field">
            <label for="sch-time">Hora</label>
            <input id="sch-time" type="time" name="timeOfDay" required [(ngModel)]="timeOfDay" />
          </div>
          <div class="field">
            <label for="sch-zone">Zona horaria</label>
            <select id="sch-zone" name="timeZone" [(ngModel)]="timeZone">
              @for (zone of timeZones; track zone) {
                <option [value]="zone">{{ zone }}</option>
              }
            </select>
          </div>
          <div class="field wide">
            <label for="sch-notify">Notificar cuando</label>
            <select id="sch-notify" name="notifyOnlyOnChanges" [(ngModel)]="notifyOnlyOnChanges">
              <option [ngValue]="false">Siempre, también si todo sigue igual</option>
              <option [ngValue]="true">Hay cambios o hallazgos nuevos</option>
            </select>
          </div>
        </div>
        <fieldset class="recipients">
          <legend>Destinatarios</legend>
          <p class="hint">
            Al terminar cada revisión de esta programación se envía un correo con el resumen a estas personas.
          </p>
          @if (emails().length) {
            <ul class="chips" aria-label="Correos que reciben el resumen">
              @for (email of emails(); track email) {
                <li class="chip">
                  {{ email }}
                  <button type="button" [attr.aria-label]="'Quitar ' + email" (click)="removeEmail(email)">×</button>
                </li>
              }
            </ul>
          }
          <div class="add-row">
            <label class="sr-only" for="sch-email">Agregar correo</label>
            <input
              id="sch-email"
              type="email"
              name="newEmail"
              placeholder="nombre@empresa.com"
              [(ngModel)]="newEmail"
              (keydown.enter)="$event.preventDefault(); addEmail()"
            />
            <button type="button" class="btn" (click)="addEmail()">Agregar</button>
          </div>
          @if (emailError()) {
            <small class="error" role="alert">{{ emailError() }}</small>
          }
          <ui-switch [(checked)]="notifyClientUsers">Enviar también a los usuarios del cliente</ui-switch>
        </fieldset>
        <app-monitoring-email [settings]="emailInfo()" />
        <ui-switch [(checked)]="enabled">Programación activa</ui-switch>
        <div class="bar">
          <button type="button" class="btn" (click)="closed.emit()">Cancelar</button>
          <button type="submit" class="btn primary" [disabled]="saving()">Guardar</button>
        </div>
      </form>
    </ui-dialog>
  `,
  styles: `
    .recipients {
      display: grid;
      gap: var(--space-3);
      margin: 0;
    }
    .add-row {
      display: flex;
      gap: var(--space-2);
    }
    .add-row input {
      flex: 1;
      min-width: 0;
    }
    .chip button {
      border: 0;
      background: transparent;
      color: inherit;
      cursor: pointer;
    }
    .error {
      color: var(--danger-ink);
    }
    .sr-only {
      position: absolute;
      width: 1px;
      height: 1px;
      overflow: hidden;
      clip: rect(0 0 0 0);
    }
  `,
})
export class MonitoringScheduleDialog implements OnInit {
  private readonly api = inject(RadarApi);
  private readonly auth = inject(AuthService);

  /** Programación a editar; sin valor, el diálogo crea una nueva. */
  readonly schedule = input<MonitoringSchedule | null>(null);
  readonly saved = output<MonitoringSchedule>();
  readonly closed = output<void>();

  protected readonly frequencies = (Object.keys(FREQUENCIES) as MonitoringFrequency[]).map((value) => ({
    value,
    label: FREQUENCIES[value],
  }));
  protected readonly weekdays = WEEKDAYS;
  protected readonly timeZones = TIME_ZONES;

  protected name = '';
  protected enabled = true;
  protected frequency: MonitoringFrequency = 'Weekly';
  protected dayOfWeek = 1;
  protected dayOfMonth = 1;
  protected timeOfDay = '03:00';
  protected timeZone = 'UTC';
  protected notifyOnlyOnChanges = false;
  protected notifyClientUsers = false;
  protected newEmail = '';
  protected scope = signal<MonitoringScope>(EVERYTHING());
  protected readonly emails = signal<string[]>([]);
  protected readonly emailError = signal('');
  protected readonly submitted = signal(false);
  protected readonly saving = signal(false);
  protected readonly error = signal<UiError | null>(null);
  protected readonly emailInfo = computed(() => {
    const current = this.schedule();
    return {
      notifyEmails: this.emails(),
      notifyClientUsers: this.notifyClientUsers,
      emailStatus: current?.emailStatus ?? (this.emails().length ? 'Ready' : 'NoRecipients'),
      emailMissingSettings: current?.emailMissingSettings ?? [],
    };
  });

  ngOnInit(): void {
    const s = this.schedule();
    if (!s) {
      const mine = this.auth.me()?.email;
      this.emails.set(mine ? [mine] : []);
      return;
    }
    this.name = s.name;
    this.enabled = s.enabled;
    this.frequency = s.frequency;
    this.dayOfWeek = s.dayOfWeek;
    this.dayOfMonth = s.dayOfMonth;
    this.timeOfDay = s.timeOfDay;
    this.timeZone = s.timeZone;
    this.notifyOnlyOnChanges = s.notifyOnlyOnChanges;
    this.notifyClientUsers = s.notifyClientUsers;
    this.emails.set([...s.notifyEmails]);
    // La API omite las listas nulas (p. ej. con all=true).
    this.scope.set({ ...EVERYTHING(), ...s.scope });
  }

  protected nameValid(): boolean {
    const n = this.name.trim();
    return n.length >= 1 && n.length <= NAME_MAX;
  }

  protected addEmail(): void {
    const value = this.newEmail.trim();
    if (!value) {
      return;
    }
    if (!EMAIL_PATTERN.test(value)) {
      this.emailError.set('Ese correo no parece válido.');
      return;
    }
    this.emailError.set('');
    if (!this.emails().some((e) => e.toLowerCase() === value.toLowerCase())) {
      this.emails.update((list) => [...list, value]);
    }
    this.newEmail = '';
  }

  protected removeEmail(email: string): void {
    this.emails.update((list) => list.filter((e) => e !== email));
  }

  protected async save(): Promise<void> {
    this.submitted.set(true);
    this.addEmail();
    const s = this.scope();
    const emptyFilters = !s.all && !(s.thirdPartyTypes.length || s.sectors.length || s.countries.length || s.riskLevels.length || s.personTypes.length);
    if (!this.nameValid() || emptyFilters || this.emailError()) {
      return;
    }
    const input: MonitoringScheduleInput = {
      name: this.name.trim(),
      enabled: this.enabled,
      frequency: this.frequency,
      timeOfDay: this.timeOfDay,
      timeZone: this.timeZone,
      dayOfWeek: this.dayOfWeek,
      dayOfMonth: this.dayOfMonth,
      notifyOnlyOnChanges: this.notifyOnlyOnChanges,
      notifyEmails: this.emails(),
      notifyClientUsers: this.notifyClientUsers,
      scope: s,
    };
    this.saving.set(true);
    this.error.set(null);
    try {
      const current = this.schedule();
      const result = current
        ? await this.api.updateMonitoringSchedule(current.id, input)
        : await this.api.createMonitoringSchedule(input);
      this.saved.emit(result);
    } catch (e) {
      this.error.set(uiError(e));
    } finally {
      this.saving.set(false);
    }
  }
}
