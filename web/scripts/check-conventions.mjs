// Convenciones de la UI (CODE-019): sin colores sueltos y sin páginas gigantes. Se ejecuta antes de las pruebas.
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(fileURLToPath(new URL('..', import.meta.url)), 'src', 'app');
const tokens = join(root, 'styles', '_tokens.scss');
const MAX_LINES = 400;
// Páginas que aún superan el máximo; la lista solo puede encogerse (WP-28).
const PENDING_SPLIT = new Set([]);

const walk = (dir) =>
  readdirSync(dir).flatMap((name) => {
    const path = join(dir, name);
    return statSync(path).isDirectory() ? walk(path) : [path];
  });

const files = walk(root).filter((f) => /\.(ts|html|scss)$/.test(f) && !f.endsWith('.spec.ts'));
const problems = [];

for (const file of files) {
  const text = readFileSync(file, 'utf8');
  if (
    file !== tokens &&
    /#[0-9a-fA-F]{3,8}(?![\w-])/.test(text.replace(/href="#[^"]*"|&#\d+;/g, ''))
  ) {
    problems.push(`${relative(root, file)}: color sin token (usa var(--…) de styles/_tokens.scss)`);
  }
  // Toda tabla lleva su paginador; la excepción se justifica con «no-pager: motivo» junto a la tabla.
  const tables = (text.match(/<table\b/g) ?? []).length;
  const covered = (text.match(/<ui-pager\b/g) ?? []).length + (text.match(/no-pager:\s*\S+/g) ?? []).length;
  if (tables > covered) {
    problems.push(
      `${relative(root, file)}: ${tables} tabla(s) y ${covered} paginador(es) (usa ui-pager o «no-pager: motivo»)`,
    );
  }
  // QA publica el portal bajo /radar/ (RADAR_BASE_HREF): una url('/…') de los estilos se salta ese prefijo y da 404.
  if (file.endsWith('.scss') && /url\(\s*['"]?\/(?!\/)/.test(text)) {
    problems.push(`${relative(root, file)}: url('/…') absoluta (usa una ruta relativa al .scss)`);
  }
  const isPage = /[\\/](pages|widgets)[\\/]/.test(file);
  const lines = text.split('\n').length;
  const name = file.slice(Math.max(file.lastIndexOf('/'), file.lastIndexOf('\\')) + 1);
  if (isPage && lines > MAX_LINES && !PENDING_SPLIT.has(name)) {
    problems.push(
      `${relative(root, file)}: ${lines} líneas (máximo ${MAX_LINES}); divídelo en componentes`,
    );
  }
}

if (problems.length) {
  console.error(problems.join('\n'));
  process.exit(1);
}
console.log('Convenciones de UI: OK');
