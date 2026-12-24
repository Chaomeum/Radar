# Cobertura de fuentes

Estado de las fuentes pedidas por Patrick (34 códigos + Banco de Inglaterra). Las **Implementadas** tienen scraper .NET, perfil `Http` o `Browser`, `is_active = 1` (migraciones `V20261216000100`, `V20261216000200` y `V20261216000300`) y pruebas con fixtures sin red. Las **Desactivadas / Pendientes** están en el catálogo con `is_active = 0` y perfil Python, sin scraper .NET, y se reactivan con una migración o con `PATCH /api/v1/admin/sources/{code}` cuando exista el scraper o worker.

Evidencia: pruebas HTTP con `curl` desde Windows, 2026-12. «Simple» = sin cabeceras de navegador (cliente por defecto); «Navegador» = User-Agent Chrome + `Accept`, `Accept-Language`, `Sec-Fetch-Mode`, `Upgrade-Insecure-Requests`.

## Resumen

| Estado | Cantidad |
|---|---|
| Implementadas | 25 (UETERR, ONUNC, GAFI, FTO, FTODELIST, DIE, FINRA, FCPA, SECENF, PACO, SUPERSOC, SIMEVRL, SIGEP, WBDEBARRED, PCAOB, VENDATA, PANAMULTA, PANAINHAB, GACETABO, GACETAPA, TEL, DEA, MINJUSLJ, IAREGALOS, IAVIAJES) |
| Cubierta por una fuente existente | 1 (Banco de Inglaterra → `UK`) |
| Desactivadas con evidencia | 9 (OTORONGO, DIAN, SIMEVJD, SIMEVAC, SIMEVCO, SIMEVCA, RPP, CJRD, SICOPCR) |

### Chromium de Playwright (2026-12)

Se instaló con `pip install playwright` y `python -m playwright install chromium`. Detrás del proxy corporativo la descarga falla con `UNABLE_TO_GET_ISSUER_CERT_LOCALLY`; se resuelve con `$env:NODE_OPTIONS='--use-system-ca'`. Con el navegador real se sondearon todas las fuentes pendientes: **Chromium headless** sigue bloqueado por state.gov (403) y dea.gov (403 Akamai), pero **Chromium con ventana** (`headless=False`) responde 200 en ambos, así que TEL y DEA usan `IBrowserProvider.NewHeadedContextAsync`; el contenedor del worker lo ejecuta bajo Xvfb (`xvfb-run`, no verificado en un contenedor). Probado de extremo a extremo contra los sitios reales: GACETAPA (10 documentos para «Odebrecht»), TEL («Al-Rashid Trust» 100/100), DEA (fugitivo real encontrado), IAREGALOS (56 registros) e IAVIAJES (15) para «Laura Alonso», y la descarga del Banco Mundial (clave descubierta en tiempo de ejecución, 1 272 registros revisados; la clave no se guarda en el repositorio).

## Implementadas

