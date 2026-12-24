/* Radar · portal v2 prototype: state, shell rendering and pages. */
'use strict';

const $ = (sel, root = document) => root.querySelector(sel);
const $$ = (sel, root = document) => [...root.querySelectorAll(sel)];
const IS_MAC = /Mac|iPhone|iPad/.test(navigator.platform);
const MOD = IS_MAC ? '⌘' : 'Ctrl';
const REDUCED = matchMedia('(prefers-reduced-motion: reduce)');

const store = {
  get(key, fallback) {
    try {
      const v = localStorage.getItem('radarProto.' + key);
      return v === null ? fallback : JSON.parse(v);
    } catch {
      return fallback;
    }
  },
  set(key, value) {
    localStorage.setItem('radarProto.' + key, JSON.stringify(value));
  },
};

const state = {
  persona: store.get('persona', 'admin'),
  theme: localStorage.getItem('radarProto.theme') || 'system',
  density: store.get('density', 'comfortable'),
  rail: store.get('rail', false),
  start: store.get('start', 'last'),
  ctx: null,
  recents: [],
  notifs: NOTIFS.map((n) => ({ ...n })),
  reviewed: new Set(),
  dirty: false,
  clientsPage: 0,
  clientsQuery: '',
  clientsApp: '',
  notifPrefs: store.get('notifPrefs', { hits: [true, true], done: [true, false], errors: [true, false], weekly: [false, true] }),
};

const persona = () => PERSONAS[state.persona];
const isEy = () => persona().kind === 'ey';

/** Every Aplicación › Cliente pair this persona may enter. */
function contexts() {
  const p = persona();
  if (p.kind === 'client') {
    return p.tenants.map(([app, client]) => ({ app, client }));
  }
  return APPS.flatMap((a) => a.clients.map((c) => ({ app: a.id, client: c.code })));
}

function canEnter(ctx) {
  return !!ctx && contexts().some((c) => c.app === ctx.app && c.client === ctx.client);
}

function loadPersonaContext() {
  const saved = store.get('ctx.' + state.persona, null);
  const fallback = state.persona === 'client' ? { app: 'integrity-plus', client: 'cliente-abc' } : { app: 'ihub-ai', client: 'aenza' };
  state.ctx = canEnter(saved) ? saved : fallback;
  state.recents = store.get('recents.' + state.persona, []).filter(canEnter);
}

function current() {
  const app = appById(state.ctx.app);
  return { app, client: clientOf(app.id, state.ctx.client) };
}

function announce(text) {
  const live = $('#live');
  live.textContent = '';
  requestAnimationFrame(() => (live.textContent = text));
}

/* ---------- Context ---------- */

/** Switches context; asks first when Nueva búsqueda has unsent input. */
async function setContext(appId, code) {
  if (appId === state.ctx.app && code === state.ctx.client) {
    return true;
  }
  if (state.dirty && route().page === 'buscar') {
    const ok = await confirmDiscard();
    if (!ok) {
      return false;
    }
    state.dirty = false;
  }
  const prev = state.ctx;
  state.ctx = { app: appId, client: code };
  state.recents = [prev, ...state.recents.filter((r) => !(r.app === prev.app && r.client === prev.client))]
    .filter((r) => !(r.app === appId && r.client === code))
    .slice(0, 3);
  store.set('ctx.' + state.persona, state.ctx);
  store.set('recents.' + state.persona, state.recents);
  state.reviewed.clear();
  renderCred(true);
  renderPage();
  const { app, client } = current();
  announce(isEy() ? `Ahora trabajas para ${client.name} en ${app.name}` : `Ahora ves ${client.name}`);
  return true;
}

function confirmDiscard() {
  const dlg = $('#confirmDlg');
  return new Promise((resolve) => {
    dlg.returnValue = '';
    dlg.addEventListener('close', () => resolve(dlg.returnValue === 'ok'), { once: true });
    dlg.showModal();
  });
}

/* ---------- Shell ---------- */

