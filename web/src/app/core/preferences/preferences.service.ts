import { DestroyRef, Injectable, computed, effect, inject, signal } from '@angular/core';

export type ThemePreference = 'system' | 'light' | 'dark';

/** Claves de `localStorage`; `public/theme-init.js` lee la del tema antes del primer pintado. */
export const THEME_KEY = 'radar.theme';
export const RAIL_KEY = 'radar.sidebar';
export const REMEMBER_CONTEXT_KEY = 'radar.context.remember';

const DARK_QUERY = '(prefers-color-scheme: dark)';
const THEMES: readonly ThemePreference[] = ['system', 'light', 'dark'];

/** Preferencias personales del portal. Viven en este navegador: no hay API de preferencias por usuario. */
@Injectable({ providedIn: 'root' })
export class PreferencesService {
  readonly theme = signal<ThemePreference>(storedTheme());
  /** Barra lateral reducida a iconos en escritorio. */
  readonly rail = signal(localStorage.getItem(RAIL_KEY) === 'collapsed');
  /** Personal de EY: al abrir Radar entra directo al último cliente en vez de elegir cada vez. */
  readonly rememberContext = signal(localStorage.getItem(REMEMBER_CONTEXT_KEY) === '1');

  private readonly systemDark = signal(false);
  readonly resolvedTheme = computed(() =>
    this.theme() === 'system' ? (this.systemDark() ? 'dark' : 'light') : this.theme(),
  );

  constructor() {
    const query = typeof matchMedia === 'function' ? matchMedia(DARK_QUERY) : null;
    if (query) {
      this.systemDark.set(query.matches);
      const onChange = (event: MediaQueryListEvent) => this.systemDark.set(event.matches);
      query.addEventListener('change', onChange);
      inject(DestroyRef).onDestroy(() => query.removeEventListener('change', onChange));
    }
    effect(() => {
      document.documentElement.dataset['theme'] = this.resolvedTheme();
    });
  }

  setTheme(theme: ThemePreference): void {
    this.theme.set(theme);
    localStorage.setItem(THEME_KEY, theme);
  }

  setRail(collapsed: boolean): void {
    this.rail.set(collapsed);
    localStorage.setItem(RAIL_KEY, collapsed ? 'collapsed' : 'expanded');
  }

  setRememberContext(remember: boolean): void {
    this.rememberContext.set(remember);
    if (remember) {
      localStorage.setItem(REMEMBER_CONTEXT_KEY, '1');
    } else {
      localStorage.removeItem(REMEMBER_CONTEXT_KEY);
    }
  }
}

function storedTheme(): ThemePreference {
  const stored = localStorage.getItem(THEME_KEY) as ThemePreference | null;
  return stored && THEMES.includes(stored) ? stored : 'system';
}
