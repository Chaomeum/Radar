import { Injectable, inject, signal } from '@angular/core';
import { RadarApi } from '../api/radar-api';

/** Avisos sin leer del cliente elegido; los comparten la campana del menú y la página de notificaciones. */
@Injectable({ providedIn: 'root' })
export class UnreadNotifications {
  private readonly api = inject(RadarApi);
  readonly count = signal(0);

  async refresh(): Promise<void> {
    try {
      this.count.set(await this.api.unreadNotifications());
    } catch {
      // El contador es informativo: un fallo no debe molestar al usuario.
    }
  }
}
