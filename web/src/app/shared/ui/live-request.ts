/** Cuenta cuántos valores de un filtro están en uso (ni vacíos ni `false`). */
export const activeFilters = (values: readonly unknown[]): number =>
  values.filter((v) => (typeof v === 'string' ? v.trim() !== '' : !!v)).length;

/**
 * Controla las consultas en vivo de una lista: cada `run` cancela la anterior (como `switchMap`), así una respuesta
 * lenta nunca pisa a una más reciente. `fn` recibe la `AbortSignal` para pasarla a la API; si la consulta fue
 * reemplazada, `run` devuelve `undefined`.
 */
export class LatestRequest {
  private controller: AbortController | undefined;

  async run<T>(fn: (signal: AbortSignal) => Promise<T>): Promise<T | undefined> {
    this.controller?.abort();
    const controller = new AbortController();
    this.controller = controller;
    try {
      const result = await fn(controller.signal);
      return controller.signal.aborted ? undefined : result;
    } catch (e) {
      if (controller.signal.aborted) {
        return undefined;
      }
      throw e;
    } finally {
      if (this.controller === controller) {
        this.controller = undefined;
      }
    }
  }

  /** `true` mientras hay una consulta sin terminar. */
  get pending(): boolean {
    return this.controller !== undefined;
  }

  cancel(): void {
    this.controller?.abort();
    this.controller = undefined;
  }
}
