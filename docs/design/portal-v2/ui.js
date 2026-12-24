/* Radar · portal v2 prototype: popovers, context switcher, account menu, notifications, tooltips, shortcuts. */
'use strict';

const clamp = (v, lo, hi) => Math.max(lo, Math.min(hi, v));
const isMobile = () => innerWidth <= 900;

/* ---------- Popover manager: one open at a time, anchored, returns focus ---------- */

let openPop = null;

function placePop(el, anchor, where) {
  const r = anchor.getBoundingClientRect();
  const side = anchor.closest('.side')?.getBoundingClientRect();
  const w = el.offsetWidth;
  const h = el.offsetHeight;
  const m = 12;
  let left;
  let top;
  if (where !== 'ctx') {
    // Footer menus grow upwards from their anchor, so pin the bottom edge: content changes keep them attached.
    let bottom;
    if (state.rail && !isMobile()) {
      left = (side ? side.right : r.right) + 8;
      bottom = innerHeight - r.bottom;
    } else {
      left = side ? side.left + m : r.left;
      bottom = innerHeight - r.top + 8;
    }
    el.style.left = clamp(left, m, innerWidth - w - m) + 'px';
    el.style.top = 'auto';
    el.style.bottom = clamp(bottom, m, innerHeight - h - m) + 'px';
    return;
  }
  if (isMobile()) {
    left = (innerWidth - w) / 2;
    top = 64;
  } else if (state.rail) {
    left = (side ? side.right : r.right) + 8;
    top = r.top;
  } else {
    left = r.left;
    top = r.bottom + 8;
  }
  el.style.left = clamp(left, m, innerWidth - w - m) + 'px';
  el.style.bottom = 'auto';
  el.style.top = clamp(top, m, innerHeight - h - m) + 'px';
}

function openPopover(el, anchor, where, focusEl) {
  closeAllPops(false);
  el.classList.remove('closing');
  el.hidden = false;
  el.style.animation = 'none';
  void el.offsetWidth;
  el.style.animation = '';
  placePop(el, anchor, where);
  anchor.setAttribute('aria-expanded', 'true');
  openPop = { el, anchor, where };
  hideTip();
  (focusEl || el.querySelector('input, button, a[href]'))?.focus();
}

function repositionPop() {
  if (openPop) {
    placePop(openPop.el, openPop.anchor, openPop.where);
  }
}

function closeAllPops(returnFocus = true) {
  if (!openPop) {
    return;
  }
  const { el, anchor } = openPop;
  openPop = null;
  anchor.setAttribute('aria-expanded', 'false');
  if (REDUCED.matches) {
    el.hidden = true;
  } else {
    el.classList.add('closing');
    el.addEventListener(
      'animationend',
      () => {
        if (el.classList.contains('closing')) {
          el.hidden = true;
          el.classList.remove('closing');
        }
      },
      { once: true },
    );
  }
  if (returnFocus && document.contains(anchor)) {
    anchor.focus();
  }
}

document.addEventListener('pointerdown', (e) => {
  if (openPop && !openPop.el.contains(e.target) && !openPop.anchor.contains(e.target)) {
    closeAllPops(false);
  }
});
document.addEventListener('focusin', (e) => {
  if (openPop && !openPop.el.contains(e.target) && !openPop.anchor.contains(e.target) && !e.target.closest('dialog')) {
    closeAllPops(false);
  }
});
window.addEventListener('resize', () => {
  repositionPop();
  if (!isMobile()) {
    closeDrawer();
  }
});

/* ---------- Context switcher ---------- */

const cx = { q: '', preview: null, col: 'clients', ai: 0, ci: 0, fi: 0, flat: [] };

function fold(s) {
  return [...s].map((c) => c.normalize('NFD')[0].toLowerCase()).join('');
}

function hl(text, q) {
  if (!q) {
    return esc(text);
  }
  const i = fold(text).indexOf(fold(q));
  if (i < 0) {
    return esc(text);
  }
  return esc(text.slice(0, i)) + '<mark>' + esc(text.slice(i, i + q.length)) + '</mark>' + esc(text.slice(i + q.length));
}

const appsFor = () => (isEy() ? APPS : []);
const previewApp = () => appById(cx.preview);

function openCtx() {
  const anchor = $('#credBtn');
  if (!anchor) {
    return;
  }
  if (openPop?.el.id === 'ctx') {
    closeAllPops();
    return;
  }
  cx.q = '';
  cx.preview = state.ctx.app;
  cx.col = 'clients';
  cx.ai = Math.max(0, APPS.findIndex((a) => a.id === cx.preview));
  cx.ci = Math.max(0, previewApp().clients.findIndex((c) => c.code === state.ctx.client));
  cx.fi = 0;
  cx.shown = null;
  renderCtx();
  openPopover($('#ctx'), anchor, 'ctx', $('#ctxQ'));
  scrollActive();
}

