/* Radar · portal v2 prototype: synthetic demo data, icons and the guilloche seal generator. */
'use strict';

const COVERS = ['navy', 'burgundy', 'forest', 'plum', 'teal', 'umber'];

const POOL = [
  'Aenza', 'Copeinca', 'Minera Andina', 'Banco del Sur', 'Agro Pacífico', 'Constructora Cordillera',
  'Pesquera Humboldt', 'Energía Altiplano', 'Farmacéutica Inti', 'Logística Callao', 'Textil Arequipa',
  'Cementos del Norte', 'Retail Miraflores', 'Seguros Amazonía', 'Telecom Andes', 'Inmobiliaria Costa Verde',
  'Hidro Urubamba', 'Petro Talara', 'Alimentos Chavín', 'Vidrios Nazca', 'Naviera Paita', 'Química Ica',
  'Cobre Moquegua', 'Turismo Cusco', 'Lácteos Cajamarca', 'Aerolínea Cóndor', 'Fintech Sol', 'Grupo Ucayali',
  'Papelera Rímac', 'Cliente ABC',
];

const slug = (s) =>
  s
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/(^-|-$)/g, '');

/** Takes `count` clients from the pool starting at `from`, wrapping around. */
const take = (from, count) =>
  Array.from({ length: count }, (_, i) => {
    const name = POOL[(from + i) % POOL.length];
    return { code: slug(name), name };
  });

const APPS = [
  { id: 'ihub-ai', name: 'iHub AI', clients: take(0, 26) },
  { id: 'integrity-plus', name: 'Integrity+', clients: [{ code: 'cliente-abc', name: 'Cliente ABC' }, ...take(0, 8)] },
  { id: 'forensic-hub', name: 'Forensic Hub', clients: [] },
  { id: 'radar-interno', name: 'Radar interno', clients: [{ code: 'perf-baseline', name: 'Prueba de carga (WP-29)' }] },
  { id: 'due-diligence-desk', name: 'Due Diligence Desk', clients: take(4, 14) },
  { id: 'compliance-studio', name: 'Compliance Studio', clients: take(10, 9) },
  { id: 'third-party-watch', name: 'Third-Party Watch', clients: take(14, 17) },
  { id: 'sanciones-express', name: 'Sanciones Express', clients: take(20, 6) },
  { id: 'auditoria-continua', name: 'Auditoría Continua', clients: take(6, 11) },
  { id: 'riesgo-proveedores', name: 'Riesgo Proveedores', clients: take(17, 12) },
  { id: 'spots', name: 'Spots', clients: take(24, 4) },
  { id: 'interno', name: 'Interno', clients: [] },
].map((a, i) => ({ ...a, cover: COVERS[i % COVERS.length] }));

const PERSONAS = {
  admin: { name: 'Ana Torres', email: 'ana.torres@ejemplo.com', role: 'Administrador', kind: 'ey', admin: true },
  operator: { name: 'Luis Rojas', email: 'luis.rojas@ejemplo.com', role: 'Operador', kind: 'ey', admin: false },
  client: {
    name: 'Carla Méndez',
    email: 'carla.mendez@cliente-abc.ejemplo',
    role: 'Cliente',
    kind: 'client',
    admin: false,
    tenants: [
      ['integrity-plus', 'cliente-abc'],
      ['integrity-plus', 'aenza'],
    ],
  },
};

