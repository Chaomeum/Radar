/**
 * Identidad visual del contexto: la tapa (color) identifica la aplicación y el sello guilloché, al cliente. Si el
 * administrador no eligió color ni subió logo, ambos salen del código, así que son estables entre sesiones y usuarios.
 */

/** Tapas de pasaporte disponibles; cada una es un token `--cover-<nombre>` de `styles/_tokens.scss`. */
export const COVERS = ['navy', 'burgundy', 'forest', 'plum', 'teal', 'umber'] as const;
export type Cover = (typeof COVERS)[number];

function fnv1a(text: string): number {
  let hash = 0x811c9dc5;
  for (let i = 0; i < text.length; i++) {
    hash ^= text.charCodeAt(i);
    hash = Math.imul(hash, 0x01000193);
  }
  return hash >>> 0;
}

/** mulberry32: pseudoaleatorio con semilla, para que el mismo código dé siempre el mismo sello. */
function seeded(seed: number): () => number {
  let state = seed;
  return () => {
    state = (state + 0x6d2b79f5) | 0;
    let t = Math.imul(state ^ (state >>> 15), 1 | state);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

const gcd = (a: number, b: number): number => (b ? gcd(b, a % b) : a);

/**
 * Tapa de una aplicación: la que eligió el administrador o, sin elección, una que sale del código (no del orden de la
 * lista, que cambia al crear aplicaciones).
 */
export const coverOf = (code: string, color?: string | null): Cover =>
  COVERS.find((c) => c === color) ?? COVERS[fnv1a(code) % COVERS.length];

/** Anillo exterior del sello (círculo de radio 1). */
export const SEAL_RING = 'M1 0A1 1 0 1 1-1 0A1 1 0 1 1 1 0Z';

const cache = new Map<string, readonly string[]>();

/**
 * Trazos del sello de un cliente: una hipotrocoide entrelazada, la curva que graban los tornos de guilloché.
 * Lóbulos, giro y profundidad salen del código, así que dos clientes rara vez comparten silueta. `lines` copias giradas
 * una fracción de lóbulo tejen la banda; con tamaños pequeños conviene usar menos.
 */
export function sealPaths(code: string, lines: number): readonly string[] {
  const key = `${code}:${lines}`;
  const hit = cache.get(key);
  if (hit) {
    return hit;
  }
  const rand = seeded(fnv1a(code));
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
  const out: string[] = [];
  for (let l = 0; l < lines; l++) {
    const rot = spin + l * turn;
    const cos = Math.cos(rot);
    const sin = Math.sin(rot);
    let path = '';
    for (let s = 0; s <= steps; s++) {
      const t = (s / steps) * Math.PI * 2 * r;
      const x0 = (R - r) * Math.cos(t) + d * Math.cos(k * t);
      const y0 = (R - r) * Math.sin(t) - d * Math.sin(k * t);
      const x = ((x0 * cos - y0 * sin) * scale).toFixed(3);
      const y = ((x0 * sin + y0 * cos) * scale).toFixed(3);
      path += (s ? 'L' : 'M') + x + ' ' + y;
    }
    out.push(path + 'Z');
  }
  cache.set(key, out);
  return out;
}