function renderCtx() {
  const ey = isEy();
  $('#ctx').classList.toggle('narrow', !ey);
  const recents = ey
    ? state.recents
        .map((r) => {
          const a = appById(r.app);
          const c = clientOf(r.app, r.client);
          return `<button type="button" class="chip-opt" data-app="${a.id}" data-client="${c.code}"><span class="seal-badge sm" style="--cover:var(--${a.cover})">${sealSvg(c.code, { lines: 1 })}</span>${esc(c.name)}<span class="meta">${esc(a.name)}</span></button>`;
        })
        .join('')
    : '';
  $('#ctx').innerHTML =
    `<div class="ctx-search">${icon('search')}<input type="text" id="ctxQ" role="combobox" aria-expanded="true" aria-autocomplete="list" autocomplete="off" spellcheck="false" ` +
    `aria-label="${ey ? 'Buscar aplicación o cliente' : 'Buscar cliente'}" placeholder="${ey ? 'Buscar aplicación o cliente…' : 'Buscar cliente…'}" /><kbd>Esc</kbd></div>` +
    (recents ? `<div class="ctx-recent" role="group" aria-label="Recientes">${recents}</div>` : '') +
    `<div class="ctx-body" id="ctxBody"></div>` +
    `<div class="pop-foot"><div class="hints" aria-hidden="true"><span><kbd>${icon('kUp', 'kico')}</kbd><kbd>${icon('kDown', 'kico')}</kbd>moverse</span>${ey ? `<span class="hint-cols"><kbd>${icon('kLeft', 'kico')}</kbd><kbd>${icon('kRight', 'kico')}</kbd>columnas</span>` : ''}<span><kbd>↵</kbd>entrar</span></div>` +
    (persona().admin ? `<a href="#/clientes">Administrar clientes</a>` : '') +
    `</div>`;
  renderCtxBody();
}

function renderCtxBody() {
  const body = $('#ctxBody');
  $('#ctx').classList.toggle('searching', Boolean(cx.q));
  if (isEy() && !cx.q) {
    const apps = appsFor()
      .map(
        (a, i) =>
          `<div class="opt" role="option" id="ca-${i}" data-app="${a.id}" aria-selected="${a.id === state.ctx.app}"><span class="swatch" style="--cover:var(--${a.cover})"></span>` +
          `<span class="grow"><span>${esc(a.name)}</span></span><span class="count" aria-label="${a.clients.length} clientes">${a.clients.length}</span>${icon('chevRight', 'ico chev')}</div>`,
      )
      .join('');
    body.innerHTML =
      `<div class="ctx-cols"><div class="ctx-col" id="colApps"><div class="ctx-label" id="lblApps"><span>Aplicaciones</span><span>${APPS.length}</span></div><div role="listbox" id="lbApps" aria-labelledby="lblApps">${apps}</div></div>` +
      `<div class="ctx-col" id="colCli"></div></div>`;
    refreshCols();
    return;
  }
  cx.flat = flatResults();
  cx.fi = clamp(cx.fi, 0, Math.max(0, cx.flat.length - 1));
  if (!cx.flat.length) {
    body.innerHTML = `<div class="ctx-empty"><strong>Nada coincide con «${esc(cx.q)}»</strong><span>Prueba con el nombre o el código del cliente.</span></div>`;
    $('#ctxQ').removeAttribute('aria-activedescendant');
    return;
  }
  let lastKind = '';
  const items = cx.flat
    .map((it, i) => {
      let label = '';
      if (isEy() && it.kind !== lastKind) {
        label = `<div class="ctx-label" role="presentation"><span>${it.kind === 'client' ? 'Clientes' : 'Aplicaciones'}</span></div>`;
        lastKind = it.kind;
      }
      const a = it.app;
      if (it.kind === 'app') {
        return (
          label +
          `<div class="opt${i === cx.fi ? ' active' : ''}" role="option" id="cf-${i}" aria-selected="false" data-i="${i}"><span class="swatch" style="--cover:var(--${a.cover})"></span>` +
          `<span class="grow"><span>${hl(a.name, cx.q)}</span><span class="meta">${a.clients.length} clientes</span></span>${icon('chevRight', 'ico chev')}</div>`
        );
      }
      const c = it.client;
      const cur = a.id === state.ctx.app && c.code === state.ctx.client;
      const meta = isEy() ? `${hl(a.name, cx.q)} · <code>${hl(c.code, cx.q)}</code>` : esc(a.name);
      return (
        label +
        `<div class="opt${i === cx.fi ? ' active' : ''}" role="option" id="cf-${i}" aria-selected="${cur}" data-i="${i}"><span class="seal-badge" style="--cover:var(--${a.cover})">${sealSvg(c.code, { lines: 1 })}</span>` +
        `<span class="grow"><span>${hl(c.name, cx.q)}</span><span class="meta">${meta}</span></span>${cur ? icon('check', 'ico check') : ''}</div>`
      );
    })
    .join('');
  body.innerHTML = `<div role="listbox" id="lbFlat" class="ctx-list" aria-label="Resultados">${items}</div>`;
  const q = $('#ctxQ');
  q.setAttribute('aria-controls', 'lbFlat');
  q.setAttribute('aria-activedescendant', 'cf-' + cx.fi);
}