const ICONS = {
  kUp: 'M12 19V5m-6 6 6-6 6 6',
  kDown: 'M12 5v14m-6-6 6 6 6-6',
  kLeft: 'M19 12H5m6-6-6 6 6 6',
  kRight: 'M5 12h14m-6-6 6 6-6 6',
  home: 'm3 11 9-8 9 8M5 10v10h14V10',
  third: 'M3 7l9-4 9 4-9 4-9-4Zm0 5 9 4 9-4M3 17l9 4 9-4',
  search: 'M11 4a7 7 0 1 0 0 14 7 7 0 0 0 0-14Zm9 16-4-4',
  results: 'M12 7v5l3 2m6-2a9 9 0 1 1-18 0 9 9 0 0 1 18 0Z',
  monitor: 'M3 12h4l3-8 4 16 3-8h4',
  bell: 'M6 9a6 6 0 1 1 12 0c0 6 2 7 2 7H4s2-1 2-7Zm4 10a2 2 0 0 0 4 0',
  boards: 'M4 20V10m6 10V4m6 16v-7m4 7H2',
  sources:
    'M4 6c0-1.7 3.6-3 8-3s8 1.3 8 3-3.6 3-8 3-8-1.3-8-3Zm0 0v6c0 1.7 3.6 3 8 3s8-1.3 8-3V6M4 12v6c0 1.7 3.6 3 8 3s8-1.3 8-3v-6',
  runs: 'M4 6h16M4 12h16M4 18h10',
  clients:
    'M16 20v-2a4 4 0 0 0-4-4H7a4 4 0 0 0-4 4v2m13-9a3 3 0 1 0 0-6m5 15v-2a4 4 0 0 0-3-3.9M9.5 11a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7Z',
  apps: 'M4 4h7v7H4zm9 0h7v7h-7zM4 13h7v7H4zm9 0h7v7h-7z',
  integration: 'm8 8-4 4 4 4m8-8 4 4-4 4m-3-11-2 14',
  users: 'M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8Zm-7 8a7 7 0 0 1 14 0',
  gear: 'M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6Zm7.4-3a7.4 7.4 0 0 0-.1-1.2l2-1.6-2-3.4-2.4 1a7.5 7.5 0 0 0-2-1.2L14.5 3h-5l-.4 2.6a7.5 7.5 0 0 0-2 1.2l-2.4-1-2 3.4 2 1.6a7.4 7.4 0 0 0 0 2.4l-2 1.6 2 3.4 2.4-1a7.5 7.5 0 0 0 2 1.2l.4 2.6h5l.4-2.6a7.5 7.5 0 0 0 2-1.2l2.4 1 2-3.4-2-1.6c.1-.4.1-.8.1-1.2Z',
  chevDown: 'm7 10 5 5 5-5',
  chevRight: 'm10 7 5 5-5 5',
  chevUpDown: 'm8 9 4-4 4 4M8 15l4 4 4-4',
  check: 'm5 12 5 5 9-10',
  x: 'M6 6l12 12M18 6 6 18',
  archive: 'M4 5h16v4H4zm1 4v10h14V9M10 13h4',
  comment: 'M5 5h14a1 1 0 0 1 1 1v10a1 1 0 0 1-1 1h-8l-5 4v-4H5a1 1 0 0 1-1-1V6a1 1 0 0 1 1-1Z',
  help: 'M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18Zm-2.5-11.5a2.5 2.5 0 1 1 3.5 2.3c-.6.3-1 .9-1 1.6V14m0 3h.01',
  keyboard: 'M3 7h18v10H3zm4 3h.01M11 10h.01M15 10h.01M7 14h10',
  logout: 'M15 4h4a1 1 0 0 1 1 1v14a1 1 0 0 1-1 1h-4M10 16l-4-4 4-4M6 12h10',
  monitorScreen: 'M3 5h18v11H3zm6 15h6m-3-4v4',
  sun: 'M12 16a4 4 0 1 0 0-8 4 4 0 0 0 0 8Zm0-14v2m0 16v2M4.9 4.9l1.4 1.4m11.4 11.4 1.4 1.4M2 12h2m16 0h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4',
  moon: 'M20 14.5A8 8 0 0 1 9.5 4 8 8 0 1 0 20 14.5Z',
  mail: 'M4 6h16v12H4zm0 0 8 7 8-7',
  info: 'M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18Zm0-10v6m0-9h.01',
  filter: 'M4 5h16l-6 8v6l-4-2v-4L4 5Z',
  plus: 'M12 5v14M5 12h14',
  external: 'M14 4h6v6m0-6-9 9M18 14v5a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V7a1 1 0 0 1 1-1h5',
};

/* Notifications are cross-client for EY staff: each carries the context it belongs to. */
const NOTIFS = [
  { id: 'n1', tab: 'inbox', sev: 'high', title: 'Nuevo hallazgo en OFAC para «Comercial Rímac S.A.C.»', app: 'ihub-ai', client: 'aenza', at: 'hace 12 min', unread: true },
  { id: 'n2', tab: 'inbox', sev: 'med', title: 'Monitoreo semanal: 3 terceros cambiaron de riesgo', app: 'integrity-plus', client: 'cliente-abc', at: 'hace 1 h', unread: true },
  { id: 'n3', tab: 'inbox', sev: 'low', title: 'Búsqueda «Pedro Salinas Vega» terminó sin coincidencias', app: 'ihub-ai', client: 'copeinca', at: 'hace 3 h', unread: true },
  { id: 'n4', tab: 'inbox', sev: 'med', title: 'La fuente SUNAT respondió con errores en 4 búsquedas', app: 'due-diligence-desk', client: 'pesquera-humboldt', at: 'ayer', unread: false },
  { id: 'n5', tab: 'inbox', sev: 'low', title: 'Exportación de resultados lista para descargar', app: 'ihub-ai', client: 'aenza', at: 'ayer', unread: false },
  { id: 'm1', tab: 'mail', sev: 'med', title: 'Resumen de monitoreo enviado a 2 destinatarios', app: 'integrity-plus', client: 'cliente-abc', at: 'hoy, 07:00', unread: false },
  { id: 'm2', tab: 'mail', sev: 'low', title: 'Correo de bienvenida enviado a un usuario cliente', app: 'third-party-watch', client: 'telecom-andes', at: 'lunes', unread: false },
  { id: 'a1', tab: 'archive', sev: 'high', title: 'Coincidencia en lista ONU para «Inversiones Delta»', app: 'ihub-ai', client: 'minera-andina', at: '12 may', unread: false },
];

