import { HttpErrorResponse } from '@angular/common/http';
import { isPermanentError, uiError } from './radar-api';

const http = (status: number, body: unknown = null) => new HttpErrorResponse({ status, error: body });

describe('uiError', () => {
  it('extrae el código de soporte (traceId) del cuerpo del error', () => {
    const error = uiError(http(500, { traceId: 'abc-123' }));

    expect(error.status).toBe(500);
    expect(error.traceId).toBe('abc-123');
  });

  it('sin traceId o sin respuesta HTTP no inventa código', () => {
    expect(uiError(http(404)).traceId).toBeNull();
    expect(uiError(new Error('x'))).toMatchObject({ status: null, traceId: null });
  });

  it('mensajes claros para 429 y sin conexión', () => {
    expect(uiError(http(429)).message).toMatch(/demasiad|intenta/i);
    expect(uiError(http(0)).message).toMatch(/conectar/i);
  });

  it('solo los 4xx distintos de 408 y 429 son permanentes', () => {
    expect([400, 401, 403, 404, 409].every((s) => isPermanentError(http(s)))).toBe(true);
    expect([408, 429, 500, 503, 0].some((s) => isPermanentError(http(s)))).toBe(false);
  });
});