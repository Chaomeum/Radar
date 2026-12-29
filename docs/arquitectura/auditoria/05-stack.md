# 05 — Evaluación del stack

Fase 4. La pregunta no es «.NET sí o no», sino qué tecnología conviene para cada responsabilidad.

## 1. Stack actual (confirmado en el inventario)

| Responsabilidad | Hoy | Evidencia |
| --- | --- | --- |
| API y núcleo transaccional | .NET 10, ASP.NET Core, EF Core 10, chassis interno `FvIntegrityAi.Chassis.*` 0.1.1 | `src/Radar.Api/Program.cs:18-27`, `Directory.Packages.props:5-55` **[Hecho]** |
| Ingesta y scraping | .NET: HttpClient, AngleSharp, Playwright (Chromium); Python: `curl_cffi` (una fuente inactiva) | `src/Radar.Sources/`, `workers/python/` **[Hecho]** |
| Normalización y coincidencias | .NET (y duplicado en Python `matching.py:1-70`); sin grafo de propiedad | **[Hecho]** |
| Orquestación de IA | .NET, llamada HTTP directa a Azure AI Foundry (`instructions` separadas de `input`, `store=false`, `json_schema` estricto) | `FoundryRiskClassifier.cs:215-254` **[Hecho]** |
| Frontend | Angular 22 (standalone + signals), MSAL | `web/package.json` **[Hecho]** |
| Persistencia | SQL Server (relacional, JSON en `payload`), Azure Blob; sin motor de búsqueda de texto ni grafo | `RadarDbContext.cs`, `BlobEvidenceStore.cs` **[Hecho]** |

Peso del código por lenguaje (líneas, `git ls-files` + conteo): C# 43 916 (src + tests), TypeScript/HTML/SCSS 28 702,
Python 1 616 **[Hecho]**. Dos autores concentran 198 de 199 commits recientes (`git shortlog -sn --since="6 months ago"`) **[Hecho]**.

**Conocimiento del equipo:** se infiere fuerte en .NET y Angular y débil en Python por volumen y frecuencia de cambios
**[Inferencia]**. Hay que confirmarlo (pregunta P-01 en [09](09-preguntas-abiertas.md)); si el equipo tiene experiencia real
en Python, la matriz del punto 3 cambia.

**Restricciones de nube y de EY:** se usa Azure (VM de QA, Blob, Entra ID, Foundry) **[Hecho]**. Las restricciones
corporativas de EY sobre lenguajes, imágenes base, regiones y servicios PaaS aprobados: **No verificado** (P-02).

## 2. Criterios y pesos

| Criterio | Peso | Por qué este peso |
| --- | --- | --- |
| Conocimiento actual del equipo | 25 % | Equipo de dos personas; cada lenguaje extra duplica la carga cognitiva |
| Madurez del ecosistema para la tarea | 20 % | Bibliotecas concretas que ahorran meses |
| Encaje con lo que viene (FollowTheMoney, malla, IA) | 20 % | Las funcionalidades siguientes definen el valor |
| Operación y seguridad en Azure / EY | 15 % | Imágenes, escaneo, identidad administrada, soporte corporativo |
| Costo de migrar el código existente | 10 % | Hay ~44 k líneas de C# funcionando y probadas |
| Costo de operar un sistema políglota | 10 % | Dos toolchains, dos pipelines, contratación |

Escala 1 (malo) a 5 (bueno). Total = Σ (nota × peso). Las notas de «conocimiento» son **[Inferencia]** hasta responder P-01.

## 3. Matriz por responsabilidad

### 3.1 API y núcleo transaccional

| Opción | Equipo | Ecosistema | Encaje | Operación | Migrar | Políglota | **Total** |
| --- | --- | --- | --- | --- | --- | --- | --- |
| .NET (actual: ASP.NET Core, EF Core) | 5 | 5 | 4 | 5 | 5 | 5 | **4,80** |
| Python (FastAPI, SQLAlchemy, Pydantic) | 2 | 4 | 4 | 4 | 1 | 2 | 3,00 |
| TypeScript (NestJS, Prisma) | 3 | 4 | 3 | 4 | 1 | 2 | 3,05 |

