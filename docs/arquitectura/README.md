# Arquitectura de Radar: visión técnica

Estado del código en `main` a 2026-12-16 (172a998). Estos documentos explican **cómo funciona Radar hoy** y qué falta,
con referencias al código (`archivo:línea`). Las decisiones y su porqué están en los [ADR](../adr/); aquí se resumen y
se enlazan.

| Documento | Responde |
| --- | --- |
| [Búsqueda y relevancia](busqueda.md) | Cómo viaja una búsqueda, cómo se reutilizan los resultados, el filtro por fechas de medios adversos, los carriles y la prioridad, la clasificación y cómo se asegura que una noticia sea relevante. |
| [Seguridad e integraciones](seguridad-e-integraciones.md) | Autenticación, autorización y aislamiento por cliente; claves de API; webhooks; protección de datos; el mapeo de alias del tipo de sujeto; brechas abiertas. |
| [Extensibilidad e IA](extensibilidad-e-ia.md) | Puntos de extensión, reglas que lo protegen, la IA que ya existe y dónde integrar IA para interpretar los resultados. |

## Respuestas cortas

- **Reutilización.** Hay dos mecanismos. El primero es una caché por cliente, sujeto y fuente (`cache_ttl_hours`; para
  AM, 72 h), que solo reutiliza resultados completos. El segundo pasa el resultado anterior a la fuente, que lo usa como
  entrada (ADR 0012): reutiliza enlaces resueltos y clasificaciones. Está programado, pero en el código sale apagado
  (`Radar:Reuse:PreviousResult:Mode = Off`). No se comparte nada entre clientes.
- **Fechas en medios adversos.** AM busca el último año (`lookbackDays`, 365 por defecto). A Google se le pide por
  ventanas de 92 días con `after:`/`before:`; Bing no admite rango y se filtra al leer. Las notas sin fecha pasan. La
  petición no tiene un campo de periodo. El PR #137 (abierto desde el 2026-12-07) propone un periodo opcional.
- **Rendimiento.** Se aplicaron seis de los siete patrones del ADR 0011:
  - plazo desde el despacho;
  - prioridad interactiva/masiva y reparto justo por cliente;
  - límite de creación por cliente y liberación pausada del monitoreo;
  - mamparo `Slow` para AM y GOBPE;
  - ritmo y disyuntor por proveedor de noticias.

  Todos salen apagados en el código y se encienden por configuración. En la ráfaga de QA del 2026-12-10 estaban
  encendidos. Falta el paso 6: más particiones y réplicas, que es operación.
- **Clasificación.** Es determinista por defecto (`taxonomy-v2`, sin IA ni costo). `foundry-v1` (Azure AI Foundry) es
  opcional y, si falla, cae a `taxonomy-v2`. El nivel de riesgo es la severidad más alta entre los hallazgos.
- **Relevancia.** Una nota se convierte en hallazgo solo si pasa cinco filtros:
  1. menciona al sujeto (puntuación ≥ 0,5);
  2. el clasificador decide que trata de él;
  3. es adversa;
  4. su relevancia es ≥ 0,6;
  5. no repite un hecho ya contado (ADR 0015).

  Una simple mención limita la severidad a Baja.
- **Seguridad.**
  - **Autenticación:** Entra ID para personas y administración. Para aplicaciones como iHub, una clave de API por
    aplicación, con roles de cliente y cerrada por defecto en cada endpoint.
  - **Aislamiento:** un filtro global por cliente en EF Core.
  - **Webhooks:** firmados con HMAC y con protección SSRF.
- **Mapeo de alias.** Es una lista global que administra EY y se traduce solo al leer el cuerpo de la petición. El resto
  del sistema solo ve `Company` o `Person`.