function renderCred(engrave = false) {
  const slot = $('#credSlot');
  const { app, client } = current();
  const single = contexts().length === 1;
  let el = $('.cred', slot);
  if (!el || el.classList.contains('static') !== single) {
    slot.innerHTML = single
      ? '<div class="cred static"></div>'
      : '<button type="button" class="cred" id="credBtn" aria-haspopup="dialog" aria-expanded="false" aria-controls="ctx" data-tip-rail></button>';
    el = $('.cred', slot);
  }
  el.style.setProperty('--cover', `var(--${app.cover})`);
  el.dataset.tip = isEy() ? `${client.name} · ${app.name}` : client.name;
  if (!single) {
    el.setAttribute('aria-label', isEy() ? `Contexto: ${client.name} en ${app.name}. Cambiar` : `Cliente: ${client.name}. Cambiar`);
    el.dataset.kbd = `${MOD} K`;
  }
  const sub = isEy() ? `${esc(app.name)} · <code>${esc(client.code)}</code>` : esc(app.name);
  el.innerHTML =
    `<span class="cred-bg">${sealSvg(client.code, { lines: 3 })}</span>` +
    `<span class="cred-seal">${sealSvg(client.code, { lines: 2, engrave: engrave && !REDUCED.matches })}</span>` +
    `<span class="cred-text"><strong>${esc(client.name)}</strong><span class="cred-sub"><span class="live-dot" aria-hidden="true"></span>${sub}</span></span>` +
    (single ? '' : `<span class="cred-end" aria-hidden="true">${icon('chevUpDown')}<kbd>${MOD} K</kbd></span>`);
}

const NAV = [
  { title: null, items: [['inicio', 'Inicio', 'home']] },
  {
    title: 'Trabajo',
    items: [
      ['terceros', 'Terceros', 'third'],
      ['buscar', 'Nueva búsqueda', 'search'],
      ['busquedas', 'Resultados', 'results'],
      ['monitoreo', 'Monitoreo', 'monitor'],
    ],
  },
  {
    title: 'Análisis',
    items: [
      ['tableros', 'Tableros', 'boards'],
      ['fuentes', 'Fuentes', 'sources'],
    ],
  },
];
const ADMIN_NAV = {
  title: 'Administración',
  global: true,
  items: [
    ['clientes', 'Clientes y fuentes', 'clients'],
    ['aplicaciones', 'Aplicaciones', 'apps'],
    ['usuarios', 'Usuarios', 'users'],
    ['integracion', 'Integración', 'integration'],
    ['ejecuciones', 'Historial de ejecuciones', 'runs'],
  ],
};
const TITLES = Object.fromEntries([...NAV, ADMIN_NAV].flatMap((g) => g.items.map(([p, l]) => [p, l])));
Object.assign(TITLES, { configuracion: 'Configuración', notificaciones: 'Notificaciones', ayuda: 'Ayuda' });
const ADMIN_PAGES = new Set(ADMIN_NAV.items.map(([p]) => p));

function renderNav() {
  const groups = persona().admin ? [...NAV, ADMIN_NAV] : NAV;
  const page = route().page;
  $('#nav').innerHTML = groups
    .map((g, gi) => {
      const head = g.title
        ? `<div class="group" id="g${gi}">${esc(g.title)}${g.global ? '<span class="global" title="No depende del cliente elegido">Global</span>' : ''}</div>`
        : '';
      const sep = gi ? '<div class="nav-sep" role="presentation"></div>' : '';
      const links = g.items
        .map(
          ([p, label, ic]) =>
            `<a class="nav-a" href="#/${p}" data-tip="${esc(label)}" data-tip-rail${p === page ? ' aria-current="page"' : ''}>${icon(ic)}<span class="label">${esc(label)}</span></a>`,
        )
        .join('');
      return `${sep}${head}<div role="group"${g.title ? ` aria-labelledby="g${gi}"` : ''}>${links}</div>`;
    })
    .join('');
}

function unreadCount() {
  return visibleNotifs().filter((n) => n.unread && n.tab === 'inbox').length;
}

function visibleNotifs() {
  if (isEy()) {
    return state.notifs;
  }
  return state.notifs.filter((n) => canEnter({ app: n.app, client: n.client }));
}