**Recomendación: .NET.** Nada en las funcionalidades futuras exige otro lenguaje para clientes, búsquedas, casos, evidencia y
permisos.

### 3.2 Ingesta y scraping (64 fuentes + 32 planificadas; sitios que cambian, PDF, imágenes escaneadas)

| Opción | Equipo | Ecosistema | Encaje | Operación | Migrar | Políglota | **Total** |
| --- | --- | --- | --- | --- | --- | --- | --- |
| .NET (HttpClient, AngleSharp, Microsoft.Playwright, PdfPig; OCR vía Azure AI Document Intelligence) | 5 | 4 | 4 | 5 | 5 | 5 | **4,60** |
| Python (httpx, Scrapy, Playwright, pdfplumber, pytesseract) | 2 | 5 | 4 | 4 | 1 | 2 | 3,20 |
| TypeScript (Crawlee, Playwright) | 3 | 4 | 3 | 4 | 1 | 2 | 3,05 |

Python tiene el ecosistema de scraping más amplio, pero la ventaja diferencial que hoy justifica el worker Python es
`curl_cffi` para suplantar la huella TLS de Chrome (`interpol.py:117`), es decir, evasión anti-bot (HAL-002). Si esa técnica
no se aprueba, la ventaja se reduce a bibliotecas que tienen equivalente en .NET. El OCR de documentos escaneados se resuelve
mejor con un servicio gestionado (Document Intelligence) que es agnóstico al lenguaje **[Inferencia]**.

**Recomendación: .NET.**

### 3.3 Procesamiento de datos y resolución de entidades (normalización, coincidencias, grafos de propiedad)

| Opción | Equipo | Ecosistema | Encaje | Operación | Migrar | Políglota | **Total** |
| --- | --- | --- | --- | --- | --- | --- | --- |
| .NET (reimplementar el esquema FtM desde su YAML; FuzzySharp / reglas propias; sin `nomenklatura`) | 5 | 2 | 2 | 5 | 4 | 5 | **3,70** |
| Python (`followthemoney`, `nomenklatura`, `rigour`; opcional `splink`) | 2 | 5 | 5 | 4 | 3 | 2 | **3,60** |
| .NET núcleo + Python solo como herramienta offline (sin servicio) | 4 | 4 | 4 | 5 | 4 | 3 | **4,05** |

Costo de reimplementar frente a usar **[Inferencia]**:

- El **modelo** FollowTheMoney (esquemas `Person`, `Company`, `Ownership`, `Directorship`…) es un conjunto de definiciones
  declarativas; usarlo como formato de datos e intercambio desde .NET es abordable (M).
- `nomenklatura` aporta resolución de entidades con juicios humanos, deduplicación, almacén por declaraciones y
  cruces (*xref*). Reimplementarlo es L–XL y es justo lo que una malla societaria necesita si se consolidan varias fuentes de
  registros. Usarlo implica un servicio Python con frontera clara.

**Recomendación condicionada:** empezar en .NET usando FtM como **formato** de entidades y relaciones; introducir un servicio
Python de **ingesta y resolución de entidades** solo cuando la especificación de malla societaria (que hoy no existe,
HAL-010) confirme que se necesita resolución entre fuentes a escala. La diferencia en la matriz (3,70 frente a 3,60) es menor
que la incertidumbre de las notas: esta decisión depende de P-01 (equipo) y P-06 (especificación de malla) y se registra en el
ADR propuesto [0007](adr/0007-frontera-python-followthemoney.md).

### 3.4 Orquestación de IA (llamadas a LLM, extracción, clasificación, evaluación)

