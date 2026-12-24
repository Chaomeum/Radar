import { ChangeDetectionStrategy, Component, input, model, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import type { ApplicationAdmin, TenantAdmin } from '../../entities/radar.models';

/** Formulario del panel lateral para dar de alta un cliente bajo una aplicación del maestro. */
@Component({
  selector: 'app-add-client-form',
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './drawer.scss',
  template: `
    <div class="panel-head">
      <h2>Nuevo cliente</h2>
      <p class="lead">
        Elige la aplicación y escribe el nombre del cliente; la aplicación lo identifica con su
        código en el header <code>X-Radar-Tenant</code>.
      </p>
    </div>
    <form class="panel-body form" (ngSubmit)="submitted.emit()">
      <div class="field">
        <label for="client-app">Aplicación</label>
        <select
          id="client-app"
          name="clientApp"
          [ngModel]="appCode()"
          (ngModelChange)="appCodeChange.emit($event)"
        >
          <option value="">Elige una aplicación</option>
          @for (app of applications(); track app.code) {
            <option [value]="app.code">{{ app.name }}</option>
          }
        </select>
      </div>
      @if (available().length) {
        <div class="field">
          <label for="existing">Cliente</label>
          <select id="existing" name="existing" [(ngModel)]="existingCode">
            <option value="">Crear un cliente nuevo</option>
            @for (t of available(); track t.code) {
              <option [value]="t.code">{{ t.name }} ({{ t.code }})</option>
            }
          </select>
        </div>
      }
      @if (!existingCode()) {
        <div class="two">
          <div class="field">
            <label for="client-name">Nombre del cliente</label>
            <input
              id="client-name"
              name="clientName"
              [ngModel]="name()"
              (ngModelChange)="rename($event)"
              maxlength="200"
              placeholder="Aenza"
            />
          </div>
          <div class="field">
            <label for="client-code">Código del cliente</label>
            <input
              id="client-code"
              name="clientCode"
              [ngModel]="code()"
              (ngModelChange)="recode($event)"
              maxlength="50"
              placeholder="aenza"
              autocomplete="off"
            />
            @if (code() && !codeValid()) {
              <span class="error">Minúsculas, números y guiones.</span>
            }
          </div>
        </div>
      }
      <div class="bar">
        <button class="btn primary" type="submit" [disabled]="!canSubmit() || busy()">
          Agregar cliente
        </button>
      </div>
    </form>
  `,
})
export class AddClientForm {
  readonly name = model('');
  readonly code = model('');
  readonly existingCode = model('');
  readonly appCode = input('');
  readonly applications = input.required<readonly ApplicationAdmin[]>();
  readonly available = input.required<readonly TenantAdmin[]>();
  readonly codeValid = input.required<boolean>();
  readonly canSubmit = input.required<boolean>();
  readonly busy = input(false);
  readonly submitted = output<void>();
  readonly appCodeChange = output<string>();

  private codeEdited = false;

  protected rename(value: string): void {
    this.name.set(value);
    if (!this.codeEdited) {
      this.code.set(this.slug(value));
    }
  }

  protected recode(value: string): void {
    this.codeEdited = true;
    this.code.set(value);
  }

  private slug(value: string): string {
    return value
      .normalize('NFD')
      .replace(/[\u0300-\u036f]/g, '')
      .toLowerCase()
      .replace(/[^a-z0-9]+/g, '-')
      .replace(/^-+|-+$/g, '')
      .slice(0, 50);
  }
}
