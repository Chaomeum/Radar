import { DestroyRef, Injectable, inject } from '@angular/core';
import { ConfirmService } from './confirm.service';

/** Pages with work in progress register here; changing client or project asks before that work is thrown away. */
@Injectable({ providedIn: 'root' })
export class DirtyGuard {
  private readonly confirm = inject(ConfirmService);
  private readonly checks = new Set<() => boolean>();

  /** Registers an "is there unsaved work?" check for the lifetime of the calling component. */
  register(isDirty: () => boolean, destroyRef: DestroyRef): void {
    this.checks.add(isDirty);
    destroyRef.onDestroy(() => this.checks.delete(isDirty));
  }

  isDirty(): boolean {
    return [...this.checks].some((check) => check());
  }

  /** True when it is safe to continue: nothing was pending, or the user agreed to discard it. */
  async confirmDiscard(what = 'cambiar de cliente o de proyecto'): Promise<boolean> {
    if (!this.isDirty()) {
      return true;
    }
    return this.confirm.ask({
      title: 'Hay cambios sin guardar',
      message: `Si sigues para ${what}, se perderá lo que no guardaste en esta página.`,
      confirmLabel: 'Descartar y continuar',
      cancelLabel: 'Volver y seguir editando',
    });
  }
}