| Opción | Equipo | Ecosistema | Encaje | Operación | Migrar | Políglota | **Total** |
| --- | --- | --- | --- | --- | --- | --- | --- |
| .NET (Azure.AI.OpenAI / Microsoft.Extensions.AI, salidas estructuradas) | 5 | 4 | 4 | 5 | 5 | 5 | **4,60** |
| Python (openai, Azure AI Evaluation SDK, LangChain) | 2 | 5 | 4 | 4 | 1 | 2 | 3,20 |

**Recomendación: .NET para producción.** Para **evaluación** (conjuntos de casos, métricas por categoría) se puede usar Python
como herramienta fuera de producción sin coste de operación políglota (HAL-022).

### 3.5 Frontend

| Opción | Equipo | Ecosistema | Encaje | Operación | Migrar | Políglota | **Total** |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Angular (actual) | 5 | 5 | 4 | 5 | 5 | 5 | **4,80** |
| React | 2 | 5 | 4 | 5 | 1 | 4 | 3,55 |
| Blazor | 3 | 3 | 3 | 5 | 1 | 5 | 3,30 |

**Recomendación: Angular.** Para un grafo de malla societaria hay bibliotecas de visualización agnósticas (Cytoscape.js,
Sigma.js) **[Inferencia]**.

### 3.6 Persistencia (relacional, búsqueda de texto, grafo)

| Opción | Equipo | Ecosistema | Encaje | Operación | Migrar | Políglota | **Total** |
| --- | --- | --- | --- | --- | --- | --- | --- |
| SQL Server (actual) + full-text + tablas de grafo (`NODE`/`EDGE`, `MATCH`) si hace falta | 5 | 4 | 4 | 5 | 5 | 5 | **4,60** |
| SQL Server + Azure AI Search para texto/nombres | 3 | 5 | 4 | 4 | 3 | 4 | 3,85 |
| PostgreSQL | 2 | 5 | 4 | 4 | 1 | 3 | 3,30 |
| Base de grafos dedicada (Neo4j, Cosmos DB Gremlin) | 1 | 4 | 5 | 3 | 3 | 2 | 3,00 |

**Recomendación: SQL Server.** La malla societaria típica (pocos saltos de propiedad) cabe en tablas de relación o de grafo
de SQL Server; añadir Azure AI Search solo si la búsqueda de nombres en la base compartida (modo light) lo exige por volumen.
Revisar si las consultas recursivas superan 3–4 saltos con latencia aceptable antes de traer otra base.

## 4. Opción «todo .NET», evaluada con la misma seriedad

| A favor | En contra |
| --- | --- |
| Un toolchain, un pipeline, un equipo; las reglas de arquitectura (ArchUnit) cubren todo | Reimplementar `nomenklatura` si la malla requiere resolución de entidades entre fuentes (L–XL) |
| Retira el worker Python, hoy sin valor en producción (HAL-017) | Pierde `curl_cffi`: algunas fuentes protegidas dejarían de ser accesibles (aceptable si HAL-002 las desaprueba) |
| Elimina la duplicación de matching y los mirrors de contratos en Python | Evaluación de IA con menos herramientas listas (mitigable con Python offline) |

**Veredicto:** «todo .NET» es la opción por defecto para los próximos 6 meses. Python entra solo como **servicio** de
ingesta y resolución de entidades con frontera Kafka (la misma que ya existe), y solo si se cumplen las dos condiciones del
ADR 0007 propuesto. Esa frontera coincide con la de un desplegable justificado en [03](03-servicios.md) (worker de ejecución,
sin acceso a SQL).

## 5. Resumen

| Responsabilidad | Recomendación |
| --- | --- |
| API y núcleo | .NET |
| Ingesta y scraping | .NET |
| Resolución de entidades y grafo | .NET con formato FtM; servicio Python con `nomenklatura` solo si la especificación lo exige |
| Orquestación de IA | .NET; evaluación con Python offline opcional |
| Frontend | Angular |
| Persistencia | SQL Server (+ Azure AI Search si el modo light lo exige) |
