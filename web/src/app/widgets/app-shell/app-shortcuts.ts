import {
  ChangeDetectionStrategy,
  Component,
  type ComponentRef,
  DestroyRef,
  ViewContainerRef,
  inject,
  output,
  outputBinding,
} from '@angular/core';
import { Router } from '@angular/router';
import type { ShortcutsDialog } from './shortcuts-dialog';

const SEQUENCE_MS = 1200;
const GO_TO: Record<string, string> = { i: '/inicio', b: '/buscar' };

const typing = (target: EventTarget | null) =>
  target instanceof HTMLElement &&
  (target.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(target.tagName));

/**
 * Atajos de teclado globales (lista en `SHORTCUTS`) y el diálogo que los muestra. No actúan con un diálogo modal
 * abierto; salvo Ctrl/⌘ K, tampoco mientras se escribe ni con modificadores (Mayús sí, para «?»).
 */
@Component({
  selector: 'app-shortcuts',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown)': 'onKey($event)' },
  template: '',
})
export class AppShortcuts {
  private readonly router = inject(Router);
  private readonly container = inject(ViewContainerRef);
  private readonly destroyRef = inject(DestroyRef);
  private dialog: ComponentRef<ShortcutsDialog> | null = null;
  private pendingGo = 0;

  /** «[»: el shell decide qué significa contraer en cada tamaño de pantalla. */
  readonly toggleRail = output<void>();
  /** Ctrl/⌘ K: abre el selector de contexto, también mientras se escribe. */
  readonly context = output<void>();

  /** El diálogo no pesa en el arranque: se pide la primera vez que se abre. */
  show(): Promise<void> {
    return import('./shortcuts-dialog').then(({ ShortcutsDialog }) => {
      if (this.dialog || this.destroyRef.destroyed) {
        return;
      }
      this.dialog = this.container.createComponent(ShortcutsDialog, {
        bindings: [outputBinding('closed', () => this.hide())],
      });
    });
  }

  private hide(): void {
    this.dialog?.destroy();
    this.dialog = null;
  }

  protected onKey(event: KeyboardEvent): void {
    if (event.defaultPrevented || document.querySelector('[aria-modal="true"]')) {
      return;
    }
    if (
      (event.ctrlKey || event.metaKey) &&
      !event.altKey &&
      !event.shiftKey &&
      event.key.toLowerCase() === 'k'
    ) {
      event.preventDefault();
      this.context.emit();
      return;
    }
    if (event.ctrlKey || event.metaKey || event.altKey || typing(event.target)) {
      return;
    }
    const key = event.key.toLowerCase();
    if (this.pendingGo && Date.now() - this.pendingGo < SEQUENCE_MS && GO_TO[key]) {
      event.preventDefault();
      this.pendingGo = 0;
      void this.router.navigateByUrl(GO_TO[key]);
      return;
    }
    this.pendingGo = key === 'g' ? Date.now() : 0;
    if (event.key === '?') {
      event.preventDefault();
      void this.show();
    } else if (event.key === '[') {
      event.preventDefault();
      this.toggleRail.emit();
    }
  }
}