function flatResults() {
  const q = fold(cx.q.trim());
  const pairs = contexts().map(({ app, client }) => ({ kind: 'client', app: appById(app), client: clientOf(app, client) }));
  const clients = pairs.filter((p) => !q || fold(p.client.name).includes(q) || p.client.code.includes(q) || (isEy() && fold(p.app.name).includes(q)));
  const apps = isEy() && q ? APPS.filter((a) => fold(a.name).includes(q)).map((a) => ({ kind: 'app', app: a })) : [];
  return [...clients.slice(0, 40), ...apps];
}

function refreshCols() {
  const a = previewApp();
  $$('#lbApps .opt').forEach((el, i) => {
    el.classList.toggle('previewed', el.dataset.app === cx.preview);
    el.classList.toggle('active', cx.col === 'apps' && i === cx.ai);
  });
  if (isMobile() && cx.shown !== cx.preview) {
    cx.shown = cx.preview;
    $('#ctxBody').scrollTop = 0;
    $('#lbApps .opt.previewed')?.scrollIntoView({ block: 'nearest', inline: 'nearest' });
  }
  const col = $('#colCli');
  if (!a.clients.length) {
    col.innerHTML =
      `<div class="ctx-empty"><span class="swatch" style="--cover:var(--${a.cover});width:28px;height:28px;border-radius:8px"></span><strong>${esc(a.name)} no tiene clientes</strong>` +
      (persona().admin
        ? `<span>Agrega uno para empezar a trabajar en esta aplicación.</span><a class="btn small" href="#/clientes">${icon('plus')}Agregar cliente</a>`
        : `<span>Pide a un administrador que agregue uno.</span>`) +
      `</div>`;
    if (cx.col === 'clients') {
      cx.col = 'apps';
      refreshCols();
      return;
    }
  } else {
    cx.ci = clamp(cx.ci, 0, a.clients.length - 1);
    col.innerHTML =
      `<div class="ctx-label" id="lblCli"><span>Clientes de ${esc(a.name)}</span><span class="ctx-label-end"><span>${a.clients.length}</span>` +
      (persona().admin ? `<a class="ctx-add" href="#/clientes" aria-label="Agregar cliente a ${esc(a.name)}">${icon('plus')}Agregar</a>` : '') +
      `</span></div><div role="listbox" id="lbCli" aria-labelledby="lblCli">` +
      a.clients
        .map((c, i) => {
          const cur = a.id === state.ctx.app && c.code === state.ctx.client;
          return (
            `<div class="opt${cx.col === 'clients' && i === cx.ci ? ' active' : ''}" role="option" id="cc-${i}" aria-selected="${cur}" data-app="${a.id}" data-client="${c.code}">` +
            `<span class="seal-badge" style="--cover:var(--${a.cover})">${sealSvg(c.code, { lines: 1 })}</span><span class="grow"><span>${esc(c.name)}</span><span class="meta"><code>${esc(c.code)}</code></span></span>${cur ? icon('check', 'ico check') : ''}</div>`
          );
        })
        .join('') +
      `</div>`;
  }
  const q = $('#ctxQ');
  const apps = cx.col === 'apps';
  q.setAttribute('aria-controls', apps ? 'lbApps' : 'lbCli');
  q.setAttribute('aria-activedescendant', apps ? 'ca-' + cx.ai : 'cc-' + cx.ci);
}

function scrollActive() {
  const id = $('#ctxQ')?.getAttribute('aria-activedescendant');
  if (id) {
    document.getElementById(id)?.scrollIntoView({ block: 'nearest' });
  }
  if (isMobile()) {
    $('#lbApps .opt.previewed')?.scrollIntoView({ block: 'nearest', inline: 'nearest' });
  }
}

async function chooseCtx(appId, code) {
  closeAllPops(true);
  await setContext(appId, code);
}

