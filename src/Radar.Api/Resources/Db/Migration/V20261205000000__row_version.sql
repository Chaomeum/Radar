-- API-015: control de concurrencia optimista. Cada fila editable por EY estrena una versión (rowversion) que cambia en
-- cada actualización; la API la expone como ETag y la compara con If-Match para no pisar el cambio de otra persona.

ALTER TABLE radar.tenants ADD row_version ROWVERSION NOT NULL;
ALTER TABLE radar.applications ADD row_version ROWVERSION NOT NULL;
ALTER TABLE radar.sources ADD row_version ROWVERSION NOT NULL;
ALTER TABLE radar.users ADD row_version ROWVERSION NOT NULL;
