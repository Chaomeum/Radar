/** Tecla modificadora de los atajos con Ctrl (⌘ en Apple). */
export const MOD =
  typeof navigator !== 'undefined' && /Mac|iPhone|iPad/.test(navigator.userAgent) ? '⌘' : 'Ctrl';