function previewIndex(i) {
  cx.ai = clamp(i, 0, APPS.length - 1);
  cx.preview = APPS[cx.ai].id;
  const cur = previewApp().clients.findIndex((c) => c.code === state.ctx.client && cx.preview === state.ctx.app);
  cx.ci = Math.max(0, cur);
  refreshCols();
}

function ctxKey(e) {
  const cols = isEy() && !cx.q;
  const k = e.key;
  if (k === 'Escape') {
    e.stopPropagation();
    e.preventDefault();
    if (cx.q) {
      cx.q = '';
      e.target.value = '';
      renderCtxBody();
    } else {
      closeAllPops();
    }
    return;
  }
  if (!['ArrowDown', 'ArrowUp', 'ArrowLeft', 'ArrowRight', 'Enter'].includes(k)) {
    return;
  }
  if (!cols) {
    if (k === 'ArrowLeft' || k === 'ArrowRight') {
      return;
    }
    e.preventDefault();
    if (!cx.flat.length) {
      return;
    }
    if (k === 'Enter') {
      pickFlat(cx.fi);
      return;
    }
    cx.fi = clamp(cx.fi + (k === 'ArrowDown' ? 1 : -1), 0, cx.flat.length - 1);
    $$('#lbFlat .opt').forEach((el) => el.classList.toggle('active', Number(el.dataset.i) === cx.fi));
    e.target.setAttribute('aria-activedescendant', 'cf-' + cx.fi);
    scrollActive();
    return;
  }
  e.preventDefault();
  const a = previewApp();
  if (k === 'ArrowDown' || k === 'ArrowUp') {
    const d = k === 'ArrowDown' ? 1 : -1;
    if (cx.col === 'apps') {
      previewIndex(cx.ai + d);
    } else {
      cx.ci = clamp(cx.ci + d, 0, a.clients.length - 1);
      refreshCols();
    }
  } else if (k === 'ArrowRight' || (k === 'Enter' && cx.col === 'apps')) {
    if (a.clients.length) {
      cx.col = 'clients';
      refreshCols();
    }
  } else if (k === 'ArrowLeft') {
    cx.col = 'apps';
    refreshCols();
  } else if (k === 'Enter') {
    chooseCtx(a.id, a.clients[cx.ci].code);
    return;
  }
  scrollActive();
}

function pickFlat(i) {
  const it = cx.flat[i];
  if (!it) {
    return;
  }
  if (it.kind === 'client') {
    chooseCtx(it.app.id, it.client.code);
    return;
  }
  cx.q = '';
  $('#ctxQ').value = '';
  cx.ai = APPS.indexOf(it.app);
  cx.preview = it.app.id;
  cx.ci = 0;
  cx.col = it.app.clients.length ? 'clients' : 'apps';
  renderCtxBody();
  scrollActive();
}

const ctxEl = $('#ctx');
ctxEl.addEventListener('input', (e) => {
  if (e.target.id === 'ctxQ') {
    cx.q = e.target.value;
    cx.fi = 0;
    renderCtxBody();
  }
});
ctxEl.addEventListener('keydown', (e) => {
  if (e.target.id === 'ctxQ') {
    ctxKey(e);
  } else if (e.key === 'Escape') {
    e.stopPropagation();
    closeAllPops();
  }
});
ctxEl.addEventListener('pointermove', (e) => {
  const o = e.target.closest('#lbApps .opt');
  if (o && o.dataset.app !== cx.preview) {
    previewIndex(APPS.findIndex((a) => a.id === o.dataset.app));
    cx.col = 'apps';
    refreshCols();
  }
});
ctxEl.addEventListener('click', (e) => {
  const chip = e.target.closest('.chip-opt');
  if (chip) {
    chooseCtx(chip.dataset.app, chip.dataset.client);
    return;
  }
  const appOpt = e.target.closest('#lbApps .opt');
  if (appOpt) {
    previewIndex(APPS.findIndex((a) => a.id === appOpt.dataset.app));
    cx.col = previewApp().clients.length ? 'clients' : 'apps';
    refreshCols();
    $('#ctxQ').focus();
    return;
  }
  const cliOpt = e.target.closest('#lbCli .opt');
  if (cliOpt) {
    chooseCtx(cliOpt.dataset.app, cliOpt.dataset.client);
    return;
  }
  const flatOpt = e.target.closest('#lbFlat .opt');
  if (flatOpt) {
    pickFlat(Number(flatOpt.dataset.i));
    return;
  }
  if (e.target.closest('a[href]')) {
    closeAllPops(false);
  }
});

/* ---------- Account menu ---------- */

const THEMES = [
  ['system', 'Sistema', 'monitorScreen'],
  ['light', 'Claro', 'sun'],
  ['dark', 'Oscuro', 'moon'],
];

function feedbackButton() {
  return `<button type="button" class="mi" id="fbBtn" aria-expanded="false">${icon('comment')}Enviar comentarios</button>`;
}