const CHANGES = [
  { id: 'c1', sev: 'high', who: 'Comercial Rímac S.A.C.', what: 'Nuevo hallazgo en OFAC SDN', src: 'OFAC', at: 'hace 12 min' },
  { id: 'c2', sev: 'med', who: 'María Fernanda Quispe', what: 'Mención en prensa: investigación fiscal', src: 'Medios', at: 'hace 2 h' },
  { id: 'c3', sev: 'low', who: 'Transportes Inca E.I.R.L.', what: 'Cambio de representante legal', src: 'SUNARP', at: 'ayer' },
];

const SEARCHES = [
  { who: 'Comercial Rímac S.A.C.', kind: 'Empresa', state: 'bad', label: 'Con hallazgos', hits: 3, at: 'hace 12 min' },
  { who: 'Pedro Salinas Vega', kind: 'Persona', state: 'ok', label: 'Sin coincidencias', hits: 0, at: 'hace 3 h' },
  { who: 'Grupo Ferretero Norte', kind: 'Empresa', state: 'warn', label: 'Revisar', hits: 1, at: 'ayer' },
  { who: 'Lucía Paredes Huamán', kind: 'Persona', state: 'ok', label: 'Sin coincidencias', hits: 0, at: 'ayer' },
  { who: 'Importadora Sol Naciente', kind: 'Empresa', state: '', label: 'En curso', hits: null, at: 'hace 1 min' },
];

const SOURCES = [
  'OFAC SDN', 'Lista consolidada ONU', 'Sanciones UE', 'HM Treasury', 'INTERPOL avisos rojos', 'SUNAT',
  'SUNARP', 'Poder Judicial', 'Contraloría', 'OSCE inhabilitados', 'Medios y prensa', 'PEP Perú',
];
const SOURCE_TOTAL = 64;

/* ---------- Guilloche seal: deterministic per client code ---------- */

function fnv1a(str) {
  let h = 0x811c9dc5;
  for (let i = 0; i < str.length; i++) {
    h ^= str.charCodeAt(i);
    h = Math.imul(h, 0x01000193);
  }
  return h >>> 0;
}

function rng(seed) {
  let a = seed;
  return () => {
    a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

const sealCache = new Map();

const gcd = (a, b) => (b ? gcd(b, a % b) : a);

/**
 * Path data for a client's rosette: an interlaced hypotrochoid, the curve guilloche lathes engrave.
 * Lobes, winding and loop depth come from the code, so two clients rarely share a silhouette.
 * `lines` copies are rotated a fraction of a lobe to weave the band; fewer at small sizes.
 */
function sealPaths(code, lines) {
  const key = code + ':' + lines;
  if (sealCache.has(key)) {
    return sealCache.get(key);
  }
  const rand = rng(fnv1a(code));
  const r = 2 + Math.floor(rand() * 4);
  let R = 5 + Math.floor(rand() * 9);
  while (gcd(R, r) !== 1 || R <= r) {
    R++;
  }
  const d = r * (0.55 + rand() * 1.1);
  const k = (R - r) / r;
  const scale = 0.9 / (R - r + d);
  const turn = (Math.PI * 2) / R / (lines + 1);
  const spin = rand() * Math.PI * 2;
  const steps = 110 * r;
  const out = [];
  for (let l = 0; l < lines; l++) {
    const rot = spin + l * turn;
    const cos = Math.cos(rot);
    const sin = Math.sin(rot);
    let p = '';
    for (let s = 0; s <= steps; s++) {
      const t = (s / steps) * Math.PI * 2 * r;
      const x0 = (R - r) * Math.cos(t) + d * Math.cos(k * t);
      const y0 = (R - r) * Math.sin(t) - d * Math.sin(k * t);
      const x = ((x0 * cos - y0 * sin) * scale).toFixed(3);
      const y = ((x0 * sin + y0 * cos) * scale).toFixed(3);
      p += (s ? 'L' : 'M') + x + ' ' + y;
    }
    out.push(p + 'Z');
  }
  sealCache.set(key, out);
  return out;
}
const RING = 'M1 0A1 1 0 1 1-1 0A1 1 0 1 1 1 0Z';

/** SVG markup for a seal. `engrave` replays the intaglio draw-on animation. */
function sealSvg(code, { lines = 3, engrave = false } = {}) {
  const paths = sealPaths(code, lines)
    .map((d, i) => `<path d="${d}" pathLength="1" style="--i:${i + 1}"/>`)
    .join('');
  return (
    `<svg class="seal${engrave ? ' engrave' : ''}" viewBox="-1.08 -1.08 2.16 2.16" aria-hidden="true" focusable="false">` +
    `<path class="ring" d="${RING}" pathLength="1" style="--i:0"/>${paths}</svg>`
  );
}

function icon(name, cls = 'ico') {
  return `<svg class="${cls}" viewBox="0 0 24 24" aria-hidden="true" focusable="false"><path d="${ICONS[name]}"/></svg>`;
}

function esc(s) {
  return String(s).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]);
}

const appById = (id) => APPS.find((a) => a.id === id);
const clientOf = (appId, code) => appById(appId)?.clients.find((c) => c.code === code);
