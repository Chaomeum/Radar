-- Claves de API por aplicacion (ADR 0013). Cambio solo aditivo; aun no se usan para autenticar.
-- key_id es la parte publica de la clave (rdr_{key_id}_{secreto}); key_hash es el SHA-256 en hexadecimal de la clave completa.
-- La clave nunca se guarda. roles es la lista separada por comas de los roles que concede.
CREATE TABLE radar.application_api_keys (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_application_api_keys PRIMARY KEY,
    application_id UNIQUEIDENTIFIER NOT NULL,
    key_id NVARCHAR(16) NOT NULL,
    key_hash CHAR(64) NOT NULL,
    roles NVARCHAR(200) NOT NULL,
    created_at DATETIMEOFFSET NOT NULL,
    created_by NVARCHAR(320) NOT NULL,
    expires_at DATETIMEOFFSET NOT NULL,
    revoked_at DATETIMEOFFSET NULL,
    revoked_by NVARCHAR(320) NULL,
    last_used_at DATETIMEOFFSET NULL,
    CONSTRAINT fk_application_api_keys_application FOREIGN KEY (application_id) REFERENCES radar.applications (id),
    CONSTRAINT uq_application_api_keys_key_id UNIQUE (key_id)
);
GO

CREATE INDEX ix_application_api_keys_application ON radar.application_api_keys (application_id, created_at DESC);
GO