function renderMe() {
  const p = persona();
  const initials = p.name
    .split(' ')
    .map((w) => w[0])
    .join('')
    .slice(0, 2);
  const ti = THEMES.findIndex(([v]) => v === state.theme);
  const seg = THEMES.map(
    ([v, label, ic]) =>
      `<button type="button" role="radio" data-theme-opt="${v}" aria-checked="${v === state.theme}" aria-label="${label}" data-tip="${label}" tabindex="${v === state.theme ? 0 : -1}">${icon(ic)}</button>`,
  ).join('');
  $('#me').innerHTML =
    `<div class="me-head"><span class="avatar lg" aria-hidden="true">${esc(initials)}</span><div class="who"><strong>${esc(p.name)}</strong><span>${esc(p.email)}</span><span class="role">${esc(p.role)}</span></div>` +
    `<a class="icon-btn" href="#/configuracion" aria-label="Configuración" data-tip="Configuración">${icon('gear')}</a></div>` +
    `<div class="pop-sep"></div><div id="fbSlot">${feedbackButton()}</div>` +
    `<div class="mi row"><span id="themeL" style="display:flex;align-items:center;gap:10px">${icon('sun')}Tema</span><div class="seg" role="radiogroup" aria-labelledby="themeL" style="--seg-i:${ti}"><span class="seg-thumb" aria-hidden="true"></span>${seg}</div></div>` +
    `<div class="pop-sep"></div>` +
    `<a class="mi" href="#/ayuda">${icon('help')}Ayuda</a>` +
    `<button type="button" class="mi" id="kbdBtn">${icon('keyboard')}Atajos de teclado<span class="end"><kbd>?</kbd></span></button>` +
    `<div class="pop-sep"></div><button type="button" class="mi" id="logoutBtn">${icon('logout')}Cerrar sesión</button>`;
}

function toggleMe() {
  if (openPop?.el.id === 'me') {
    closeAllPops();
    return;
  }
  renderMe();
  openPopover($('#me'), $('#meBtn'), 'up', $('#me .me-head a'));
}

const meEl = $('#me');
meEl.addEventListener('click', (e) => {
  const t = e.target;
  const opt = t.closest('[data-theme-opt]');
  if (opt) {
    setTheme(opt.dataset.themeOpt);
    $$('[data-theme-opt]', meEl).forEach((b) => (b.tabIndex = b === opt ? 0 : -1));
    return;
  }
  if (t.closest('#fbBtn')) {
    $('#fbSlot').innerHTML =
      `<div class="feedback"><label for="fbText" class="sr-only">Tu comentario</label><textarea id="fbText" maxlength="1000" placeholder="¿Qué mejorarías de Radar?"></textarea>` +
      `<div class="bar"><span>Lo lee el equipo de Radar.</span><span style="display:flex;gap:6px"><button type="button" class="btn small ghost" id="fbCancel">Cancelar</button><button type="button" class="btn small primary" id="fbSend" disabled>Enviar</button></span></div></div>`;
    repositionPop();
    $('#fbText').focus();
    return;
  }
  if (t.closest('#fbCancel')) {
    $('#fbSlot').innerHTML = feedbackButton();
    repositionPop();
    $('#fbBtn').focus();
    return;
  }
  if (t.closest('#fbSend')) {
    $('#fbSlot').innerHTML = `<div class="thanks" role="status" tabindex="-1">${icon('check')}Gracias, lo leeremos.</div>`;
    repositionPop();
    $('#fbSlot .thanks').focus();
    setTimeout(() => {
      if ($('#fbSlot .thanks')) {
        $('#fbSlot').innerHTML = feedbackButton();
        repositionPop();
      }
    }, 2200);
    return;
  }
  if (t.closest('#kbdBtn')) {
    closeAllPops(false);
    openShortcuts();
    return;
  }
  if (t.closest('#logoutBtn')) {
    closeAllPops();
    announce('Cerraste sesión. En el prototipo no pasa nada más.');
    return;
  }
  if (t.closest('a[href]')) {
    closeAllPops(false);
  }
});
meEl.addEventListener('input', (e) => {
  if (e.target.id === 'fbText') {
    $('#fbSend').disabled = e.target.value.trim().length < 3;
  }
});
meEl.addEventListener('keydown', (e) => {
  if (e.key === 'Escape') {
    e.stopPropagation();
    closeAllPops();
    return;
  }
  const opt = e.target.closest('[data-theme-opt]');
  if (opt && (e.key === 'ArrowLeft' || e.key === 'ArrowRight')) {
    e.preventDefault();
    const i = THEMES.findIndex(([v]) => v === opt.dataset.themeOpt);
    const next = THEMES[(i + (e.key === 'ArrowRight' ? 1 : 2)) % 3][0];
    setTheme(next);
    const btn = $(`[data-theme-opt="${next}"]`, meEl);
    $$('[data-theme-opt]', meEl).forEach((b) => (b.tabIndex = b === btn ? 0 : -1));
    btn.focus();
    return;
  }
  if ((e.key === 'ArrowDown' || e.key === 'ArrowUp') && e.target.tagName !== 'TEXTAREA') {
    e.preventDefault();
    const items = $$('a[href], button:not([disabled]):not([tabindex="-1"]), textarea', meEl);
    const i = items.indexOf(document.activeElement);
    items[(i + (e.key === 'ArrowDown' ? 1 : -1) + items.length) % items.length].focus();
  }
});

