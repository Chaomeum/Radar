-- Maestro de aplicaciones que se pueden conectar a Radar (catalogo). Cambio solo aditivo.
-- application_catalog solo ofrece opciones al crear un proyecto; el proyecto sigue siendo una fila de radar.applications.
CREATE TABLE radar.application_catalog (
    code NVARCHAR(50) NOT NULL CONSTRAINT pk_application_catalog PRIMARY KEY,
    name NVARCHAR(200) NOT NULL,
    description NVARCHAR(500) NULL,
    is_active BIT NOT NULL CONSTRAINT df_application_catalog_active DEFAULT 1
);
GO

INSERT INTO radar.application_catalog (code, name, description) VALUES
    (N'ihub-ai', N'iHub AI', N'Asistente de IA de la firma'),
    (N'integrity-plus', N'Integrity+', N'Plataforma de integridad y cumplimiento'),
    (N'radar-internal', N'Radar interno', N'Uso interno de Radar');
GO