function renderFoot() {
  const p = persona();
  const initials = p.name
    .split(' ')
    .map((w) => w[0])
    .join('')
    .slice(0, 2);
  $('#foot').innerHTML =
    `<button type="button" class="me-btn" id="meBtn" aria-haspopup="dialog" aria-expanded="false" aria-controls="me" aria-label="Tu cuenta: ${esc(p.name)}" data-tip="${esc(p.name)}" data-tip-rail>` +
    `<span class="avatar" aria-hidden="true">${esc(initials)}</span><span class="who"><strong>${esc(p.name)}</strong><span>${esc(p.role)}</span></span></button>` +
    `<button type="button" class="icon-btn" id="bellBtn" aria-haspopup="dialog" aria-expanded="false" aria-controls="notif" data-tip="Notificaciones">${icon('bell')}<span class="bell-dot" aria-hidden="true"></span></button>`;
  updateBell();
}

function updateBell() {
  const n = unreadCount();
  const btn = $('#bellBtn');
  btn.setAttribute('aria-label', n ? `Notificaciones, ${n} sin leer` : 'Notificaciones');
  $('.bell-dot', btn).hidden = n === 0;
}

function applyRail() {
  document.documentElement.classList.toggle('rail', state.rail);
  const btn = $('#railBtn');
  btn.setAttribute('aria-expanded', String(!state.rail));
  const label = state.rail ? 'Expandir barra lateral' : 'Contraer barra lateral';
  btn.setAttribute('aria-label', label);
  btn.dataset.tip = label;
}

function toggleRail(force) {
  state.rail = typeof force === 'boolean' ? force : !state.rail;
  store.set('rail', state.rail);
  applyRail();
  const sw = $('#railSwitch');
  if (sw) {
    sw.checked = state.rail;
  }
}

function applyTheme() {
  const dark = state.theme === 'dark' || (state.theme === 'system' && matchMedia('(prefers-color-scheme: dark)').matches);
  document.documentElement.dataset.theme = dark ? 'dark' : 'light';
}

function setTheme(t) {
  state.theme = t;
  localStorage.setItem('radarProto.theme', t);
  if (document.startViewTransition && !REDUCED.matches) {
    document.startViewTransition(applyTheme);
  } else {
    applyTheme();
  }
  $$('[data-theme-opt]').forEach((b) => b.setAttribute('aria-checked', String(b.dataset.themeOpt === t)));
  $$('.seg').forEach((s) => s.style.setProperty('--seg-i', ['system', 'light', 'dark'].indexOf(t)));
  $$('input[name="themeCard"]').forEach((r) => (r.checked = r.value === t));
}

function applyDensity() {
  document.documentElement.dataset.density = state.density;
}

/* ---------- Routing ---------- */