/* ---------- Notifications ---------- */

let notifTab = 'inbox';
const TABS = [
  ['inbox', 'Bandeja'],
  ['mail', 'Correos'],
  ['archive', 'Archivadas'],
];
const EMPTY = {
  inbox: ['Bandeja al día', 'Te avisaremos cuando un monitoreo o una búsqueda tengan novedades.'],
  mail: ['Sin correos enviados', 'Aquí verás los correos que Radar envió en tu nombre.'],
  archive: ['Nada archivado', 'Lo que archives desde la bandeja queda aquí.'],
};

function renderNotif() {
  const all = visibleNotifs();
  const tabs = TABS.map(([id, label]) => {
    const n = id === 'inbox' ? all.filter((x) => x.tab === 'inbox' && x.unread).length : 0;
    const sel = id === notifTab;
    return `<button type="button" role="tab" class="tab" id="tab-${id}" aria-selected="${sel}" aria-controls="notifPanel" tabindex="${sel ? 0 : -1}">${label}${n ? `<span class="n" aria-label="${n} sin leer">${n}</span>` : ''}</button>`;
  }).join('');
  $('#notif').innerHTML =
    `<div class="notif-head"><h2 id="notifTitle">Notificaciones</h2><a class="icon-btn" href="#/configuracion/notificaciones" aria-label="Preferencias de notificaciones" data-tip="Preferencias">${icon('gear')}</a></div>` +
    `<div class="tabs" role="tablist" aria-labelledby="notifTitle">${tabs}<span class="tab-ink" aria-hidden="true"></span></div>` +
    `<div class="notif-list" role="tabpanel" id="notifPanel" aria-labelledby="tab-${notifTab}" tabindex="-1"></div>` +
    `<div class="pop-foot"><button type="button" class="btn small ghost" id="archAll">${icon('archive')}Archivar todo</button><a href="#/notificaciones">Ver todas</a></div>`;
  renderNotifList();
  moveInk(false);
}

function renderNotifList() {
  const items = visibleNotifs().filter((n) => n.tab === notifTab);
  const panel = $('#notifPanel');
  $('#archAll').disabled = notifTab !== 'inbox' || !items.length;
  if (!items.length) {
    const [t, d] = EMPTY[notifTab];
    panel.innerHTML = `<div class="notif-empty"><strong>${t}</strong><span>${d}</span></div>`;
    return;
  }
  panel.innerHTML =
    '<ul style="list-style:none;margin:0;padding:0">' +
    items
      .map((n) => {
        const a = appById(n.app);
        const c = clientOf(n.app, n.client);
        const who = isEy() ? `${esc(c.name)} · ${esc(a.name)}` : esc(c.name);
        return (
          `<li class="ni${n.unread ? ' unread' : ''}" data-id="${n.id}"><span class="sev ${n.sev}" role="img" aria-label="${sevText[n.sev]}"></span>` +
          `<button type="button" class="ni-title ni-go" data-go="${n.id}">${esc(n.title)}${n.unread ? '<span class="sr-only">, sin leer</span>' : ''}</button>` +
          `<div class="ni-meta"><span class="seal-badge sm" style="--cover:var(--${a.cover})">${sealSvg(c.code, { lines: 1 })}</span><span>${who}</span><span aria-hidden="true">·</span><span>${esc(n.at)}</span></div>` +
          (notifTab === 'archive' ? '' : `<button type="button" class="icon-btn arch" data-arch="${n.id}" aria-label="Archivar" data-tip="Archivar">${icon('archive')}</button>`) +
          `</li>`
        );
      })
      .join('') +
    '</ul>';
}

function moveInk(animate = true) {
  const tab = $(`#tab-${notifTab}`);
  const ink = $('#notif .tab-ink');
  if (!tab || !ink) {
    return;
  }
  if (!animate) {
    ink.style.transition = 'none';
  }
  ink.style.setProperty('--x', tab.offsetLeft + 'px');
  ink.style.setProperty('--w', tab.offsetWidth + 'px');
  if (!animate) {
    void ink.offsetWidth;
    ink.style.transition = '';
  }
}

