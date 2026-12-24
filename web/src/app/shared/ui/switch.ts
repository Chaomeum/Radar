import { ChangeDetectionStrategy, Component, input, model } from '@angular/core';

/** Interruptor accesible (`role="switch"`) con la etiqueta al lado; `[(checked)]` es el estado. */
@Component({
  selector: 'ui-switch',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <button
      type="button"
      role="switch"
      class="switch"
      [class.on]="checked()"
      [attr.aria-checked]="checked()"
      [attr.aria-label]="label()"
      [disabled]="disabled()"
      (click)="checked.set(!checked())"
    >
      <span class="track" aria-hidden="true"><span class="thumb"></span></span>
      <span class="text">
        <ng-content />
      </span>
    </button>
  `,
  styles: `
    :host {
      display: inline-block;
    }
    .switch {
      display: inline-flex;
      align-items: center;
      gap: var(--space-3);
      min-height: 40px;
      padding: 0;
      border: 0;
      background: transparent;
      color: var(--text);
      font: inherit;
      font-weight: 600;
      text-align: left;
      cursor: pointer;
    }
    .switch:disabled {
      opacity: 0.55;
      cursor: not-allowed;
    }
    .track {
      position: relative;
      flex: none;
      width: 44px;
      height: 24px;
      border-radius: 999px;
      border: 1px solid var(--muted);
      background: var(--surface-2);
      transition:
        background 0.15s,
        border-color 0.15s;
    }
    .thumb {
      position: absolute;
      top: 2px;
      left: 2px;
      width: 18px;
      height: 18px;
      border-radius: 50%;
      background: var(--muted);
      transition:
        transform 0.15s,
        background 0.15s;
    }
    .on .track {
      background: var(--switch-on);
      border-color: var(--switch-on);
    }
    .on .thumb {
      transform: translateX(20px);
      background: var(--switch-thumb-on);
    }
    .switch:focus-visible .track {
      outline: 2px solid var(--focus-ink);
      outline-offset: 2px;
    }
    .switch:focus-visible {
      outline: none;
      box-shadow: none;
    }
    @media (forced-colors: active) {
      .track {
        border-color: ButtonText;
      }
      .on .thumb {
        background: Highlight;
      }
    }
  `,
})
export class Switch {
  readonly checked = model(false);
  readonly disabled = input(false);
  /** Nombre accesible cuando el contenido no basta. */
  readonly label = input<string | null>(null);
}
