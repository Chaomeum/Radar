import type { DevAuth } from './dev-auth';

export const environment = {
  production: false,
  // Relative to <base href>, so the portal also works under a path such as /radar/.
  apiBaseUrl: new URL('api/v1', document.baseURI).pathname,
  apiDocsUrl: new URL('swagger', document.baseURI).pathname,
  devAuth: {
    application: 'radar-dev-local',
    tenants: [
      { code: 'demo-a', name: 'Cliente demo A' },
      { code: 'demo-b', name: 'Cliente demo B' },
    ],
  } as DevAuth | null,
};