function selectTab(id, focus) {
  notifTab = id;
  $$('#notif [role="tab"]').forEach((t) => {
    const on = t.id === 'tab-' + id;
    t.setAttribute('aria-selected', String(on));
    t.tabIndex = on ? 0 : -1;
  });
  $('#notifPanel').setAttribute('aria-labelledby', 'tab-' + id);
  renderNotifList();
  moveInk();
  if (focus) {
    $('#tab-' + id).focus();
  }
}

function refreshNotifCounts() {
  const n = visibleNotifs().filter((x) => x.tab === 'inbox' && x.unread).length;
  const tab = $('#tab-inbox');
  if (tab) {
    $('.n', tab)?.remove();
    if (n) {
      tab.insertAdjacentHTML('beforeend', `<span class="n" aria-label="${n} sin leer">${n}</span>`);
    }
    moveInk();
  }
  updateBell();
}

function toggleNotif() {
  if (openPop?.el.id === 'notif') {
    closeAllPops();
    return;
  }
  renderNotif();
  openPopover($('#notif'), $('#bellBtn'), 'up', $(`#tab-${notifTab}`));
  moveInk(false);
}

function archive(ids) {
  const rows = ids.map((id) => $(`#notif .ni[data-id="${id}"]`)).filter(Boolean);
  const done = () => {
    state.notifs.forEach((n) => {
      if (ids.includes(n.id)) {
        n.tab = 'archive';
        n.unread = false;
      }
    });
    renderNotifList();
    refreshNotifCounts();
    ($('#notif .ni-go') || $('#notifPanel')).focus();
  };
  if (REDUCED.matches || !rows.length) {
    done();
    return;
  }
  rows.forEach((r, i) => {
    r.style.height = r.offsetHeight + 'px';
    r.style.overflow = 'hidden';
    r.style.animationDelay = i * 40 + 'ms';
    r.classList.add('leaving');
  });
  setTimeout(done, 260 + rows.length * 40);
}

const notifEl = $('#notif');
notifEl.addEventListener('click', async (e) => {
  const tab = e.target.closest('[role="tab"]');
  if (tab) {
    selectTab(tab.id.slice(4));
    return;
  }
  const arch = e.target.closest('[data-arch]');
  if (arch) {
    archive([arch.dataset.arch]);
    announce('Notificación archivada');
    return;
  }
  if (e.target.closest('#archAll')) {
    const ids = visibleNotifs()
      .filter((n) => n.tab === 'inbox')
      .map((n) => n.id);
    archive(ids);
    announce(`${ids.length} notificaciones archivadas`);
    return;
  }
  const go = e.target.closest('[data-go]');
  if (go) {
    const n = state.notifs.find((x) => x.id === go.dataset.go);
    n.unread = false;
    updateBell();
    closeAllPops(false);
    if (await setContext(n.app, n.client)) {
      location.hash = '#/busquedas';
    }
    return;
  }
  if (e.target.closest('a[href]')) {
    closeAllPops(false);
  }
});
notifEl.addEventListener('keydown', (e) => {
  if (e.key === 'Escape') {
    e.stopPropagation();
    closeAllPops();
    return;
  }
  const tab = e.target.closest('[role="tab"]');
  if (tab && (e.key === 'ArrowLeft' || e.key === 'ArrowRight')) {
    e.preventDefault();
    const i = TABS.findIndex(([id]) => 'tab-' + id === tab.id);
    selectTab(TABS[(i + (e.key === 'ArrowRight' ? 1 : 2)) % 3][0], true);
  }
});

/* ---------- Tooltips: delayed first, instant while moving between neighbours ---------- */

let tipTimer;
let tipFor = null;
let lastTipAt = 0;

function tipAllowed(el) {
  if (!el.dataset.tip) {
    return false;
  }
  if ('tipRail' in el.dataset) {
    return state.rail && !isMobile();
  }
  return !el.closest('.pop') || el.matches('.icon-btn, [data-theme-opt]');
}

function showTip(el) {
  const tip = $('#tip');
  tip.innerHTML = esc(el.dataset.tip) + (el.dataset.kbd ? `<kbd>${esc(el.dataset.kbd)}</kbd>` : '');
  tip.classList.toggle('instant', Date.now() - lastTipAt < 400);
  tip.hidden = false;
  const r = el.getBoundingClientRect();
  const w = tip.offsetWidth;
  const h = tip.offsetHeight;
  let left;
  let top;
  if (el.closest('.side')) {
    left = r.right + 10;
    top = r.top + (r.height - h) / 2;
  } else {
    left = r.left + (r.width - w) / 2;
    top = r.bottom + 6;
    if (top + h > innerHeight - 8) {
      top = r.top - h - 6;
    }
  }
  tip.style.left = clamp(left, 8, innerWidth - w - 8) + 'px';
  tip.style.top = clamp(top, 8, innerHeight - h - 8) + 'px';
  tipFor = el;
}

