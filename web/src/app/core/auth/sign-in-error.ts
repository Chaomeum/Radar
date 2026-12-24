/** Fallo de inicio de sesión listo para mostrar: nunca incluye tokens ni el fragmento crudo de la URL. */
export interface SignInError {
  message: string;
  /** Código de Entra ID, por ejemplo AADSTS65005. */
  code: string | null;
  /** Correlation ID o Trace ID, para que soporte localice el fallo en Entra ID. */
  traceId: string | null;
}

const GENERIC = 'No se pudo iniciar sesión con EY SSO. Intenta de nuevo.';

const KNOWN: Record<string, string> = {
  AADSTS65005:
    'La aplicación no tiene los permisos de la API configurados en Entra ID. Avisa a un administrador de Radar.',
  AADSTS50011:
    'La dirección de retorno del portal no está registrada en Entra ID. Avisa a un administrador de Radar.',
  AADSTS9002326:
    'La aplicación de Entra ID no está registrada como SPA para este portal. Avisa a un administrador de Radar.',
  AADSTS700054:
    'La aplicación de Entra ID no permite este tipo de inicio de sesión. Avisa a un administrador de Radar.',
  AADSTS500011:
    'Entra ID no encuentra la API de Radar en el directorio. Avisa a un administrador de Radar.',
};

const GUID = '[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}';

/** Extrae solo código y trace id del error de MSAL; el texto original no se muestra. */
export function toSignInError(error: unknown): SignInError {
  const source = error as { errorMessage?: unknown; message?: unknown; correlationId?: unknown };
  const text = [source?.errorMessage, source?.message]
    .filter((part): part is string => typeof part === 'string')
    .join(' ');
  const code = /AADSTS\d+/.exec(text)?.[0] ?? null;
  const fromText = new RegExp(`(?:Correlation|Trace) ID:\\s*(${GUID})`, 'i').exec(text)?.[1];
  const fromError =
    typeof source?.correlationId === 'string' && new RegExp(`^${GUID}$`).test(source.correlationId)
      ? source.correlationId
      : null;
  return {
    message: (code && KNOWN[code]) || GENERIC,
    code,
    traceId: fromText ?? fromError,
  };
}
