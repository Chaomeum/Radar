-- Identidad visual del portal.
-- applications.color: clave de la paleta curada (navy, burgundy, forest, plum, teal, umber) validada por la API; NULL = el portal la deriva.
-- tenant_logos: un logo por cliente (tenant), sea cual sea la aplicacion. PNG, JPEG o WebP de hasta 256 KB, validados por la API.
-- content_hash es el SHA-256 en hexadecimal del contenido: la version que ve el portal y el ETag de la imagen.
ALTER TABLE radar.applications ADD color NVARCHAR(20) NULL;
GO

CREATE TABLE radar.tenant_logos (
    tenant_code NVARCHAR(50) NOT NULL CONSTRAINT pk_tenant_logos PRIMARY KEY,
    content VARBINARY(MAX) NOT NULL,
    content_type NVARCHAR(50) NOT NULL,
    content_hash NVARCHAR(64) NOT NULL,
    updated_at DATETIMEOFFSET NOT NULL,
    updated_by NVARCHAR(320) NULL,
    CONSTRAINT fk_tenant_logos_tenant FOREIGN KEY (tenant_code) REFERENCES radar.tenants (code)
);
GO
