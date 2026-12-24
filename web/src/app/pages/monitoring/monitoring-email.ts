import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { RadarApi, uiError } from '../../core/api/radar-api';
import type { EmailInfo } from '../../entities/radar.models';
import { Icon } from '../../shared/ui';
import { emailStatusText } from './monitoring-options';

const ISSUE_TEXT: Record<string, string> = {
  NoRecipients: 'No hay a quién enviar la prueba: agrega un correo a la lista y guarda.',
  NotEnabled: 'El envío de correo está desactivado en esta instalación.',
  UnknownProvider: 'El proveedor de correo configurado no es válido.',
  MissingFromAddress: 'Falta el remitente (Radar__Email__FromAddress).',
  MissingApiKey: 'Falta la clave del proveedor (Radar__Email__SendGridApiKey).',
  MissingPortalBaseUrl:
    'Falta la dirección pública (https) del portal para los enlaces (Radar__Email__PortalBaseUrl).',
  FileProvider: 'El proveedor «File» no envía correos reales.',
};

/** Estado del aviso por correo de la instalación, destinatarios guardados y envío de un correo de prueba. */
@Component({
  selector: 'app-monitoring-email',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="email" aria-labelledby="mon-email-title">
      <h3 id="mon-email-title">Aviso por correo</h3>
      <p class="alert" [class.info]="status().ok" [class.error]="!status().ok" role="status">
        {{ status().text }}
      </p>
      <p class="label">Destinatarios guardados</p>
      @if (settings().notifyEmails.length) {
        <ul class="chips" aria-label="Destinatarios guardados">
          @for (email of settings().notifyEmails; track email) {
            <li class="chip">{{ email }}</li>
          }
        </ul>
      } @else {
        <p class="muted">Ninguno. Agrega tu correo al editar la configuración para recibir el resumen.</p>
      }
      @if (settings().notifyClientUsers) {
        <p class="muted">También se avisa a los usuarios de este cliente en Radar.</p>
      }
      <div class="actions-row">
        <button type="button" class="btn" [disabled]="testing()" (click)="sendTest()">
          <ui-icon name="mail" /> Enviar correo de prueba
        </button>
      </div>
      @if (result(); as r) {
        <p class="alert" [class.info]="r.ok" [class.error]="!r.ok" role="status">{{ r.text }}</p>
      }
    </section>
  `,
  styles: `
    .email {
      display: grid;
      gap: var(--space-3);
    }
    h3 {
      margin: 0;
      font-size: 1rem;
    }
    .alert {
      margin: 0;
    }
    .label {
      margin: 0;
      font-weight: 600;
    }
    .muted {
      margin: 0;
      color: var(--muted);
    }
  `,
})
export class MonitoringEmail {
  private readonly api = inject(RadarApi);
  readonly settings = input.required<EmailInfo>();

  protected readonly testing = signal(false);
  protected readonly result = signal<{ ok: boolean; text: string } | null>(null);
  protected readonly status = computed(() =>
    emailStatusText(this.settings().emailStatus, this.settings().emailMissingSettings),
  );

  protected async sendTest(): Promise<void> {
    this.testing.set(true);
    this.result.set(null);
    try {
      const r = await this.api.sendTestEmail();
      if (r.succeeded) {
        this.result.set({ ok: true, text: `Enviamos un correo de prueba a ${r.recipient}.` });
      } else {
        const reason = r.issue ? (ISSUE_TEXT[r.issue] ?? r.issue) : (r.error ?? 'Error desconocido');
        this.result.set({
          ok: false,
          text: `No se pudo enviar la prueba${r.recipient ? ` a ${r.recipient}` : ''}. ${reason}${r.issue && r.error ? ` (${r.error})` : ''}`,
        });
      }
    } catch (e) {
      this.result.set({ ok: false, text: uiError(e).message });
    } finally {
      this.testing.set(false);
    }
  }
}