function hideTip() {
  clearTimeout(tipTimer);
  if (tipFor) {
    lastTipAt = Date.now();
  }
  tipFor = null;
  $('#tip').hidden = true;
}

function queueTip(el) {
  clearTimeout(tipTimer);
  if (!tipAllowed(el)) {
    return;
  }
  const delay = Date.now() - lastTipAt < 400 || tipFor ? 0 : 500;
  tipTimer = setTimeout(() => showTip(el), delay);
}

document.addEventListener('pointerover', (e) => {
  const el = e.target.closest('[data-tip]');
  if (el && el !== tipFor) {
    if (tipFor) {
      hideTip();
    }
    queueTip(el);
  } else if (!el && tipFor) {
    hideTip();
  } else if (!el) {
    clearTimeout(tipTimer);
  }
});
document.addEventListener('focusin', (e) => {
  const el = e.target.closest?.('[data-tip]');
  if (el && e.target.matches(':focus-visible')) {
    queueTip(el);
  } else {
    hideTip();
  }
});
document.addEventListener('focusout', hideTip);
document.addEventListener('pointerdown', hideTip);

/* ---------- Mobile drawer ---------- */

function openDrawer() {
  document.documentElement.classList.add('drawer');
  $('#scrim').hidden = false;
  $('#menuBtn').setAttribute('aria-expanded', 'true');
  $('#main').inert = true;
  $('.topbar').inert = true;
  ($('#credBtn') || $('#nav a')).focus();
}

function closeDrawer(returnFocus = false) {
  if (!document.documentElement.classList.contains('drawer')) {
    return;
  }
  document.documentElement.classList.remove('drawer');
  $('#scrim').hidden = true;
  $('#menuBtn').setAttribute('aria-expanded', 'false');
  $('#main').inert = false;
  $('.topbar').inert = false;
  if (returnFocus) {
    $('#menuBtn').focus();
  }
}

/* ---------- Shortcuts and shell events ---------- */

function openShortcuts() {
  $('#kbdList').innerHTML = shortcutsHtml();
  $('#kbdDlg').showModal();
}

let gPending = 0;
document.addEventListener('keydown', (e) => {
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
    e.preventDefault();
    if (isMobile() && !document.documentElement.classList.contains('drawer') && $('#credBtn')) {
      openDrawer();
    }
    openCtx();
    return;
  }
  if (e.key === 'Escape') {
    if (openPop) {
      closeAllPops();
    } else {
      closeDrawer(true);
    }
    return;
  }
  const t = e.target;
  if (e.ctrlKey || e.metaKey || e.altKey || t.closest?.('input, textarea, select, [contenteditable], dialog')) {
    return;
  }
  if (e.key === '[' && !isMobile()) {
    toggleRail();
    hideTip();
  } else if (e.key === '?') {
    openShortcuts();
  } else if (e.key.toLowerCase() === 'g') {
    gPending = Date.now();
  } else if (Date.now() - gPending < 900 && ['b', 'i'].includes(e.key.toLowerCase())) {
    location.hash = e.key.toLowerCase() === 'b' ? '#/buscar' : '#/inicio';
    gPending = 0;
  }
});

document.addEventListener('click', (e) => {
  const t = e.target;
  if (t.closest('#credBtn')) {
    openCtx();
  } else if (t.closest('#meBtn')) {
    toggleMe();
  } else if (t.closest('#bellBtn')) {
    toggleNotif();
  } else if (t.closest('#railBtn')) {
    toggleRail();
    hideTip();
  } else if (t.closest('#menuBtn')) {
    openDrawer();
  } else if (t.closest('#scrim')) {
    closeDrawer(true);
  }
});

$('#persona').addEventListener('change', (e) => {
  closeAllPops(false);
  state.persona = e.target.value;
  store.set('persona', state.persona);
  state.notifs = NOTIFS.map((n) => ({ ...n }));
  state.dirty = false;
  notifTab = 'inbox';
  loadPersonaContext();
  renderShell();
  if (ADMIN_PAGES.has(route().page) && !persona().admin) {
    location.hash = '#/inicio';
  } else {
    renderNav();
    renderPage();
  }
  announce(`Viendo el portal como ${persona().role}`);
});

if (isEy() && state.start === 'ask' && !isMobile()) {
  setTimeout(openCtx, 250);
}
