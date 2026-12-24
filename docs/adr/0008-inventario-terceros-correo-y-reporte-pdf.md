# ADR 0008: inventario de terceros, correo con adjunto y reporte PDF

## Contexto

La retroalimentación del lote B pidió: (B1) evolucionar «Proveedores» en un inventario de terceros con filtros, historial y
exportación a Excel; (B2) que el correo de monitoreo lleve un resumen ejecutivo y un adjunto con solo los cambios, con
trazabilidad de cada envío; (B3) un reporte PDF por búsqueda terminada. Los tableros de Power BI quedan fuera de alcance.

## Decisiones

1. **Biblioteca de PDF: PDFsharp-MigraDoc 6.2.x (MIT).** QuestPDF se descartó porque su licencia Community solo es gratuita
   bajo un tope de ingresos anuales y exige licencia comercial por encima; para EY es un riesgo legal innecesario. PDFsharp y
   MigraDoc son MIT, sin tope. Se incrusta la fuente Liberation Sans (SIL OFL) para que el reporte se vea igual en cualquier
   servidor, sin depender de fuentes del sistema. Aspecto sobrio, acento amarillo EY, marca de generación y pie de
   confidencialidad. Endpoint `GET /screenings/{id}/report.pdf` (aditivo; aislado por cliente; 404 si no existe, 409
   `SCREENING_NOT_COMPLETED` si no terminó).
2. **Inventario de terceros (B1).** Campos aditivos en `radar.suppliers`: `trade_name`, `document_type`, `third_party_type`,
   `sector`, `last_match_count`. La razón social es el `name` existente y el estado de la relación es activo/archivado. Son
   metadatos de inventario: **no** participan en la búsqueda, que sigue usando nombre, tipo, país y documento. Catálogos
   cerrados en el código (tipo de tercero: Supplier, Customer, Partner, Other; 16 sectores) con etiquetas en español.
3. **Vínculo tercero ↔ búsqueda.** Ya existía: cada búsqueda del tercero lleva `externalReference = supplier:{id}`. El historial
   (`GET /suppliers/{id}/screenings`) filtra por esa referencia, siempre dentro del cliente.
4. **Coincidencias y riesgo** salen de la última búsqueda terminada (`last_match_count` se guarda junto con el resumen y se
   reinicia al editar o reescanear). La frecuencia de revisión se deriva de la configuración de monitoreo del cliente
   («Diaria», «Semanal», «Quincenal», «Mensual» o «Sin monitoreo periódico»).
5. **Exportación a Excel** con los mismos filtros que la lista, encabezados en español y tope configurable
   `Radar:Suppliers:MaxExportRows` (50 000 por defecto) para no agotar memoria.
6. **Excel de carga retrocompatible.** Las columnas nuevas son opcionales y aceptan alias en español; el archivo de cuatro
   columnas sigue funcionando. Una celda vacía conserva el valor anterior.
7. **Correo con adjunto (B2).** El adjunto es `.xlsx` (no csv) para conservar tildes, tipos y anchos de columna sin problemas de
   codificación o separador; contiene solo los cambios detectados. Se respeta el tope de tamaño y de filas; si se supera, el
   correo sale sin adjunto y lo dice. SendGrid recibe el adjunto en base64; el emisor de desarrollo lo incrusta en el `.eml`.
8. **Trazabilidad de envíos.** Tabla `radar.email_deliveries` (fecha UTC, destinatarios, canal, estado, asunto, corrida y
   nombre del adjunto) y `GET /notifications/deliveries` paginado con filtro por fecha; el portal lo muestra en
   «Trazabilidad de envíos».
9. **Redacción.** «Persona jurídica» y «Persona natural» en el portal, el Excel y los reportes; la carga sigue aceptando
   «Empresa», «Persona», `Company` y `Person`.
10. **Ruta del portal.** `/terceros` reemplaza a `/proveedores` (que redirige). La API conserva `/suppliers` (v1 aditiva).

## Insumos para Power BI (fuera de alcance, para el futuro)

`GET /suppliers` (con filtros) y `GET /suppliers/export.xlsx` para el inventario; `GET /monitoring/runs/{id}/changes` para los
cambios por corrida; `GET /notifications/deliveries` para la trazabilidad; `GET /dashboard` para los totales por riesgo.

## Consecuencias

Todos los cambios de API y base de datos son aditivos. El reporte PDF se genera al pedirlo (sin almacenarlo), por lo que
refleja siempre los datos vigentes de la búsqueda. Queda diferido: exportar el historial en lote y adjuntar el PDF al correo.
