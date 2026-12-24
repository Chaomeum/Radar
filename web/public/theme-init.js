// Aplica el tema guardado antes del primer pintado (sin destello claro en modo oscuro). Es un archivo aparte porque la
// CSP del portal (`script-src 'self'`) no admite scripts en línea. Debe coincidir con PreferencesService.
(function () {
  var theme = null;
  try {
    theme = localStorage.getItem('radar.theme');
  } catch (e) {}
  if (theme !== 'light' && theme !== 'dark') {
    theme =
      window.matchMedia && matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
  }
  document.documentElement.dataset.theme = theme;
})();