| Fuente | Código | Cómo se consulta |
|---|---|---|
| Terroristas UE (CP 931) | UETERR | Programa `TERR` de los Financial Sanctions Files de la UE (`EuTerroristScraper`) |
| ONU lista no consolidada | ONUNC | Regímenes de comités del consolidated.xml del Consejo de Seguridad, con el comité como programa (`UnCommitteesScraper`). La SBS no publica un archivo distinto: es el mismo dataset visto por comité |
| GAFI/FATF alto riesgo y bajo monitoreo | GAFI | Coincidencia por país del tercero con las listas guardadas en `settings` (`highRisk`, `increasedMonitoring`, códigos ISO). `fatf-gafi.org`: Simple 403, Navegador 200 en la portada pero 200 con desafío Cloudflare («Just a moment...») en las páginas de detalle, por lo que la lista se versiona en settings y se actualiza tras cada plenaria (`FatfScraper`) |
| FTO designadas / retiradas | FTO, FTODELIST | Tablas de `state.gov/foreign-terrorist-organizations/`: Simple 403, Navegador 200 (el cliente `radar-sources` envía User-Agent Chrome) (`HtmlTableListScraper`) |
| Designated Individuals and Entities | DIE | Lista SDN de OFAC filtrada por programa `SDGT`/`FTO` (`OfacProgramScraper`): replica las designaciones del Departamento de Estado |
| FINRA | FINRA | API pública de BrokerCheck (`api.brokercheck.finra.org/search/{firm|individual}`), hallazgo si hay *disclosures* (`FinraScraper`) |
| SEC Enforcement y Press Releases | SECENF | RSS de litigation releases, procedimientos administrativos y press releases con User-Agent identificado (`SecEnforcementScraper`) |
| FCPA Cases | FCPA | Mismos RSS de la SEC filtrados por «Foreign Corrupt Practices». `sec.gov/enforcement-litigation/fcpa-cases` responde 404 con User-Agent identificado y la página del DOJ devuelve una página de error sin contenido |
| PACO | PACO | Socrata `4n4q-k399` (multas y sanciones SECOP I) |
| Superintendencia de Sociedades | SUPERSOC | Socrata `dd55-74ss` (sociedades vigiladas) |
| SIMEV – Representantes legales | SIMEVRL | Socrata `sr9n-792w` (entidades vigiladas por la Superfinanciera, con representante legal) |
| SIGEP | SIGEP | Socrata `3qxn-uc22` (PEP / servidores públicos) |
| Banco Mundial (inhabilitadas) | WBDEBARRED | API pública del sitio (`apigwext.worldbank.org/dvsvc/...`) con la clave pública que la propia página publica (`propApiKey`); no es un secreto (`WorldBankDebarredScraper`) |
| PCAOB | PCAOB | API de búsqueda HawkSearch que usa `pcaobus.org` (índice y client guid leídos de la página): `PcaobScraper` |
| Vendata Venezuela | VENDATA | Libro .xlsx de sanciones enlazado en `vendata.org` (hojas Sancionados y Empresas sancionadas, URL descubierta en la página): `VendataScraper` |
| Panamá Compra multadas / inhabilitadas | PANAMULTA, PANAINHAB | Servicio público `AmbientePublico.asmx/ProveedoresMultados` y `proveedoresInhabilitados` (~240 filas cada uno): `PanamaCompraScraper` |
| Gaceta Oficial de Bolivia | GACETABO | Buscador público `normas/busquedag1?q=` (HTML), coincidencia exacta del nombre en título/resumen: `GacetaBoliviaScraper` |
| Gaceta Oficial de Panamá (palabras clave y entidad) | GACETAPA | Búsqueda avanzada `gacetaoficial.gob.pa/busqueda-avanzada` (formulario con token de sesión Laravel, rellenado con Chromium headless; **no hay hCaptcha**: la evidencia anterior era errónea). Devuelve entidad, número de gaceta, fecha y título: `GacetaPanamaScraper` |
| Terrorist Exclusion List | TEL | `state.gov/terrorist-exclusion-list/` leída con Chromium con ventana (headless: 403); sección «Designees» con alias a.k.a./f.k.a.: `TelScraper` |
| DEA fugitivos | DEA | `dea.gov/fugitives/all?keywords=` con Chromium con ventana (headless: 403 Akamai); tarjetas `teaser__heading`: `DeaScraper` |
| Minjus Lava Jato | MINJUSLJ | No existe lista pública; lista versionada en código (2026-12-16) con la nota de prensa del Minjus de cada empresa (Odebrecht, ICCGSA). Solo crece con empresas nombradas en una nota del Minjus: `LavaJatoScraper` |
| Instituto Anticorrupción – Regalos y Viajes | IAREGALOS, IAVIAJES | Se asume la Oficina Anticorrupción de Argentina. Datos abiertos CKAN `datos.jus.gob.ar` (`registro-de-obsequios-a-funcionarios-publicos`, `registro-de-viajes-financiados-por-terceros`), CSV más reciente, coincidencia por CUIT/CUIL o nombre: `ArgentinaAnticorruptionScraper` |
| Banco de Inglaterra (sanciones financieras) | UK | Las sanciones financieras del Reino Unido (OFSI/HM Treasury) ya están en la fuente `UK`. `ofsistorage.../ConList.csv`: 409; `bankofengland.co.uk/financial-sanctions`: 404 |

