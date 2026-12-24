# Worker Python de Radar

Atiende las fuentes con anti-bot que en C# no se resuelven bien (perfil `Python`). Convive con el worker de C#:
habla con la API **solo por Kafka**, con los mismos mensajes JSON (`src/Radar.Contracts`), y **no toca la base de datos**.

- Consume `radar.search.requested.python` (grupo `radar-worker-python`).
- Publica en `radar.search.completed` / `radar.search.failed` con la clave `searchId`.
- Guarda las evidencias en Blob (`radar-evidences`, Azurite en local) con la misma ruta que el worker de C#.
- El puntaje de nombres replica el de C# (`matching.py`), así que un mismo nombre da el mismo resultado.

## Fuentes

| Código | Estado |
|---|---|
| `INTERPOL` | Notificaciones rojas, con `curl_cffi` imitando a Chrome. Funciona de punta a punta, pero la fuente está **inactiva** en el catálogo hasta desplegar este worker (WP-08, D-1); ver "Reactivar" en el README raíz. |

`PJ` (CEJ) ya no tiene clase aquí: era un stub que siempre fallaba y su fuente está desactivada. El CEJ exige captcha y la
identidad de un consultante; cuando se decida cómo resolverlo se agrega como cualquier otra fuente. Mientras tanto, una
búsqueda de `PJ` que llegue a este worker responde `UnsupportedSource`.

## Correr en local

```powershell
cd workers\python
pip install -e .[dev]
python -m radar_worker
python -m pytest
```

Para reproducir CI: `pip install --require-hashes -r requirements-dev.txt && pip install --no-deps -e .`.

Variables: `KAFKA_BOOTSTRAP_SERVERS` (`localhost:9094`), `RADAR_EVIDENCES_SERVICE_URI` (usa `DefaultAzureCredential`) o
`RADAR_EVIDENCES_CONNECTION_STRING`, `RADAR_PYTHON_CONSUMERS`, `RADAR_PYTHON_MAX_ATTEMPTS` y
`RADAR_PYTHON_MAX_DELIVERY_ATTEMPTS` (5). **El almacenamiento es obligatorio:** sin `SERVICE_URI` ni `CONNECTION_STRING` el
worker no arranca, salvo con `RADAR_PYTHON_ALLOW_DEV_STORAGE=true`, que usa Azurite (`scripts\radar.ps1` ya lo define).

Observabilidad: `RADAR_PYTHON_HEALTH_PORT` (0 = apagado) y `RADAR_PYTHON_HEALTH_HOST` (`127.0.0.1`) abren
`/health/live`, `/health/ready` y `/metrics` (lag del consumidor, espera en cola, contadores). El `traceparent` de la
solicitud se continúa en el resultado. Ver [`docs/observability.md`](../../docs/observability.md).

Un mensaje ilegible, o uno que falla en `RADAR_PYTHON_MAX_DELIVERY_ATTEMPTS` entregas seguidas, se copia a
`radar.search.requested.python.dlt` (con el motivo en el header `dead-letter-reason`) y se confirma su offset.

## Dependencias bloqueadas

`requirements.txt` (ejecución, la usa el Dockerfile) y `requirements-dev.txt` (ejecución + `dev`, la usa CI) fijan cada
paquete con hashes y se instalan con `--require-hashes`. No se editan a mano. Regenerarlos tras cambiar `pyproject.toml`
(o para subir versiones), con [uv](https://docs.astral.sh/uv/) y desde `workers/python`:

```powershell
uv pip compile pyproject.toml --python-version 3.12 --python-platform linux --generate-hashes -o requirements.txt
uv pip compile pyproject.toml --extra dev --python-version 3.12 --python-platform linux --generate-hashes -o requirements-dev.txt
```

Dependabot (`pip`) propone las subidas de `pyproject.toml`; regenera los locks en esa misma PR. El extra `captcha`
(`ddddocr`) no está en la imagen ni en los locks.

## Imagen

`docker build -t radar-worker-python workers/python`. Base `python:3.12-slim-trixie` con `apt-get upgrade`; CI y `cd` la
escanean con Trivy (HIGH/CRITICAL con corrección, bloqueante). `cd` la publica como `.../python:X.Y.Z-rc.N`, pero **no se
despliega** a QA mientras INTERPOL siga desactivada. Antes de activarla hay que medirla (PERF-017) y añadir su despliegue.

## Agregar una fuente

1. Una clase `Scraper` en `radar_worker/sources/` y su alta en `registry.py`.
2. Una fila en `radar.sources` con `execution_profile = 'Python'` (migración `V{yyyyMMddHHmmss}__*.sql`).
3. Asignarla a los clientes en `radar.tenant_sources`.
