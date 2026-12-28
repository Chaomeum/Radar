import { Component, computed, input } from '@angular/core';

const UUID = /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i;

export function describeReference(reference: string | null, application: string) {
  const value = reference?.trim();
  if (!value) return null;
  if (value.startsWith('supplier:') && UUID.test(value.slice(9))) {
    return {
      label: 'Tercero de la cartera',
      detail:
        'Identifica al tercero registrado en la cartera del cliente. Varias búsquedas del mismo tercero pueden compartir esta referencia.',
    };
  }
  return {
    label: UUID.test(value) || value.length > 28 ? 'Referencia externa' : value,
    detail:
      'Referencia enviada por ' +
      application +
      ' para vincular esta búsqueda con su registro de origen.',
  };
}

@Component({
  selector: 'app-execution-reference',
  template: `
    @if (info(); as ref) {
      <details>
        <summary>{{ ref.label }}</summary>
        <p>{{ ref.detail }}</p>
        <code>{{ reference() }}</code>
      </details>
    } @else {
      <span class="muted">Sin referencia</span>
    }
  `,
  styles: `
    details {
      max-width: 16rem;
      white-space: normal;
      overflow-wrap: anywhere;
    }
    summary {
      cursor: pointer;
      font-weight: 600;
    }
    p {
      margin: var(--space-2) 0;
    }
    code {
      white-space: pre-wrap;
      user-select: all;
    }
  `,
})
export class ExecutionReference {
  readonly reference = input.required<string | null>();
  readonly application = input.required<string>();
  protected readonly info = computed(() => describeReference(this.reference(), this.application()));
}