## Desactivadas / pendientes (con evidencia)

| Fuente | Código | URL probada | Simple / Navegador | Pendiente |
|---|---|---|---|---|
| Otorongo | OTORONGO | `otorongo.ojo-publico.com`, `otorongo.club` (Edge y Chromium, 2026-12) | `ERR_NAME_NOT_RESOLVED`; `otorongo.club` 502 Bad Gateway (nginx); `www.otorongo.club` sin conexión | El proyecto ya no tiene dominio público activo; sin API ni datos verificables. Se reactiva si vuelve a publicarse |
| DIAN | DIAN | datos.gov.co (`8tdc-u2ga`); `dian.gov.co/.../Proveedores-Ficticios.aspx` | 200 / 200; la página de proveedores ficticios 404 | El único dataset de la DIAN es el de entidades del régimen tributario especial (no adverso); no hay datos abiertos de estado tributario ni listado adverso público |
| SIMEV Junta Directiva, Agente de cumplimiento, Contadores, Comité de auditoría | SIMEVJD, SIMEVAC, SIMEVCO, SIMEVCA | `superfinanciera.gov.co/SIMEV2/` (Edge) y `datos.gov.co/api/catalog/v1?q=...` | La SPA consume `sfcservices/SIMEV2/...` y responde 401 sin el token de sesión de la aplicación; el catálogo abierto no tiene estos datasets (`sr9n-792w` solo trae representantes legales; `fs36-azrv` es sanciones JCC, ya en `CONTADORES`) | Requiere el token de sesión de la SPA: no es un dato público |
| Gaceta Oficial de Panamá | GACETAPA | `gacetaoficial.gob.pa` (Edge) | 200 / 200 con hCaptcha | El buscador exige hCaptcha real (sitekey `dd6e16a7-...`); sin resolver captcha no hay consulta. `datosabiertos.gob.pa` también pide captcha de imagen |
| Registro Público de la Propiedad | RPP | `registropublico.gob.pa` (Edge, Chromium headless y con ventana) | sin conexión / `ERR_TIMED_OUT` en los tres navegadores | Sin acceso público; requiere usuario y pago |
| Consultoría Jurídica (RD) | CJRD | `consultoria.gov.do`, `dgcp.gob.do`, `datosabiertos.dgcp.gob.do` (Edge y Chromium) | 200 / 503; 403 / 403 | `dgcp.gob.do` responde 403 con desafío gestionado de Cloudflare incluso con Chromium con ventana tras 20 s de espera; `consultoria.gov.do` no ofrece un registro consultable; el portal de datos abiertos de la DGCP (SPA Vite, API `/api-dgcp/v1`) no tiene dataset de inhabilitados ni sanciones (sin «inhabilit»/«sancion» en el bundle; `/download` 405) |
| SICOP Costa Rica | SICOPCR | `sicop.go.cr` (Edge, Chromium headless y con ventana) | 301 / headless: página de error; con ventana: 200 | Con ventana carga la SPA (API `prod-api.sicop.go.cr`), pero la consulta pública de proveedores (`/app/module/epum/public/public-supplier-list`) solo lista proveedores registrados (nombre, cédula, UNSPSC), no sanciones; no hay registro público de inhabilitados |
Cada fuente pendiente conserva el motivo en su descripción del catálogo. Todas se probaron con Edge real, con Chromium de Playwright (headless y con ventana) y con `curl`.