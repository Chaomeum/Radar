import contract from '../../../../../contracts/openapi/radar-v1.json';
import { ENDPOINTS } from './integration-page';

describe('tabla de endpoints de la página Integración', () => {
  const paths = (contract as { paths: Record<string, Record<string, unknown>> }).paths;

  it('solo lista rutas que existen en el contrato OpenAPI', () => {
    const stale = ENDPOINTS.filter((e) => !(e.path in paths) || !(e.method.toLowerCase() in paths[e.path])).map((e) => `${e.method} ${e.path}`);
    expect(stale).toEqual([]);
  });

  it('incluye las dos llamadas esenciales', () => {
    const essential = ENDPOINTS.filter((e) => e.essential).map((e) => `${e.method} ${e.path}`);
    expect(essential).toEqual(['POST /api/v1/screenings', 'GET /api/v1/screenings/{id}/results']);
  });
});
