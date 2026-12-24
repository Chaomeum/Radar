import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { SEAL_RING, sealPaths } from '../../core/tenant/seal';

/**
 * Sello guilloché de un cliente, dibujado en `currentColor`. Es decorativo: el nombre del cliente siempre va al lado.
 * `engrave` repite el grabado (los trazos se dibujan uno tras otro); se omite con movimiento reducido.
 */
@Component({
  selector: 'ui-seal',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { 'aria-hidden': 'true' },
  template: `
    @if (logo(); as src) {
      <img [src]="src" alt="" />
    } @else {
      <svg viewBox="-1.08 -1.08 2.16 2.16" focusable="false" [class.engrave]="engrave()">
        <path class="ring" [attr.d]="ring" pathLength="1" />
        @for (d of paths(); track $index) {
          <path [attr.d]="d" pathLength="1" [style.--i]="$index + 1" />
        }
      </svg>
    }
  `,
  styles: `
    :host {
      display: block;
    }
    img {
      display: block;
      box-sizing: border-box;
      width: 100%;
      height: 100%;
      padding: 14%;
      border-radius: 50%;
      background: var(--logo-plate);
      object-fit: contain;
    }
    svg {
      display: block;
      width: 100%;
      height: 100%;
      overflow: visible;
    }
    path {
      fill: none;
      stroke: currentColor;
      stroke-width: 0.9;
      vector-effect: non-scaling-stroke;
    }
    .ring {
      stroke-opacity: 0.55;
    }
    .engrave path {
      stroke-dasharray: 1;
      stroke-dashoffset: 1;
      animation: engrave 720ms var(--ease-out) forwards;
      animation-delay: calc(var(--i, 0) * 70ms);
    }
    @keyframes engrave {
      to {
        stroke-dashoffset: 0;
      }
    }
    @media (prefers-reduced-motion: reduce) {
      .engrave path {
        stroke-dasharray: none;
        stroke-dashoffset: 0;
        animation: none;
      }
    }
  `,
})
export class Seal {
  /** Código del cliente; vacío deja solo el anillo (aplicación sin clientes). */
  readonly code = input('');
  readonly lines = input(1);
  readonly engrave = input(false);
  /** URL del logo del cliente; si llega, se ve en lugar del sello, sobre un disco claro para que se lea en cualquier tapa. */
  readonly logo = input<string | null>(null);

  protected readonly ring = SEAL_RING;
  protected readonly paths = computed(() =>
    this.code() ? sealPaths(this.code(), this.lines()) : [],
  );
}
