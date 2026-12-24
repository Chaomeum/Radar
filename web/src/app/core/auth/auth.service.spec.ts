import { TestBed } from '@angular/core/testing';
import { InteractionRequiredAuthError } from '@azure/msal-browser';
import { environment } from '../../../environments/environment';
import { AuthService } from './auth.service';
import { toSignInError } from './sign-in-error';

const TRACE = '0a1b2c3d-1111-2222-3333-444455556666';
const AADSTS =
  `AADSTS65005: The application needs access to a service. Trace ID: ${TRACE} ` +
  'Correlation ID: 9f8e7d6c-1111-2222-3333-444455556666 Timestamp: 2026-01-01 00:00:00Z';

interface FakeMsal {
  initialize: ReturnType<typeof vi.fn>;
  handleRedirectPromise: ReturnType<typeof vi.fn>;
  getAllAccounts: ReturnType<typeof vi.fn>;
  setActiveAccount: ReturnType<typeof vi.fn>;
  loginRedirect: ReturnType<typeof vi.fn>;
  acquireTokenSilent: ReturnType<typeof vi.fn>;
  acquireTokenRedirect: ReturnType<typeof vi.fn>;
  logoutRedirect: ReturnType<typeof vi.fn>;
  getActiveAccount: ReturnType<typeof vi.fn>;
}

function fakeMsal(overrides: Partial<FakeMsal> = {}): FakeMsal {
  return {
    initialize: vi.fn().mockResolvedValue(undefined),
    handleRedirectPromise: vi.fn().mockResolvedValue(null),
    getAllAccounts: vi.fn().mockReturnValue([]),
    setActiveAccount: vi.fn(),
    loginRedirect: vi.fn().mockResolvedValue(undefined),
    acquireTokenSilent: vi.fn().mockResolvedValue({ accessToken: 'token' }),
    acquireTokenRedirect: vi.fn().mockResolvedValue(undefined),
    logoutRedirect: vi.fn().mockResolvedValue(undefined),
    getActiveAccount: vi.fn().mockReturnValue({ username: 'a' }),
    ...overrides,
  };
}

function serve(
  msal: FakeMsal,
  config: unknown,
  me: { status: number; body?: unknown } = { status: 200, body: {} },
) {
  vi.stubGlobal(
    'fetch',
    vi.fn(async (url: URL | string) =>
      String(url).includes('config.json')
        ? { ok: true, json: async () => config }
        : { ok: me.status < 300, status: me.status, json: async () => me.body },
    ),
  );
  const service = TestBed.inject(AuthService);
  (service as unknown as { createMsal: unknown }).createMsal = () => msal;
  return service;
}

const CONFIG = { clientId: 'client', tenantId: 'tenant', apiScope: 'api://client/access_as_user' };

