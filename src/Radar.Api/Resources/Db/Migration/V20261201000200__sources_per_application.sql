-- Las fuentes de un cliente ya no son solo del cliente: cada proyecto (aplicación) que actúa por él tiene las suyas.
-- Por ejemplo, Aenza puede usar OFAC y SUNAT desde iHub AI y otras fuentes desde Integrity+.
ALTER TABLE radar.tenant_sources ADD application_id UNIQUEIDENTIFIER NULL;
GO

-- La clave anterior (tenant, fuente) no admite la misma fuente en dos proyectos, así que se quita antes de copiar.
ALTER TABLE radar.tenant_sources DROP CONSTRAINT pk_tenant_sources;
GO

-- La selección que ya existía pasa a cada proyecto que actúa por el cliente; la de un cliente sin proyectos no se usaba.
INSERT INTO radar.tenant_sources (tenant_id, source_id, selected_at, application_id)
SELECT selection.tenant_id, selection.source_id, selection.selected_at, link.application_id
FROM radar.tenant_sources AS selection
INNER JOIN radar.application_tenants AS link ON link.tenant_id = selection.tenant_id
WHERE selection.application_id IS NULL;
GO

DELETE FROM radar.tenant_sources WHERE application_id IS NULL;
GO

ALTER TABLE radar.tenant_sources ALTER COLUMN application_id UNIQUEIDENTIFIER NOT NULL;
GO

ALTER TABLE radar.tenant_sources DROP CONSTRAINT fk_tenant_sources_tenant;
GO

ALTER TABLE radar.tenant_sources ADD CONSTRAINT pk_tenant_sources PRIMARY KEY (application_id, tenant_id, source_id);
-- Quitar al cliente del proyecto borra sus fuentes en ese proyecto.
ALTER TABLE radar.tenant_sources ADD CONSTRAINT fk_tenant_sources_link
    FOREIGN KEY (application_id, tenant_id) REFERENCES radar.application_tenants (application_id, tenant_id) ON DELETE CASCADE;
GO

CREATE INDEX ix_tenant_sources_source ON radar.tenant_sources (source_id);
GO
