/** Nombre del rol de Radar para la interfaz. */
export function roleLabel(role: 'Admin' | 'Operator' | 'Client' | null): string {
  switch (role) {
    case 'Admin':
      return 'Administrador';
    case 'Operator':
      return 'Operador';
    case 'Client':
      return 'Cliente';
    default:
      return 'Sin rol';
  }
}
