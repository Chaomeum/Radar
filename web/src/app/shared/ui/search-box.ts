import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  effect,
  inject,
  input,
  model,
  signal,
  untracked,
} from '@angular/core';
import { Icon } from './icon';

/**
 * Cuadro de búsqueda con lupa. `[(value)]` se actualiza mientras se escribe, con retraso (`debounce`, 300 ms),
 * para filtrar en vivo sin botón «Filtrar»; Enter lo aplica al instante.
 */
@Component({
  selector: 'ui-search-box',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="box">
      <ui-icon name="search" />
      <input
        type="search"
        [id]="inputId()"
        [attr.aria-label]="label()"
        [placeholder]="placeholder()"
        [value]="text()"
        (input)="onInput($any($event.target).value)"
        (keydown.enter)="flush()"
      />
    </div>
  `,
  styles: `
    :host {
      display: block;
      min-width: 0;
    }
    .box {
      position: relative;
      display: flex;
      align-items: center;
    }
    ui-icon {
      position: absolute;
      left: 12px;
      color: var(--muted);
      pointer-events: none;
    }
    .box input {
      width: 100%;
      min-height: 40px;
      padding: 8px 12px 8px 38px;
      border-radius: var(--radius-md);
    }
  `,
})
export class SearchBox {
  private timer: ReturnType<typeof setTimeout> | undefined;

  /** Texto aplicado (ya sin el retraso); también se puede fijar desde fuera, p. ej. al limpiar filtros. */
  readonly value = model('');
  /** Nombre accesible; se usa como `aria-label` del campo. */
  readonly label = input.required<string>();
  readonly placeholder = input('');
  readonly inputId = input('');
  /** Milisegundos de espera tras la última tecla antes de actualizar `value`. */
  readonly debounce = input(300);

  protected readonly text = signal('');

  constructor() {
    effect(() => {
      const external = this.value();
      untracked(() => {
        if (external !== this.text()) {
          clearTimeout(this.timer);
          this.text.set(external);
        }
      });
    });
    inject(DestroyRef).onDestroy(() => clearTimeout(this.timer));
  }

  protected onInput(text: string): void {
    this.text.set(text);
    clearTimeout(this.timer);
    this.timer = setTimeout(() => this.flush(), this.debounce());
  }

  protected flush(): void {
    clearTimeout(this.timer);
    if (this.value() !== this.text()) {
      this.value.set(this.text());
    }
  }
}
