import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { AuthService } from '../../core/auth/auth.service';
import { roleLabel } from '../../core/auth/role-label';
import {
  PreferencesService,
  type ThemePreference,
} from '../../core/preferences/preferences.service';
import { ShortcutList } from '../../core/ui/shortcut-list';
import { Switch } from '../../shared/ui/switch';

/** Preferencias personales del portal. Se aplican al cambiarlas y viven en este navegador. */
@Component({
  selector: 'app-settings-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [ShortcutList, Switch],
  templateUrl: './settings-page.html',
  styleUrl: './settings-page.scss',
})
export class SettingsPage {
  protected readonly auth = inject(AuthService);
  protected readonly prefs = inject(PreferencesService);

  protected readonly themes: readonly { value: ThemePreference; label: string }[] = [
    { value: 'system', label: 'Sistema' },
    { value: 'light', label: 'Claro' },
    { value: 'dark', label: 'Oscuro' },
  ];
  protected readonly role = computed(() => roleLabel(this.auth.me()?.role ?? null));
  /** El cliente siempre entra a lo suyo; elegir contexto es cosa del personal de EY. */
  protected readonly choosesContext = computed(() => !this.auth.isClient());
}