- **Extensibilidad e IA.** Una fuente nueva es una clase `ISourceScraper` más una fila de catálogo. La IA entra por
  `IRiskClassifier`. Para interpretar resultados se propone una etapa nueva después del cierre, apagada y en modo sombra.
  Ver [Extensibilidad e IA](extensibilidad-e-ia.md#ia-para-interpretar-los-resultados).

## Nivel 1: contexto (C4)

```mermaid
---
title: "Integrity Radar: contexto"
---
flowchart TB
    analista(["<b>Analista u operador</b><br/>[Persona]<br/>EY o personal del cliente, usa el portal"]):::person
    admin(["<b>Administrador EY</b><br/>[Persona]<br/>Clientes, aplicaciones, fuentes, claves y alias"]):::person
    ihub["<b>iHub AI y otras aplicaciones</b><br/>[Sistema externo]<br/>Crean búsquedas por API y reciben webhooks"]:::ext
    radar["<b>Integrity Radar</b><br/>[Sistema]<br/>Screening de personas y empresas contra fuentes públicas"]:::system
    fuentes["<b>Fuentes públicas</b><br/>[Sistema externo]<br/>Listas de sanciones, registros, Google Noticias, Bing"]:::ext
    entra["<b>Microsoft Entra ID</b><br/>[Sistema externo]<br/>Identidad de personas y aplicaciones"]:::ext
    foundry["<b>Azure AI Foundry</b><br/>[Sistema externo]<br/>Modelo de clasificación (opcional)"]:::ext
    pbi["<b>Power BI</b><br/>[Sistema externo]<br/>Tableros sobre vistas de reporte"]:::ext

    analista -- "Busca, revisa y descarga informes<br/>[HTTPS]" --> radar
    admin -- "Administra<br/>[HTTPS]" --> radar
    ihub <-- "Crea y lee búsquedas [REST /api/v1 + X-Api-Key]<br/>Recibe el aviso de cierre [webhook firmado HMAC]" --> radar
    radar -- "Consulta<br/>[HTTP o navegador]" --> fuentes
    radar -- "Valida tokens<br/>[OIDC]" --> entra
    radar -- "Clasifica notas<br/>[HTTPS, Entra ID]" --> foundry
    pbi -- "Lee vistas<br/>[SQL]" --> radar

    classDef person fill:#08427b,stroke:#052e56,color:#ffffff
    classDef system fill:#1168bd,stroke:#0b4884,color:#ffffff
    classDef container fill:#2f6fb0,stroke:#1f4e7d,color:#ffffff
    classDef component fill:#cfe3f8,stroke:#2f6fb0,color:#0b2540
    classDef ext fill:#666666,stroke:#4d4d4d,color:#ffffff
    classDef proposal fill:#fff4d6,stroke:#b7791f,color:#3d2a00,stroke-dasharray:5 3
```

## Nivel 2: contenedores (C4)

```mermaid
---
title: "Integrity Radar: contenedores"
---
flowchart TB
    analista(["<b>Analista u operador</b><br/>[Persona]"]):::person
    ihub["<b>iHub AI</b><br/>[Sistema externo]"]:::ext

    subgraph radar["Integrity Radar [Sistema]"]
        web["<b>Portal</b><br/>[Angular, nginx]<br/>UI y proxy de /api, límite por IP"]:::container
        api["<b>Radar.Api</b><br/>[ASP.NET Core]<br/>REST, reglas, outbox, ingesta,<br/>mantenimiento, monitoreo, webhooks"]:::container
        kafka[["<b>Kafka</b><br/>[Tópicos]<br/>radar.search.requested.{http,browser,slow,python}<br/>radar.search.completed, radar.search.failed"]]:::container
        worker["<b>Radar.Worker</b><br/>[.NET]<br/>Perfiles Http, Browser y Slow,<br/>ejecuta ISourceScraper"]:::container
        py["<b>Worker Python</b><br/>[Python]<br/>Perfil Python (INTERPOL)"]:::container
        sql[("<b>SQL Server</b><br/>[Esquema radar]<br/>Búsquedas, resultados, hallazgos,<br/>outbox, catálogo")]:::container
        blob[("<b>Blob Storage</b><br/>[Contenedor privado]<br/>Evidencias")]:::container
    end

    fuentes["<b>Fuentes públicas</b><br/>[Sistema externo]"]:::ext
    foundry["<b>Azure AI Foundry</b><br/>[Sistema externo, opcional]"]:::ext

    analista -- "Usa<br/>[HTTPS]" --> web
    web -- "Proxy /api<br/>[HTTP]" --> api
    ihub <-- "REST [HTTPS]<br/>Webhook de cierre [HMAC]" --> api
    api -- "Lee y escribe<br/>[EF Core]" --> sql
    api -- "Publica solicitudes,<br/>consume resultados" --> kafka
    kafka -- "Entrega solicitudes" --> worker
    kafka -- "Entrega solicitudes" --> py
    worker -- "Consulta" --> fuentes
    py -- "Consulta" --> fuentes
    worker -. "Clasifica (opcional)" .-> foundry
    worker -- "Sube evidencias" --> blob
    api -- "Lee evidencias<br/>para descargarlas" --> blob

    style radar fill:none,stroke:#1168bd,stroke-dasharray:6 4
    classDef person fill:#08427b,stroke:#052e56,color:#ffffff
    classDef system fill:#1168bd,stroke:#0b4884,color:#ffffff
    classDef container fill:#2f6fb0,stroke:#1f4e7d,color:#ffffff
    classDef component fill:#cfe3f8,stroke:#2f6fb0,color:#0b2540
    classDef ext fill:#666666,stroke:#4d4d4d,color:#ffffff
    classDef proposal fill:#fff4d6,stroke:#b7791f,color:#3d2a00,stroke-dasharray:5 3
```

Reglas que este diagrama refleja y que las pruebas de arquitectura imponen:

- Solo la API toca la base (`tests/Radar.ArchitectureTests/Architecture/InfrastructureTests.cs:9-51`).
- Los workers no tienen estado propio: todo lo que necesitan viaja en el mensaje.
- `Radar.Contracts` no depende de nada. La dirección de dependencias entre proyectos se comprueba en
  `ProjectDependencyTests.cs:9-34`.

## Fuentes de este documento

ADR [0003](../adr/0003-limite-global-por-fuente.md), [0011](../adr/0011-patrones-de-capacidad.md),
[0012](../adr/0012-reutilizacion-de-resultados.md), [0013](../adr/0013-claves-de-api-por-aplicacion.md) y
[0015](../adr/0015-precision-de-hallazgos.md); [performance.md](../performance.md);
[observability.md](../observability.md); el [README](../../README.md) y el código citado en cada documento.
