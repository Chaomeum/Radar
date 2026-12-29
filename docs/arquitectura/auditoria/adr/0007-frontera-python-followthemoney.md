# ADR propuesto 0007: frontera Python / FollowTheMoney

- **Estado:** Propuesto
- **Origen:** auditoría de arquitectura, hallazgos HAL-017 y HAL-010; decisión abierta D-11
- **Requiere:** conocimiento del equipo en Python (P-01) y especificación de malla societaria (P-06)

## Contexto

El worker Python ejecuta una sola fuente (INTERPOL), desactivada; su imagen se publica pero no se despliega. Su justificación
técnica es `curl_cffi` (suplantación de huella TLS), afectada por el ADR propuesto 0002. Duplica normalización y similitud de
nombres. Por otro lado, la malla societaria usará el modelo FollowTheMoney, cuyas bibliotecas de referencia
(`followthemoney`, `nomenklatura`) están en Python.

## Decisión

1. **Ahora:** retirar el perfil `Python` del despliegue y del pipeline; portar INTERPOL a .NET solo si su método de acceso se
   aprueba (ADR propuesto 0002). Conservar los contratos Kafka y su JSON Schema.
2. **Malla societaria, fase 1:** .NET con FtM como **formato** de entidades y relaciones.
3. **Condición para reintroducir Python** como servicio de **ingesta y resolución de entidades** (frontera Kafka, sin acceso a
   SQL del núcleo): (a) la especificación exige resolución de entidades entre varias fuentes con juicios humanos o *xref* a
   escala y (b) el equipo cuenta con capacidad Python sostenida.

## Alternativas consideradas

- **Mantener el worker Python como está:** coste de dos toolchains sin valor en producción.
- **Reimplementar `nomenklatura` en .NET desde ya:** L–XL sin especificación que lo justifique.

## Consecuencias

- Menos superficie (un pipeline y una imagen menos) a corto plazo.
- La puerta a Python queda abierta con criterios explícitos, en la misma frontera de servicio que ya existe.
