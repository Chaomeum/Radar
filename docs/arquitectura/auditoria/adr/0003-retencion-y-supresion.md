# ADR propuesto 0003: retención y supresión de datos personales

- **Estado:** Propuesto
- **Origen:** auditoría de arquitectura, hallazgos HAL-003 y HAL-016; decisión abierta D-9 (`docs/audit/backlog.md:38`)
- **Requiere:** plazos de Legal (pregunta P-09)

## Contexto

Radar guarda datos personales y antecedentes (sujetos, búsquedas, resultados, hallazgos, evidencias). `MaintenanceService`
solo purga llamadas a fuentes (30 días), outbox (7 días) e idempotencia (24 h). No hay plazo para el resto ni supresión por
titular. La Ley 29733 y el DS 016-2024-JUS exigen finalidad, proporcionalidad y atención del derecho de supresión; a la vez,
como firma auditora, EY necesita conservar evidencia el tiempo que exijan sus normas profesionales.

## Decisión

1. Tabla de retención por clase de dato (definida por Legal), configurada en opciones y no en código:
   datos del cliente (búsquedas, casos, carteras) · resultados y evidencias de fuentes · bitácora de consultas · logs.
2. `MaintenanceService` purga por plazo en lotes, incluido Blob (y blobs huérfanos, HAL-016).
3. Operación administrativa de **supresión por titular** (por `subject_key` y cliente) que borra o anonimiza los datos del
   cliente y deja constancia en la bitácora; respeta una marca de **conservación legal** por caso.
4. Política de ciclo de vida de Blob alineada con la tabla.

## Alternativas consideradas

- **Conservar todo indefinidamente:** incumple proporcionalidad.
- **Borrado manual a demanda:** no escala ni deja constancia.

## Consecuencias

- Migraciones aditivas (marcas de conservación, fechas de caducidad) y nuevo job.
- Los informes antiguos dejan de poder regenerarse tras el plazo: debe quedar explícito en el contrato con el cliente.
