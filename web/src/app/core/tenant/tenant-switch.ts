import { Injectable, effect, inject, signal, untracked } from '@angular/core';
import { Router } from '@angular/router';
import { TenantService } from './tenant.service';

/**
 * Regla única para cuando cambia el cliente activo: una ruta con `data: { onTenantSwitch: '/lista' }` está atada a un
 * recurso del cliente anterior (el `:id` no existe para el nuevo), así que se sale hacia su lista. Las demás se quedan.
 */
@Injectable({ providedIn: 'root' })
export class TenantSwitch {
  private readonly router = inject(Router);
  private readonly tenant = inject(TenantService);

  /** Hasta que termina la salida la página no se vuelve a crear, para que no consulte con el cliente nuevo. */
  readonly leaving = signal(false);

  constructor() {
    let seen = this.tenant.switches();
    effect(() => {
      const switches = this.tenant.switches();
      if (switches === seen) {
        return;
      }
      seen = switches;
      untracked(() => this.leave());
    });
  }

  private leave(): void {
    // Las rutas del portal son planas: el dato vive en la ruta de primer nivel.
    const target = this.router.routerState.snapshot.root.firstChild?.data['onTenantSwitch'];
    if (typeof target !== 'string') {
      return;
    }
    this.leaving.set(true);
    void this.router.navigateByUrl(target).finally(() => this.leaving.set(false));
  }
}
