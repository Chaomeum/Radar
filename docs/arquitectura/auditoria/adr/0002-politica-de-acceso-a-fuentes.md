# ADR propuesto 0002: política de acceso a fuentes (términos de uso, anti-bot y captcha)

- **Estado:** Propuesto
- **Origen:** auditoría de arquitectura, hallazgos HAL-002 y HAL-006
- **Requiere:** decisión de Legal / Riesgo de EY (pregunta P-04)

## Contexto

Varias fuentes se consultan con técnicas cuyo objetivo declarado es evitar controles anti-bot: Chromium con cabeza bajo Xvfb
para no ser bloqueado por Cloudflare/Akamai (`SunatScraper.cs:73-75`, `TelScraper.cs:72`, `DeaScraper.cs:11,54`,
`PlaywrightBrowserProvider.cs:51-57,82-97`), User-Agent de Chrome simulado (`ServiceCollectionExtensions.cs:20-42`),
huella TLS de Chrome con `curl_cffi` (`interpol.py:117`), una clave de API extraída del HTML de una página
(`WorldBankDebarredScraper.cs:18-38`) y un extra de OCR de captchas declarado (`pyproject.toml:17`). No hay registro de
revisión de términos de uso ni de `robots.txt`. Lo correcto ya existe en un caso: SUNAT detecta el captcha y no lo resuelve.
EY es una firma auditora: la forma de obtener la evidencia debe ser defendible.

## Decisión

1. Cada fuente del catálogo tiene un **registro de acceso**: base legal, URL de los términos de uso revisados y fecha, método
   aprobado (`api-oficial`, `descarga-publica`, `http-simple`, `navegador`), si se permite identificar a Radar en el
   User-Agent, y quién lo aprobó.
2. Prohibido sin aprobación expresa en el registro: resolver captchas (manual u OCR), suplantar huellas TLS o de navegador,
   reutilizar credenciales o claves extraídas de páginas, eludir límites de tasa.
3. Una fuente sin registro aprobado no se puede activar (validación en catálogo y prueba).
4. Las fuentes activas sin registro se desactivan por migración hasta su revisión; el extra `ddddocr` se elimina.
5. La cobertura comunicada al cliente se genera desde el catálogo activo, por país.

## Alternativas consideradas

- **Mantener las técnicas y documentarlas:** no reduce el riesgo legal.
- **Pasar a proveedores de datos con licencia** (listas consolidadas comerciales): menor riesgo, coste recurrente; compatible
  con esta política como método `api-oficial`.

## Consecuencias

- Algunas fuentes pueden quedar inactivas: hay que comunicarlo y reflejarlo en la cobertura.
- Nuevo campo/tabla de catálogo (migración aditiva) y validación en `SourceSettingsRules`.
- El worker Python pierde su única justificación técnica actual (ver ADR propuesto 0007).
