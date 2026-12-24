import {
  CdkConnectedOverlay,
  CdkOverlayOrigin,
  type ConnectedPosition,
} from '@angular/cdk/overlay';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  contentChildren,
  inject,
  input,
  signal,
  viewChild,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from './icon';
import { IconButton } from './icon-button';
import { RowAction } from './row-action';

let nextId = 0;

/**
 * Acciones de una fila de tabla. Con espacio se ven como iconos; cuando la tabla es estrecha (móvil) y hay más de una,
 * se agrupan en un botón «⋮» que abre un menú (patrón ARIA menu: flechas, Inicio/Fin, Escape y foco de vuelta al botón).
 * La anchura se mide en la tarjeta de la tabla (`.table-card` / `.data-table`), no en la ventana.
 * Usa solo el overlay del CDK: `CdkMenu` arrastraría `@angular/cdk/a11y` al bundle inicial (lo comparte el diálogo).
 */
@Component({
  selector: 'ui-row-actions',
  imports: [RouterLink, Icon, IconButton, CdkConnectedOverlay, CdkOverlayOrigin],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <span class="inline" [class.collapsible]="collapsible()">
      @for (a of actions(); track $index) {
        @if (a.link() && !a.disabled()) {
          <a
            [uiIconButton]="a.icon()"
            [class.danger]="a.danger()"
            [routerLink]="a.link()"
            [title]="a.label()"
            [attr.aria-label]="a.ariaLabel() ?? a.label()"
            (click)="a.run.emit()"
          ></a>
        } @else {
          <button
            type="button"
            [uiIconButton]="a.icon()"
            [class.danger]="a.danger()"
            [disabled]="a.disabled()"
            [title]="(a.disabled() && a.hint()) || a.label()"
            [attr.aria-label]="a.ariaLabel() ?? a.label()"
            (click)="a.run.emit()"
          ></button>
        }
      }
    </span>
    @if (collapsible()) {
      <button
        type="button"
        uiIconButton="more"
        class="more"
        title="Acciones"
        cdkOverlayOrigin
        #origin="cdkOverlayOrigin"
        aria-haspopup="menu"
        [attr.aria-expanded]="open()"
        [attr.aria-controls]="open() ? menuId : null"
        [attr.aria-label]="label()"
        (click)="toggle()"
        (keydown)="onTriggerKey($event)"
      ></button>
      <ng-template
        cdkConnectedOverlay
        [cdkConnectedOverlayOrigin]="origin"
        [cdkConnectedOverlayOpen]="open()"
        [cdkConnectedOverlayPositions]="positions"
        [cdkConnectedOverlayPush]="true"
        [cdkConnectedOverlayViewportMargin]="8"
        [cdkConnectedOverlayDisableClose]="true"
        (overlayOutsideClick)="open.set(false)"
        (detach)="open.set(false)"
      >
        <div
          #menu
          class="menu"
          role="menu"
          [id]="menuId"
          [attr.aria-label]="label()"
          (keydown)="onMenuKey($event)"
        >
          @for (a of actions(); track $index) {
            @if (a.link() && !a.disabled()) {
              <a
                class="menu-item"
                role="menuitem"
                tabindex="-1"
                [class.danger]="a.danger()"
                [routerLink]="a.link()"
                (click)="activate(a, $event)"
                ><ui-icon [name]="a.icon()" />{{ a.label() }}</a
              >
            } @else {
              <button
                type="button"
                class="menu-item"
                role="menuitem"
                tabindex="-1"
                [class.danger]="a.danger()"
                [attr.aria-disabled]="a.disabled() || null"
                [attr.title]="a.disabled() ? a.hint() : null"
                (click)="activate(a, $event)"
              >
                <ui-icon [name]="a.icon()" />{{ a.label() }}
              </button>
            }
          }
        </div>
      </ng-template>
    }
  `,
  styles: `
    :host {
      display: inline-flex;
      align-items: center;
      justify-content: flex-end;
    }
    .inline {
      display: inline-flex;
      gap: var(--space-1);
    }
    .more {
      display: none;
    }
    @container table-card (max-width: 760px) {
      .inline.collapsible {
        display: none;
      }
      .more {
        display: inline-grid;
      }
    }
    .menu {
      display: grid;
      min-width: 220px;
      max-width: calc(100vw - 2 * var(--space-4));
      padding: var(--space-1);
      background: var(--surface);
      border: 1px solid var(--border);
      border-radius: var(--radius-md);
      box-shadow: var(--shadow-lg);
    }
    .menu-item {
      display: flex;
      align-items: center;
      gap: var(--space-3);
      min-height: 40px;
      padding: var(--space-2) var(--space-3);
      border: 0;
      border-radius: var(--radius-sm);
      background: transparent;
      color: var(--text);
      font: inherit;
      text-align: left;
      text-decoration: none;
      white-space: nowrap;
      cursor: pointer;
    }
    .menu-item:hover:not([aria-disabled='true']),
    .menu-item:focus {
      background: var(--surface-2);
    }
    /* Deshabilitado con aria-disabled: sigue enfocable con flechas, como pide el patrón ARIA menu. */
    .menu-item[aria-disabled='true'] {
      color: var(--muted);
      cursor: not-allowed;
    }
    .menu-item.danger:not([aria-disabled='true']) {
      color: var(--danger-ink);
    }
    @media (max-width: 600px) {
      .menu-item {
        min-height: 44px;
      }
    }
  `,
})
export class RowActions {
  private readonly injector = inject(Injector);
  private readonly origin = viewChild(CdkOverlayOrigin);
  private readonly menu = viewChild<ElementRef<HTMLElement>>('menu');

  /** Nombre accesible del botón «⋮» y de su menú, con el objeto de la fila («Acciones de Acme»). */
  readonly label = input.required<string>();
  protected readonly actions = contentChildren(RowAction);
  /** Una sola acción ya cabe como icono: el menú solo aparece con dos o más. */
  protected readonly collapsible = computed(() => this.actions().length > 1);
  protected readonly open = signal(false);
  protected readonly menuId = `ui-row-actions-${nextId++}`;
  protected readonly positions: ConnectedPosition[] = [
    { originX: 'end', originY: 'bottom', overlayX: 'end', overlayY: 'top', offsetY: 4 },
    { originX: 'end', originY: 'top', overlayX: 'end', overlayY: 'bottom', offsetY: -4 },
  ];

  protected toggle(): void {
    if (this.open()) {
      this.close(false);
    } else {
      this.show(0);
    }
  }

  protected onTriggerKey(event: KeyboardEvent): void {
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault();
      this.show(event.key === 'ArrowDown' ? 0 : -1);
    }
  }

  protected onMenuKey(event: KeyboardEvent): void {
    const items = this.items();
    const current = items.indexOf(document.activeElement as HTMLElement);
    const move: Record<string, number> = {
      ArrowDown: (current + 1) % items.length,
      ArrowUp: (current - 1 + items.length) % items.length,
      Home: 0,
      End: items.length - 1,
    };
    if (event.key in move) {
      event.preventDefault();
      items[move[event.key]]?.focus();
    } else if (event.key === 'Escape') {
      event.preventDefault();
      this.close(true);
    } else if (event.key === 'Tab') {
      // Sin preventDefault: el foco vuelve al botón y el Tab sigue desde ahí, en el orden de la tabla.
      this.close(true);
    } else if (event.key === ' ' && event.target instanceof HTMLAnchorElement) {
      event.preventDefault();
      event.target.click();
    }
  }

  protected activate(action: RowAction, event: Event): void {
    if (action.disabled()) {
      event.preventDefault();
      return;
    }
    this.close(true);
    action.run.emit();
  }

  private show(index: number): void {
    this.open.set(true);
    afterNextRender(() => this.items().at(index)?.focus(), { injector: this.injector });
  }

  private close(focusTrigger: boolean): void {
    this.open.set(false);
    if (focusTrigger) {
      this.origin()?.elementRef.nativeElement.focus();
    }
  }

  private items(): HTMLElement[] {
    return [...(this.menu()?.nativeElement.querySelectorAll<HTMLElement>('[role=menuitem]') ?? [])];
  }
}
