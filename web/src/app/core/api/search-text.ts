/**
 * Spanish text for what the API reports about a search. The API text is English (it is a contract for any consumer);
 * the portal shows Spanish by the stable `errorCode` and by the known step names and messages of the search timeline.
 */
export const SEARCH_ERROR_MESSAGES: Readonly<Record<string, string>> = {
  Timeout: 'La fuente no respondió a tiempo.',
  SourceUnavailable: 'No se pudo conectar con la fuente.',
  AntiBotChallenge: 'La fuente bloqueó la consulta con una verificación anti-bots.',
  CaptchaRequired: 'La fuente exige resolver un captcha.',
  ConsultantIdentityRequired: 'La fuente exige identificar al consultor.',
  RateLimited: 'La fuente limitó las consultas; se reintentará más tarde.',
  ParseError: 'No se pudo interpretar la respuesta de la fuente.',
  UnsupportedSource: 'Ningún worker atiende esta fuente.',
  WorkerError: 'El worker falló al consultar la fuente.',
  MissingTaxId: 'La fuente busca por documento y no se envió el documento del sujeto.',
  InvalidTaxId: 'El documento del sujeto no es válido para esta fuente.',
  MissingCountry: 'La fuente depende del país y no se indicó el país del sujeto.',
  Expired: 'La búsqueda venció sin recibir respuesta.',
  Cancelled: 'Búsqueda cancelada por el usuario.',
};

/** De quién fue la falla de una llamada (`faultKind`) y qué hacer al respecto. */
export const FAULT_TEXT: Readonly<Record<string, { label: string; hint: string }>> = {
  SourceDown: {
    label: 'Fuente caída',
    hint: 'La fuente rechazó la conexión o respondió con error; espere a que se recupere.',
  },
  Network: {
    label: 'Red',
    hint: 'No se llegó a la fuente (DNS o conexión); revise la red del worker.',
  },
  Tls: {
    label: 'Certificado',
    hint: 'Falló la conexión segura; revise el certificado de la fuente o los certificados del worker.',
  },
  Blocked: {
    label: 'Bloqueo',
    hint: 'La fuente bloqueó o limitó la consulta; revise el ritmo y la identidad del worker.',
  },
  Changed: {
    label: 'Fuente cambió',
    hint: 'La fuente cambió su respuesta o su dirección; hay que adaptar el scraper.',
  },
  Ours: { label: 'Nuestra', hint: 'Falla del worker o de su configuración; no es de la fuente.' },
  Unknown: { label: 'Sin clasificar', hint: 'No hay evidencia suficiente para atribuir la falla.' },
};

const STEP_NAMES: Readonly<Record<string, string>> = {
  Planned: 'Planificada',
  Skipped: 'Omitida',
  'Result reused': 'Resultado reutilizado',
  Queued: 'Encolada',
  'Published to Kafka': 'Publicada en Kafka',
  'Result saved': 'Resultado guardado',
};

const DETAIL_PATTERNS: readonly (readonly [RegExp, (match: RegExpMatchArray) => string])[] = [
  [/^Source (.+) · profile (.+)$/, (m) => `Fuente ${m[1]} · perfil ${m[2]}`],
  [
    /^Taken from a recent search: the source was not queried\.$/,
    () => 'Se tomó de una búsqueda reciente: no se consultó la fuente.',
  ],
  [/^(\d+) attempts(?:: (.+))?$/, (m) => `${m[1]} intentos${m[2] ? `: ${m[2]}` : ''}`],
  [/^Waiting for the outbox relay$/, () => 'Esperando al relay del outbox'],
  [/^Waiting for an answer for (.+)$/, (m) => `Esperando respuesta desde hace ${m[1]}`],
  [/^The worker did not answer in time$/, () => 'El worker no respondió a tiempo'],
  [/^Expired without an answer$/, () => 'Vencida sin respuesta'],
  [/^(\d+) ms(?: · (\d+) attempts)?$/, (m) => `${m[1]} ms${m[2] ? ` · ${m[2]} intentos` : ''}`],
];

/** Message of a failed search: the Spanish text of its `errorCode`, then the server message. */
export function searchErrorText(code: string | null, message: string | null): string {
  return (code ? SEARCH_ERROR_MESSAGES[code] : undefined) ?? message ?? code ?? '';
}

/** Name of a stage of the search timeline in Spanish. */
export function stepName(name: string): string {
  const worker = /^Execution on (.+) worker$/.exec(name);
  return worker ? `Ejecución en worker ${worker[1]}` : (STEP_NAMES[name] ?? name);
}

/** Detail of a stage of the search timeline in Spanish; an error code or an unknown text is shown as is. */
export function stepDetail(detail: string | null): string {
  if (!detail) return '';
  if (detail in SEARCH_ERROR_MESSAGES) return SEARCH_ERROR_MESSAGES[detail];
  for (const [pattern, translate] of DETAIL_PATTERNS) {
    const match = pattern.exec(detail);
    if (match) return translate(match);
  }
  return detail;
}

/** Diagnosis of a search that is taking too long, in Spanish. */
export function diagnosisText(diagnosis: string): string {
  const python =
    /^The message has been waiting on topic (.+) for (.+): the Python worker is not connected \(the local worker only reads Http and Browser\)\. It will be marked as expired after (\d+) min\.$/.exec(
      diagnosis,
    );
  if (python) {
    return `El mensaje espera en el tópico ${python[1]} desde hace ${python[2]}: el worker Python no está conectado (el worker local solo lee Http y Browser). Se marcará como vencida a los ${python[3]} min.`;
  }
  const silent =
    /^No answer for (.+) \(the source allows (\d+) s\)\. Check that the (.+) worker is running and that (.+) has a consumer\. It will be marked as expired after (\d+) min\.$/.exec(
      diagnosis,
    );
  if (silent) {
    return `Sin respuesta desde hace ${silent[1]} (la fuente permite ${silent[2]} s). Revisa que el worker ${silent[3]} esté activo y que ${silent[4]} tenga consumidor. Se marcará como vencida a los ${silent[5]} min.`;
  }
  return diagnosis;
}
