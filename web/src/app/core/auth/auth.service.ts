import { Injectable, computed, signal } from '@angular/core';
import { InteractionRequiredAuthError, PublicClientApplication } from '@azure/msal-browser';
import { toSignInError, type SignInError } from './sign-in-error';
import { environment } from '../../../environments/environment';
import { DEV_PERSONAS } from '../../../environments/dev-auth';
import type { EntraConfig, Me } from '../../entities/auth.models';

const PERSONA_KEY = 'radar.persona';
const SIGNED_OUT_KEY = 'radar.signedOut';

const ID_TOKEN_MIN_LIFETIME_MS = 5 * 60 * 1000;
const GRAPH_USER_READ = 'User.Read';
const GRAPH_PHOTO = 'https://graph.microsoft.com/v1.0/me/photos/96x96/$value';

/**
 * Inicio de sesión con Entra ID (SSO de EY): authorization code + PKCE con MSAL. La API valida el token y busca al usuario
 * en su tabla de usuarios; quien no fue invitado recibe 403 y ve la pantalla de acceso denegado.
 * En desarrollo (devAuth) no hay login.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  readonly enabled = signal(false);
  readonly me = signal<Me | null>(null);
  readonly denied = signal(false);
  readonly error = signal<string | null>(null);
  /** No hay cuenta: se muestra la pantalla de login y no se redirige hasta que el usuario pulse el botón. */
  readonly needsLogin = signal(false);
  readonly signInError = signal<SignInError | null>(null);
  readonly isAdmin = computed(() => this.me()?.role === 'Admin');
  /** Usuario de un cliente: ve solo sus datos y ninguna sección de administración. */
  readonly isClient = computed(() => this.me()?.role === 'Client');
  /** Operador de EY: elige las fuentes de un cliente, pero no administra usuarios, clientes ni el catálogo. */
  readonly isOperator = computed(() => this.me()?.role === 'Operator');
  /** Persona de desarrollo activa (solo con devAuth); viaja en X-Radar-User. */
  readonly persona = signal<string>(this.storedPersona());
  /** En desarrollo, el usuario cerró sesión: se muestra la pantalla de identidades en lugar del portal. */
  readonly devSignedOut = signal(sessionStorage.getItem(SIGNED_OUT_KEY) === '1');
  /** URL (blob:) de la foto de perfil de Entra; null mientras no haya foto o en desarrollo. */
  readonly photo = signal<string | null>(null);

  private msal: PublicClientApplication | null = null;
  private scopes: string[] = [];
  /**
   * Sin apiScope, la API recibe el ID token del usuario en lugar de un access token.
   * shortcut: la app registration aún no expone un scope; cuando lo haga, se configura RADAR_ENTRA_API_SCOPE y se deja de usar.
   */
  private useIdToken = false;

  /** Nunca rechaza: todo fallo termina en login, error de inicio de sesión, acceso denegado o «sin configurar». */
  async init(): Promise<void> {
    if (environment.devAuth) {
      if (!this.devSignedOut()) {
        await this.loadDevMe();
      }
      return;
    }
    try {
      await this.start();
    } catch (error) {
      this.fail(error);
    }
  }

  /** Inicia (o reintenta) el login en Entra ID; el deep link abierto se restaura al volver. */
  async signIn(): Promise<void> {
    if (!this.msal) {
      window.location.reload();
      return;
    }
    this.signInError.set(null);
    try {
      await this.msal.loginRedirect({ scopes: this.scopes, redirectStartPage: this.returnUrl() });
    } catch (error) {
      this.fail(error);
    }
  }

  async token(): Promise<string> {
    const msal = this.msal;
    if (!msal) {
      throw new Error('Sin sesión.');
    }
    try {
      const result = await msal.acquireTokenSilent({ scopes: this.scopes });
      if (!this.useIdToken) {
        return result.accessToken;
      }
      const expiresAt = ((result.idTokenClaims as { exp?: number }).exp ?? 0) * 1000;
      return expiresAt - Date.now() > ID_TOKEN_MIN_LIFETIME_MS
        ? result.idToken
        : (await msal.acquireTokenSilent({ scopes: this.scopes, forceRefresh: true })).idToken;
    } catch (error) {
      try {
        if (error instanceof InteractionRequiredAuthError) {
          await msal.acquireTokenRedirect({ scopes: this.scopes });
        }
      } catch (redirectError) {
        this.fail(redirectError);
        throw redirectError;
      }
      this.fail(error);
      throw error;
    }
  }

  protected createMsal(config: EntraConfig): PublicClientApplication {
    return new PublicClientApplication({
      auth: {
        clientId: config.clientId,
        authority: `https://login.microsoftonline.com/${config.tenantId}`,
        redirectUri: this.baseUrl(),
        postLogoutRedirectUri: this.baseUrl(),
      },
      cache: { cacheLocation: 'sessionStorage' },
    });
  }

  private async start(): Promise<void> {
    const config = await this.loadConfig();
    if (!config) {
      this.error.set(
        'Radar no tiene configurado el inicio de sesión (config.json). Avisa al equipo de Radar para que lo configure.',
      );
      return;
    }
    this.useIdToken = !config.apiScope;
    this.scopes = this.useIdToken ? ['openid', 'profile', 'email'] : [config.apiScope];
    const msal = this.createMsal(config);
    this.msal = msal;
    await msal.initialize();
    const result = await msal.handleRedirectPromise();
    const account = result?.account ?? msal.getAllAccounts()[0];
    if (!account) {
      this.needsLogin.set(true);
      return;
    }
    msal.setActiveAccount(account);
    this.enabled.set(true);
    await this.loadMe();
  }

  private fail(error: unknown): void {
    if (error instanceof InteractionRequiredAuthError && !this.signInError()) {
      return;
    }
    this.signInError.set(toSignInError(error));
    this.needsLogin.set(false);
    // El fragmento de la URL puede traer el error crudo de Entra: se quita para no mostrarlo ni reprocesarlo.
    if (window.location.hash) {
      history.replaceState(null, '', window.location.pathname + window.location.search);
    }
  }

  private returnUrl(): string {
    return window.location.href;
  }

  /** Cambia de persona de desarrollo y recarga el portal para empezar de cero con esa identidad. */
  switchPersona(email: string): void {
    this.clearSessionState();
    sessionStorage.removeItem(SIGNED_OUT_KEY);
    localStorage.setItem(PERSONA_KEY, email);
    window.location.assign(new URL(document.baseURI).href);
  }

  /** Cierra la sesión: en desarrollo vuelve a la pantalla de identidades; con SSO sale de Entra y regresa al portal. */
  logout(): void {
    this.clearSessionState();
    this.me.set(null);
    if (environment.devAuth) {
      sessionStorage.setItem(SIGNED_OUT_KEY, '1');
      this.devSignedOut.set(true);
      return;
    }
    if (!this.msal) {
      window.location.reload();
      return;
    }
    void this.msal.logoutRedirect({
      account: this.msal.getActiveAccount() ?? undefined,
      postLogoutRedirectUri: this.baseUrl(),
    });
  }

  private clearSessionState(): void {
    localStorage.removeItem('radar.tenant');
    localStorage.removeItem('radar.project');
    sessionStorage.removeItem('radar.picked');
  }

  private storedPersona(): string {
    const stored = localStorage.getItem(PERSONA_KEY);
    return DEV_PERSONAS.some((p) => p.email === stored) ? stored! : DEV_PERSONAS[0].email;
  }

  private async loadDevMe(): Promise<void> {
    try {
      const response = await fetch(`${environment.apiBaseUrl}/me`, {
        headers: { 'X-Radar-User': this.persona() },
      });
      if (response.ok) {
        this.me.set((await response.json()) as Me);
      }
    } catch {
      // Sin /me, el portal sigue como administrador de desarrollo.
    }
  }

  private async loadMe(): Promise<void> {
    try {
      const response = await fetch(`${environment.apiBaseUrl}/me`, {
        headers: { Authorization: `Bearer ${await this.token()}` },
      });
      if (response.status === 403) {
        this.denied.set(true);
      } else if (response.ok) {
        this.me.set((await response.json()) as Me);
        void this.loadPhoto();
      } else {
        this.error.set('No se pudo verificar tu acceso a Radar. Intenta de nuevo.');
      }
    } catch {
      this.error.set('No se pudo verificar tu acceso a Radar. Intenta de nuevo.');
    }
  }

  /**
   * Foto de perfil de la cuenta de Entra (Microsoft Graph, permiso User.Read). Es solo adorno: nunca pide interacción
   * y ante cualquier fallo (sin foto, sin consentimiento, red) el avatar sigue con las iniciales.
   */
  private async loadPhoto(): Promise<void> {
    try {
      const { accessToken } = await this.msal!.acquireTokenSilent({ scopes: [GRAPH_USER_READ] });
      const response = await fetch(GRAPH_PHOTO, {
        headers: { Authorization: `Bearer ${accessToken}` },
      });
      if (response.ok) {
        this.photo.set(URL.createObjectURL(await response.blob()));
      }
    } catch {
      // Sin foto: se muestran las iniciales.
    }
  }

  private baseUrl(): string {
    return new URL(document.baseURI).href;
  }

  private async loadConfig(): Promise<EntraConfig | null> {
    try {
      const response = await fetch(new URL('config.json', document.baseURI));
      const config = (await response.json()) as Partial<EntraConfig>;
      return config.clientId && config.tenantId
        ? { ...(config as EntraConfig), apiScope: config.apiScope ?? '' }
        : null;
    } catch {
      return null;
    }
  }
}
