/*
 * Behaviour shared by the Power BI mockups. The portal's CSP (script-src 'self') blocks inline scripts and
 * handlers, so every page loads this file from <head>. Without JS every view stays visible.
 */
document.documentElement.classList.add('js');

/*
 * The portal (/tableros) frames these pages with ?embed=1: they drop their own chrome, links between
 * mockups navigate the portal itself, and ?rol=client|staff fixes the role to the signed-in user's.
 */
var params = new URLSearchParams(window.location.search);
var embedded = params.get('embed') === '1';
var lockedRole = embedded && /^(client|staff)$/.test(params.get('rol')) ? params.get('rol') : null;
if (embedded) {
  document.documentElement.classList.add('embedded');
}

document.addEventListener('DOMContentLoaded', function () {
  if (embedded) {
    document.querySelectorAll('a[href]').forEach(function (a) {
      var page = /^([a-z]+)\.html$/.exec(a.getAttribute('href'));
      if (page) {
        a.setAttribute('href', page[1] === 'index' ? '../../tableros' : '../../tableros/' + page[1]);
        a.setAttribute('target', '_top');
      }
    });
  }

  var toggle = document.querySelector('.menu-toggle');
  if (toggle) {
    toggle.addEventListener('click', function () {
      var open = document.getElementById('lateral').classList.toggle('open');
      toggle.setAttribute('aria-expanded', open ? 'true' : 'false');
    });
  }

  // Report parameters are illustrative: submitting them must not reload the page.
  document.querySelectorAll('form.filter-bar').forEach(function (form) {
    form.addEventListener('submit', function (event) {
      event.preventDefault();
    });
  });

  var buttons = document.querySelectorAll('[data-role]');
  if (!buttons.length) {
    return;
  }
  function setRole(role) {
    buttons.forEach(function (b) {
      var on = b.getAttribute('data-role') === role;
      b.setAttribute('aria-pressed', on ? 'true' : 'false');
      b.classList.toggle('secondary', !on);
    });
    document.querySelectorAll('[data-role-panel]').forEach(function (p) {
      p.hidden = p.getAttribute('data-role-panel') !== role;
    });
    var badge = document.querySelector('[data-role-badge]');
    badge.textContent = role === 'client' ? 'Cliente' : 'Personal EY';
    badge.classList.toggle('client', role === 'client');
  }
  buttons.forEach(function (b) {
    b.addEventListener('click', function () {
      setRole(b.getAttribute('data-role'));
    });
  });
  if (lockedRole) {
    document.querySelectorAll('.role-switch').forEach(function (s) {
      s.hidden = true;
    });
  }
  setRole(lockedRole || 'staff');
});
