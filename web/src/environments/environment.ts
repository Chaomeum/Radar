import type { DevAuth } from './dev-auth';

export const environment = {
  production: true,
  // Relative to <base href>, so the portal also works under a path such as /radar/.
  apiBaseUrl: new URL('api/v1', document.baseURI).pathname,
  // Swagger UI is served by the API and proxied by nginx, so it resolves under any <base href>.
  apiDocsUrl: new URL('swagger', document.baseURI).pathname,
  devAuth: null as DevAuth | null,
};
