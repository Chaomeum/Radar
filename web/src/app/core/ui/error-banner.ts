import { Component, input, output, signal } from '@angular/core';
import type { UiError } from '../api/radar-api';

/** Failure state of a page: what happened, the support code to copy, and a way forward (retry, or sign in again on 401). */
@Component({
  selector: 'app-error-banner',
  template: `
    <div class="alert error banner" role="alert">
      <span class="msg">{{ error().message }}</span>
      @if (error().traceId; as traceId) {
        <span class="trace">
          Código de soporte: <code>{{ traceId }}</code>
          <button type="button" class="btn" (click)="copy(traceId)">
            {{ copied() ? 'Copiado' : 'Copiar código' }}
          </button>
        </span>
      }
      @if (error().status === 401) {
        <button type="button" class="btn" (click)="reload()">Iniciar sesión de nuevo</button>
      } @else if (retryable()) {
        <button type="button" class="btn" (click)="retry.emit()">Reintentar</button>
      }
    </div>
  `,
  styles: `
    .banner {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--space-2) var(--space-3);
    }
    .msg {
      flex: 1 1 18rem;
    }
    .trace {
      display: inline-flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--space-2);
      font-size: 0.8125rem;
    }
  `,
})
export class ErrorBanner {
  readonly error = input.required<UiError>();
  readonly retryable = input(false);
  readonly retry = output<void>();

  protected readonly copied = signal(false);

  protected async copy(traceId: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(traceId);
      this.copied.set(true);
    } catch {
      this.copied.set(false);
    }
  }

  protected reload(): void {
    window.location.reload();
  }
}