function route() {
  const parts = location.hash.replace(/^#\/?/, '').split('/');
  return { page: parts[0] || 'inicio', sub: parts[1] || '' };
}

function renderPage() {
  let { page, sub } = route();
  if (ADMIN_PAGES.has(page) && !persona().admin) {
    page = 'denied';
  }
  const main = $('#main');
  // La página sale del hash: solo se aceptan claves propias, nunca las heredadas de Object.prototype.
  const render = Object.hasOwn(PAGES, page) ? PAGES[page] : PAGES.placeholder;
  main.innerHTML = `<div class="page">${render(page, sub)}</div>`;
  document.title = `${TITLES[page] || 'Radar'} · Radar`;
  if (Object.hasOwn(BIND, page)) {
    BIND[page](sub);
  }
}

function onRoute() {
  if (state.dirty && route().page !== 'buscar') {
    state.dirty = false;
  }
  renderNav();
  renderPage();
  closeAllPops?.();
  closeDrawer?.();
  $('#main').focus({ preventScroll: true });
  window.scrollTo(0, 0);
}

/* ---------- Pages ---------- */

function ctxLine() {
  const { app, client } = current();
  const where = isEy() ? ` en <strong>${esc(app.name)}</strong>` : '';
  return `<div class="ctx-line"><span class="seal-badge sm" style="--cover:var(--${app.cover})">${sealSvg(client.code, { lines: 1 })}</span>Para <strong>${esc(client.name)}</strong>${where}</div>`;
}

const globalChip = () => `<div class="global-chip">${icon('apps')}Global · no depende del cliente elegido</div>`;

function head(title, lead, extra = '', actions = '') {
  return `<header class="page-head"><div><h1>${esc(title)}</h1>${lead ? `<p>${lead}</p>` : ''}${extra}</div>${actions ? `<div class="actions">${actions}</div>` : ''}</header>`;
}

const sevText = { high: 'Severidad alta', med: 'Severidad media', low: 'Severidad baja' };

const PAGES = {
  inicio() {
    const pending = CHANGES.filter((c) => !state.reviewed.has(c.id)).length;
    const changes = CHANGES.map((c) => {
      const done = state.reviewed.has(c.id);
      return (
        `<div class="change${done ? '' : ' unread'}" data-id="${c.id}"><span class="sev ${c.sev}" role="img" aria-label="${sevText[c.sev]}"></span>` +
        `<div class="change-title">${esc(c.who)}</div>` +
        `<div class="change-meta"><span>${esc(c.what)}</span><span aria-hidden="true">·</span><span>${esc(c.src)}</span><span aria-hidden="true">·</span><span>${esc(c.at)}</span></div>` +
        `<div class="act">${done ? `<span class="done-tick">${icon('check')}Revisado</span>` : `<a class="btn small ghost" href="#/busquedas">Ver detalle</a><button type="button" class="btn small" data-review="${c.id}">Marcar revisado</button>`}</div></div>`
      );
    }).join('');
    const rows = SEARCHES.map(
      (s) =>
        `<tr><td>${esc(s.who)}</td><td>${esc(s.kind)}</td><td><span class="pill ${s.state}">${esc(s.label)}</span></td><td class="num">${s.hits ?? '—'}</td><td>${esc(s.at)}</td></tr>`,
    ).join('');
    return (
      head('Inicio', '', ctxLine(), `<a class="btn primary" href="#/buscar">${icon('plus')}Nueva búsqueda</a>`) +
      `<section class="section" aria-labelledby="chg"><div class="section-head"><h2 id="chg">Cambios sin revisar</h2><span id="chgCount">${pending ? `${pending} pendientes` : 'Todo revisado'}</span></div><div class="sheet">${changes}</div></section>` +
      `<section class="section" aria-labelledby="rec"><div class="section-head"><h2 id="rec">Búsquedas recientes</h2><a href="#/busquedas">Ver todas</a></div><div class="sheet"><div class="table-wrap"><table><thead><tr><th scope="col">Tercero</th><th scope="col">Tipo</th><th scope="col">Estado</th><th scope="col" class="num">Hallazgos</th><th scope="col">Cuándo</th></tr></thead><tbody>${rows}</tbody></table></div>` +
      `<div class="pager"><span>1–5 de 128</span><div class="btns"><button class="btn small" disabled>Anterior</button><button class="btn small">Siguiente</button></div></div></div></section>`
    );
  },

  buscar() {
    const { app, client } = current();
    const where = isEy() ? ` en ${esc(app.name)}` : '';
    const srcs = SOURCES.map((s) => `<label><input type="checkbox" checked name="src" />${esc(s)}</label>`).join('');
    return (
      head('Nueva búsqueda', `La búsqueda se registra para <strong>${esc(client.name)}</strong>${where} y corre en segundo plano; te avisamos al terminar.`) +
      `<form class="sheet" id="searchForm" novalidate><div class="form">` +
      `<fieldset class="field" style="border:0;padding:0;margin:0"><legend class="sr-only">Tipo de tercero</legend><div class="radio-cards">` +
      `<label class="radio-card"><input type="radio" name="kind" value="persona" checked /><span><strong>Persona</strong><span>Nombre y documento de identidad</span></span></label>` +
      `<label class="radio-card"><input type="radio" name="kind" value="empresa" /><span><strong>Empresa</strong><span>Razón social y RUC</span></span></label></div></fieldset>` +
      `<div class="grid-2"><div class="field"><label for="fName">Nombre completo</label><input type="text" id="fName" autocomplete="off" aria-describedby="fNameHint" /><span class="hint" id="fNameHint">Al menos 3 caracteres.</span></div>` +
      `<div class="field"><label for="fDoc">Documento <span style="color:var(--ink-3);font-weight:400">(opcional)</span></label><input type="text" id="fDoc" autocomplete="off" inputmode="numeric" /></div></div>` +
      `<div class="grid-2"><div class="field"><label for="fCountry">País</label><select id="fCountry"><option>Perú</option><option>Chile</option><option>Colombia</option><option>Ecuador</option><option>Otro</option></select></div><div></div></div>` +
      `<details class="sources"><summary><span style="color:var(--ink);font-weight:500">Fuentes</span><span id="srcCount">${SOURCE_TOTAL} de ${SOURCE_TOTAL} activas</span>${icon('chevDown')}</summary><div class="src-grid">${srcs}</div><p class="hint" style="padding:0 12px 12px;color:var(--ink-3);font-size:.75rem">Y ${SOURCE_TOTAL - SOURCES.length} fuentes más del catálogo de este cliente.</p></details>` +
      `</div><div class="form-bar"><span class="state" id="formState">Sin cambios</span><button type="submit" class="btn primary" id="goBtn" disabled>${icon('search')}Buscar</button></div></form>`
    );
  },

  clientes() {
    return (
      head('Clientes y fuentes', 'Alta de clientes en cada aplicación y las fuentes que tienen activas.', globalChip(), `<button type="button" class="btn primary">${icon('plus')}Nuevo cliente</button>`) +
      `<div class="sheet"><div class="toolbar"><div class="search">${icon('search')}<input type="search" id="cliQ" placeholder="Buscar cliente o código" aria-label="Buscar cliente o código" value="${esc(state.clientsQuery)}" /></div>` +
      `<select id="cliApp" aria-label="Filtrar por aplicación" style="width:auto"><option value="">Todas las aplicaciones</option>${APPS.map((a) => `<option value="${a.id}"${a.id === state.clientsApp ? ' selected' : ''}>${esc(a.name)}</option>`).join('')}</select></div>` +
      `<div class="table-wrap"><table><thead><tr><th scope="col">Cliente</th><th scope="col">Código</th><th scope="col">Aplicación</th><th scope="col">Estado</th><th scope="col" class="num">Fuentes</th><th scope="col"><span class="sr-only">Acciones</span></th></tr></thead><tbody id="cliRows"></tbody></table></div>` +
      `<div class="pager" id="cliPager"></div></div>`
    );
  },

  configuracion() {
    const ey = isEy();
    const p = persona();
    const sections = [
      ['cuenta', 'Cuenta'],
      ['apariencia', 'Apariencia'],
      ...(ey ? [['al-entrar', 'Al entrar']] : []),
      ['notificaciones', 'Notificaciones'],
      ['atajos', 'Atajos de teclado'],
    ];
    const themeCard = (v, label, cls) =>
      `<label class="theme-card"><input type="radio" name="themeCard" value="${v}"${state.theme === v ? ' checked' : ''} /><span class="mini ${cls}" aria-hidden="true"><span class="s"><i></i><i></i><i></i></span><span class="m"><i></i><i></i><i></i></span></span>${label}</label>`;
    const sw = (id, on, label) => `<span class="switch"><input type="checkbox" role="switch" id="${id}"${on ? ' checked' : ''} aria-label="${esc(label)}" /><span></span></span>`;
    const events = [
      ['hits', 'Nuevos hallazgos de monitoreo'],
      ['done', 'Búsqueda terminada'],
      ['errors', 'Fuentes con errores'],
      ['weekly', 'Resumen semanal'],
    ];
    const matrix = events
      .map(
        ([k, label]) =>
          `<tr><td>${label}</td><td class="c">${sw('np-' + k + '-0', state.notifPrefs[k][0], label + ' en el portal')}</td><td class="c">${sw('np-' + k + '-1', state.notifPrefs[k][1], label + ' por correo')}</td></tr>`,
      )
      .join('');
    return (
      head('Configuración', 'Preferencias personales. Se guardan al cambiarlas.', '', `<span class="saved" id="saved" role="status">${icon('check')}Guardado</span>`) +
      `<div class="settings"><nav class="subnav" aria-label="Secciones">${sections.map(([id, l]) => `<a href="#/configuracion/${id}" data-sec="${id}">${l}</a>`).join('')}</nav><div>` +
      `<section class="set-block" id="sec-cuenta"><h2>Cuenta</h2><p>Tus datos vienen de Microsoft Entra ID. Para cambiarlos, hazlo allí.</p><div class="sheet">` +
      `<div class="set-row"><div class="txt"><strong>Nombre</strong><span>${esc(p.name)}</span></div></div>` +
      `<div class="set-row"><div class="txt"><strong>Correo</strong><span>${esc(p.email)}</span></div></div>` +
      `<div class="set-row"><div class="txt"><strong>Rol</strong><span>${esc(p.role)}${ey ? '' : ' · ' + p.tenants.length + ' clientes asignados'}</span></div></div></div></section>` +
      `<section class="set-block" id="sec-apariencia"><h2>Apariencia</h2><p>Solo afecta a este navegador.</p><div class="sheet"><fieldset style="border:0;margin:0;padding:0"><legend class="sr-only">Tema</legend><div class="theme-cards">${themeCard('system', 'Sistema', 'sys')}${themeCard('light', 'Claro', '')}${themeCard('dark', 'Oscuro', 'dark')}</div></fieldset>` +
      `<div class="set-row"><div class="txt"><strong id="densL">Densidad de tablas</strong><span>Compacta muestra más filas por pantalla.</span></div><select id="density" aria-labelledby="densL" style="width:auto"><option value="comfortable"${state.density === 'comfortable' ? ' selected' : ''}>Cómoda</option><option value="compact"${state.density === 'compact' ? ' selected' : ''}>Compacta</option></select></div>` +
      `<div class="set-row"><div class="txt"><strong>Barra lateral contraída</strong><span>También con la tecla <kbd>[</kbd>.</span></div>${sw('railSwitch', state.rail, 'Barra lateral contraída')}</div></div></section>` +
      (ey
        ? `<section class="set-block" id="sec-al-entrar"><h2>Al entrar</h2><p>Qué cliente ves al abrir Radar.</p><div class="radio-cards">` +
          `<label class="radio-card"><input type="radio" name="start" value="last"${state.start === 'last' ? ' checked' : ''} /><span><strong>El último que usé</strong><span>Entras directo a trabajar.</span></span></label>` +
          `<label class="radio-card"><input type="radio" name="start" value="ask"${state.start === 'ask' ? ' checked' : ''} /><span><strong>Elegir cada vez</strong><span>Abre el selector de contexto al entrar.</span></span></label></div></section>`
        : '') +
      `<section class="set-block" id="sec-notificaciones"><h2>Notificaciones</h2><p>Dónde quieres enterarte de cada evento${ey ? ', para todos tus clientes' : ''}.</p><div class="sheet"><div class="table-wrap"><table class="notif-matrix"><thead><tr><th scope="col">Evento</th><th scope="col" class="c">Portal</th><th scope="col" class="c">Correo</th></tr></thead><tbody>${matrix}</tbody></table></div></div>` +
      `<div class="callout">${icon('info')}<span>Los destinatarios del correo de cada monitoreo se siguen eligiendo en <a href="#/monitoreo">Monitoreo</a>. Estas preferencias personales necesitan una API nueva; en el prototipo solo se guardan en el navegador.</span></div></section>` +
      `<section class="set-block" id="sec-atajos"><h2>Atajos de teclado</h2><p>Funcionan en todo el portal, salvo mientras escribes.</p><div class="sheet" style="padding:16px"><dl class="kbd-list">${shortcutsHtml()}</dl></div></section>` +
      `</div></div>`
    );
  },

  denied(page) {
    return head(TITLES[page] || 'Sin acceso', '') + `<div class="sheet placeholder"><strong>Esta sección es solo para administradores</strong><span>Si necesitas acceso, pídeselo a un administrador de Radar.</span><a class="btn" href="#/inicio">Ir a Inicio</a></div>`;
  },

  placeholder(page) {
    const isAdmin = ADMIN_PAGES.has(page);
    const { app, client } = current();
    const art = isAdmin ? '' : `<span class="seal-badge" style="--cover:var(--${app.cover})">${sealSvg(client.code)}</span>`;
    return (
      head(TITLES[page] || 'Página', '', isAdmin ? globalChip() : ctxLine()) +
      `<div class="sheet placeholder">${art}<strong>Contenido sin cambios en esta propuesta</strong><span>La propuesta cambia el marco: barra lateral, contexto, cuenta y notificaciones. El contenido de esta vista sigue como hoy.</span></div>`
    );
  },
};

const SHORTCUTS = [
  ['Cambiar de cliente', [MOD, 'K']],
  ['Contraer o expandir la barra lateral', ['[']],
  ['Ir a Nueva búsqueda', ['G', 'B']],
  ['Ir a Inicio', ['G', 'I']],
  ['Ver los atajos', ['?']],
  ['Cerrar un menú', ['Esc']],
];

function shortcutsHtml() {
  return SHORTCUTS.map(([label, keys]) => `<dt>${esc(label)}</dt><dd>${keys.map((k) => `<kbd>${esc(k)}</kbd>`).join('')}</dd>`).join('');
}

/* ---------- Page behaviour ---------- */

let savedTimer;
function flashSaved() {
  const el = $('#saved');
  if (!el) {
    return;
  }
  el.classList.add('on');
  clearTimeout(savedTimer);
  savedTimer = setTimeout(() => el.classList.remove('on'), 1600);
}

function renderClientRows() {
  const q = state.clientsQuery.trim().toLowerCase();
  const rows = APPS.filter((a) => !state.clientsApp || a.id === state.clientsApp).flatMap((a) =>
    a.clients
      .filter((c) => !q || c.name.toLowerCase().includes(q) || c.code.includes(q))
      .map((c) => ({ a, c })),
  );
  const size = 10;
  const pages = Math.max(1, Math.ceil(rows.length / size));
  state.clientsPage = Math.min(state.clientsPage, pages - 1);
  const from = state.clientsPage * size;
  const slice = rows.slice(from, from + size);
  $('#cliRows').innerHTML = slice.length
    ? slice
        .map(({ a, c }) => {
          const h = fnv1a(a.id + c.code);
          const paused = h % 9 === 0;
          return (
            `<tr><td><div class="cell-id"><span class="seal-badge sm" style="--cover:var(--${a.cover})">${sealSvg(c.code, { lines: 1 })}</span>${esc(c.name)}</div></td>` +
            `<td><code>${esc(c.code)}</code></td><td><div class="cell-id"><span class="swatch" style="--cover:var(--${a.cover})"></span>${esc(a.name)}</div></td>` +
            `<td><span class="pill ${paused ? 'warn' : 'ok'}">${paused ? 'Pausado' : 'Activo'}</span></td><td class="num">${20 + (h % 45)}</td>` +
            `<td class="num"><button type="button" class="btn small ghost" data-enter="${a.id}|${c.code}">Entrar</button></td></tr>`
          );
        })
        .join('')
    : `<tr><td colspan="6" style="height:120px;text-align:center;color:var(--ink-2)">Ningún cliente coincide con «${esc(state.clientsQuery)}».</td></tr>`;
  $('#cliPager').innerHTML =
    `<span>${rows.length ? `${from + 1}–${from + slice.length} de ${rows.length}` : '0 resultados'}</span>` +
    `<div class="btns"><button type="button" class="btn small" data-pg="-1"${state.clientsPage === 0 ? ' disabled' : ''}>Anterior</button><button type="button" class="btn small" data-pg="1"${state.clientsPage >= pages - 1 ? ' disabled' : ''}>Siguiente</button></div>`;
}

const BIND = {
  inicio() {
    $('#main .page').addEventListener('click', (e) => {
      const b = e.target.closest('[data-review]');
      if (!b) {
        return;
      }
      state.reviewed.add(b.dataset.review);
      const row = b.closest('.change');
      row.classList.remove('unread');
      $('.act', row).innerHTML = `<span class="done-tick">${icon('check')}Revisado</span>`;
      const left = CHANGES.length - state.reviewed.size;
      $('#chgCount').textContent = left ? `${left} pendientes` : 'Todo revisado';
      announce('Marcado como revisado');
      const next = $('[data-review]');
      (next || $('#chgCount')).focus?.();
    });
  },

  buscar() {
    const form = $('#searchForm');
    const name = $('#fName');
    const sync = () => {
      const valid = name.value.trim().length >= 3;
      state.dirty = name.value.trim() !== '' || $('#fDoc').value.trim() !== '';
      $('#goBtn').disabled = !valid;
      $('#formState').textContent = state.dirty ? 'Borrador sin enviar' : 'Sin cambios';
    };
    form.addEventListener('input', (e) => {
      if (e.target.name === 'src') {
        const on = $$('input[name="src"]:checked', form).length;
        $('#srcCount').textContent = `${SOURCE_TOTAL - SOURCES.length + on} de ${SOURCE_TOTAL} activas`;
      }
      sync();
    });
    form.addEventListener('submit', (e) => {
      e.preventDefault();
      if ($('#goBtn').disabled) {
        return;
      }
      const who = name.value.trim();
      form.reset();
      state.dirty = false;
      sync();
      announce(`Búsqueda de ${who} enviada. Te avisaremos al terminar.`);
      $('#formState').textContent = `Enviada: ${who}`;
      name.focus();
    });
  },

  clientes() {
    renderClientRows();
    $('#cliQ').addEventListener('input', (e) => {
      state.clientsQuery = e.target.value;
      state.clientsPage = 0;
      renderClientRows();
    });
    $('#cliApp').addEventListener('change', (e) => {
      state.clientsApp = e.target.value;
      state.clientsPage = 0;
      renderClientRows();
    });
    $('#main .page').addEventListener('click', async (e) => {
      const pg = e.target.closest('[data-pg]');
      if (pg) {
        state.clientsPage += Number(pg.dataset.pg);
        renderClientRows();
        return;
      }
      const en = e.target.closest('[data-enter]');
      if (en) {
        const [a, c] = en.dataset.enter.split('|');
        if (await setContext(a, c)) {
          location.hash = '#/inicio';
        }
      }
    });
  },

  configuracion(sub) {
    const main = $('#main .page');
    main.addEventListener('change', (e) => {
      const t = e.target;
      if (t.name === 'themeCard') {
        setTheme(t.value);
      } else if (t.id === 'density') {
        state.density = t.value;
        store.set('density', t.value);
        applyDensity();
      } else if (t.id === 'railSwitch') {
        toggleRail(t.checked);
      } else if (t.name === 'start') {
        state.start = t.value;
        store.set('start', t.value);
      } else if (t.id?.startsWith('np-')) {
        const [, k, i] = t.id.split('-');
        state.notifPrefs[k][Number(i)] = t.checked;
        store.set('notifPrefs', state.notifPrefs);
      } else {
        return;
      }
      flashSaved();
    });
    const links = $$('.subnav a', main);
    const mark = (id) => links.forEach((a) => a.setAttribute('aria-current', String(a.dataset.sec === id)));
    mark(sub || 'cuenta');
    if (sub) {
      requestAnimationFrame(() => $('#sec-' + sub)?.scrollIntoView({ behavior: REDUCED.matches ? 'auto' : 'smooth' }));
    }
    if (spyScroll) {
      removeEventListener('scroll', spyScroll);
    }
    const secs = $$('[id^="sec-"]', main);
    spyScroll = () => {
      if (!secs[0]?.isConnected) {
        removeEventListener('scroll', spyScroll);
        spyScroll = null;
        return;
      }
      const atEnd = innerHeight + scrollY >= document.scrollingElement.scrollHeight - 4;
      const cur = atEnd ? secs.at(-1) : secs.filter((s) => s.getBoundingClientRect().top <= 140).at(-1) || secs[0];
      mark(cur.id.slice(4));
    };
    addEventListener('scroll', spyScroll, { passive: true });
  },
};

let spyScroll = null;

/* ---------- Boot ---------- */

function renderShell() {
  renderCred();
  renderNav();
  renderFoot();
  applyRail();
  applyDensity();
}

function boot() {
  $('#persona').value = state.persona;
  loadPersonaContext();
  renderShell();
  renderPage();
  matchMedia('(prefers-color-scheme: dark)').addEventListener('change', () => state.theme === 'system' && applyTheme());
  window.addEventListener('hashchange', onRoute);
}

boot();
