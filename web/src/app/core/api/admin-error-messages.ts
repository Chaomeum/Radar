import { ERROR_MESSAGES } from './radar-api';

/**
 * Textos de los `code` que solo pueden aparecer en las pantallas de administración. Se registran al importar este
 * archivo (efecto lateral) desde esas pantallas, que son perezosas, para no engordar el paquete inicial.
 */
Object.assign(ERROR_MESSAGES, {
  SOURCE_IN_USE: 'La fuente ya tiene búsquedas; deshabilítala en lugar de eliminarla.',
  OUTBOX_MESSAGE_NOT_FOUND: 'No existe un mensaje apartado con ese id.',
  SOURCE_ENDPOINT_NOT_FOUND: 'La fuente no tiene esa dirección.',
  SOURCE_ENDPOINT_NO_DEFAULT:
    'Esa dirección se agregó después de crear la fuente y no tiene valor por defecto.',
  API_KEY_ROLE_NOT_ALLOWED:
    'Elige al menos un rol permitido para la clave: Screenings.Create, Screenings.Read o Sources.Select.',
  API_KEY_LIMIT_REACHED:
    'La aplicación ya tiene 2 claves activas. Revoca una antes de emitir otra.',
  API_KEY_NOT_FOUND: 'La clave no existe en esta aplicación.',
  API_KEY_NOT_ALLOWED:
    'Esta operación no está abierta a claves de API. Usa el portal o un token de usuario.',
  APPLICATION_COLOR_INVALID: 'Elige uno de los colores de la paleta.',
  TENANT_LOGO_INVALID: 'Elige una imagen para el logo.',
  TENANT_LOGO_TOO_LARGE: 'El logo pesa más de 256 KB. Usa una imagen más liviana.',
  TENANT_LOGO_UNSUPPORTED: 'El logo debe ser una imagen PNG, JPEG o WebP.',
  TENANT_LOGO_NOT_FOUND: 'El cliente no tiene logo.',
  SUBJECT_TYPE_ALIAS_INVALID: 'El alias no es válido.',
  SUBJECT_TYPE_ALIAS_NOT_FOUND: 'El alias no existe.',
  SUBJECT_TYPE_ALIAS_EXISTS: 'Ese alias ya existe.',
});