describe('AuthService', () => {
  const devAuth = environment.devAuth;

  beforeEach(() => {
    environment.devAuth = null;
  });

  afterEach(() => {
    environment.devAuth = devAuth;
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('sin cuenta muestra el login y no redirige hasta pulsar el botón', async () => {
    const msal = fakeMsal();
    const service = serve(msal, CONFIG);

    await service.init();

    expect(service.needsLogin()).toBe(true);
    expect(msal.loginRedirect).not.toHaveBeenCalled();

    await service.signIn();
    expect(msal.loginRedirect).toHaveBeenCalledWith(
      expect.objectContaining({ redirectStartPage: window.location.href }),
    );
  });

  it('si handleRedirectPromise falla con AADSTS, init no rechaza y muestra el código y el trace id', async () => {
    const msal = fakeMsal({
      handleRedirectPromise: vi.fn().mockRejectedValue({ errorMessage: AADSTS }),
    });
    const service = serve(msal, CONFIG);

    await expect(service.init()).resolves.toBeUndefined();

    expect(service.needsLogin()).toBe(false);
    expect(service.signInError()).toEqual(
      expect.objectContaining({ code: 'AADSTS65005', traceId: TRACE }),
    );
    expect(JSON.stringify(service.signInError())).not.toContain('Timestamp');

    await service.signIn();
    expect(service.signInError()).toBeNull();
    expect(msal.loginRedirect).toHaveBeenCalledTimes(1);
  });

  it('un fallo inesperado al arrancar tampoco rechaza', async () => {
    const msal = fakeMsal({ initialize: vi.fn().mockRejectedValue(new Error('boom')) });
    const service = serve(msal, CONFIG);

    await expect(service.init()).resolves.toBeUndefined();
    expect(service.signInError()?.code).toBeNull();
  });

  it('si loginRedirect falla, muestra el error de inicio de sesión', async () => {
    const msal = fakeMsal({ loginRedirect: vi.fn().mockRejectedValue({ errorMessage: AADSTS }) });
    const service = serve(msal, CONFIG);
    await service.init();

    await service.signIn();

    expect(service.signInError()?.code).toBe('AADSTS65005');
  });

  it('si acquireTokenRedirect falla, muestra el error de inicio de sesión', async () => {
    const msal = fakeMsal({
      getAllAccounts: vi.fn().mockReturnValue([{ username: 'a' }]),
      acquireTokenSilent: vi
        .fn()
        .mockRejectedValue(new InteractionRequiredAuthError('interaction_required', 'cid')),
      acquireTokenRedirect: vi.fn().mockRejectedValue({ errorMessage: AADSTS }),
    });
    const service = serve(msal, CONFIG);

    await expect(service.init()).resolves.toBeUndefined();

    expect(service.signInError()?.code).toBe('AADSTS65005');
  });

  it('/me con 403 muestra acceso denegado', async () => {
    const msal = fakeMsal({ getAllAccounts: vi.fn().mockReturnValue([{ username: 'a' }]) });
    const service = serve(msal, CONFIG, { status: 403 });

    await service.init();

    expect(service.denied()).toBe(true);
    expect(service.needsLogin()).toBe(false);
    expect(service.signInError()).toBeNull();
  });

  it('sin apiScope envía el ID token a la API y lo renueva si está por caducar', async () => {
    const now = Math.floor(Date.now() / 1000);
    const idTokens = vi
      .fn()
      .mockResolvedValueOnce({
        accessToken: 'graph',
        idToken: 'id-1',
        idTokenClaims: { exp: now + 3600 },
      })
      .mockResolvedValueOnce({
        accessToken: 'graph',
        idToken: 'id-old',
        idTokenClaims: { exp: now + 60 },
      })
      .mockResolvedValueOnce({
        accessToken: 'graph',
        idToken: 'id-2',
        idTokenClaims: { exp: now + 3600 },
      });
    const acquireTokenSilent = vi.fn((request: { scopes: string[] }) =>
      request.scopes.includes('User.Read')
        ? Promise.reject(new Error('sin foto'))
        : idTokens(request),
    );
    const msal = fakeMsal({
      getAllAccounts: vi.fn().mockReturnValue([{ username: 'a' }]),
      acquireTokenSilent,
    });
    const service = serve(msal, { ...CONFIG, apiScope: '' });

    await service.init();

    expect(service.me()).not.toBeNull();
    expect(idTokens).toHaveBeenNthCalledWith(1, {
      scopes: ['openid', 'profile', 'email'],
    });
    expect(await service.token()).toBe('id-2');
    expect(idTokens).toHaveBeenLastCalledWith({
      scopes: ['openid', 'profile', 'email'],
      forceRefresh: true,
    });
  });

  it('con SSO muestra la foto de perfil de Entra', async () => {
    const msal = fakeMsal({ getAllAccounts: vi.fn().mockReturnValue([{ username: 'a' }]) });
    const service = serve(msal, CONFIG);
    const api = globalThis.fetch as (url: URL | string, init?: RequestInit) => Promise<unknown>;
    const photo = new Blob(['png'], { type: 'image/png' });
    vi.stubGlobal(
      'fetch',
      vi.fn(async (url: URL | string, init?: RequestInit) =>
        String(url).startsWith('https://graph.microsoft.com/')
          ? { ok: true, status: 200, blob: async () => photo }
          : api(url, init),
      ),
    );
    vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:foto');

    await service.init();

    await vi.waitFor(() => expect(service.photo()).toBe('blob:foto'));
    expect(msal.acquireTokenSilent).toHaveBeenCalledWith({ scopes: ['User.Read'] });
    expect(URL.createObjectURL).toHaveBeenCalledWith(photo);
  });

  it('sin permiso para la foto se quedan las iniciales y no se pide interacción', async () => {
    const acquireTokenSilent = vi.fn((request: { scopes: string[] }) =>
      request.scopes.includes('User.Read')
        ? Promise.reject(new InteractionRequiredAuthError('consent_required', 'cid'))
        : Promise.resolve({ accessToken: 'token' }),
    );
    const msal = fakeMsal({
      getAllAccounts: vi.fn().mockReturnValue([{ username: 'a' }]),
      acquireTokenSilent,
    });
    const service = serve(msal, CONFIG);

    await service.init();

    await vi.waitFor(() =>
      expect(acquireTokenSilent).toHaveBeenCalledWith({ scopes: ['User.Read'] }),
    );
    await Promise.resolve();
    expect(service.photo()).toBeNull();
    expect(msal.acquireTokenRedirect).not.toHaveBeenCalled();
    expect(service.signInError()).toBeNull();
  });

  it('sin config.json válido muestra «sin configurar»', async () => {
    const service = serve(fakeMsal(), {});

    await service.init();

    expect(service.error()).toContain('no tiene configurado');
    expect(service.needsLogin()).toBe(false);
  });

  it('con devAuth no hay login', async () => {
    environment.devAuth = { application: 'x', tenants: [] };
    const msal = fakeMsal();
    const service = serve(msal, CONFIG);

    await service.init();

    expect(msal.initialize).not.toHaveBeenCalled();
    expect(service.needsLogin()).toBe(false);
    expect(service.signInError()).toBeNull();
  });
});

describe('AuthService.logout', () => {
  const devAuth = environment.devAuth;

  afterEach(() => {
    environment.devAuth = devAuth;
    sessionStorage.clear();
    localStorage.clear();
    vi.unstubAllGlobals();
  });

  it('en desarrollo limpia el estado, marca la sesión cerrada y no recarga', () => {
    environment.devAuth = { application: 'x', tenants: [] };
    localStorage.setItem('radar.tenant', 'demo-a');
    localStorage.setItem('radar.project', 'x');
    sessionStorage.setItem('radar.picked', '1');
    const service = TestBed.inject(AuthService);
    service.me.set({ role: 'Client' } as never);

    service.logout();

    expect(service.me()).toBeNull();
    expect(service.devSignedOut()).toBe(true);
    expect(sessionStorage.getItem('radar.signedOut')).toBe('1');
    expect(localStorage.getItem('radar.tenant')).toBeNull();
    expect(localStorage.getItem('radar.project')).toBeNull();
    expect(sessionStorage.getItem('radar.picked')).toBeNull();
  });

  it('con SSO cierra la sesión de Entra y vuelve al portal', async () => {
    environment.devAuth = null;
    const msal = fakeMsal({ getAllAccounts: vi.fn().mockReturnValue([{ username: 'a' }]) });
    const service = serve(msal, CONFIG);
    await service.init();

    service.logout();

    expect(msal.logoutRedirect).toHaveBeenCalledWith(
      expect.objectContaining({ postLogoutRedirectUri: new URL(document.baseURI).href }),
    );
    expect(service.me()).toBeNull();
  });

  it('en desarrollo, tras cerrar sesión init no carga al usuario', async () => {
    environment.devAuth = { application: 'x', tenants: [] };
    sessionStorage.setItem('radar.signedOut', '1');
    const fetchSpy = vi.fn();
    vi.stubGlobal('fetch', fetchSpy);

    await TestBed.inject(AuthService).init();

    expect(fetchSpy).not.toHaveBeenCalled();
  });
});

describe('toSignInError', () => {
  it('usa un mensaje genérico y no filtra el texto original sin código conocido', () => {
    const result = toSignInError(new Error('access_token=secreto#error=x'));
    expect(result.code).toBeNull();
    expect(result.message).not.toContain('secreto');
  });
});
