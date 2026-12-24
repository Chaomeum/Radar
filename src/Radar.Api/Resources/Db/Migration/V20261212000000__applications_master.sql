-- El maestro de aplicaciones es radar.applications: se le agrega la descripcion y se copian las aplicaciones del catalogo que aun no existen. Cambio solo aditivo.
-- radar.application_catalog se conserva sin cambios pero el portal ya no la usa.
ALTER TABLE radar.applications ADD description NVARCHAR(500) NULL;
GO

UPDATE radar.applications SET description = c.description
FROM radar.applications a
JOIN radar.application_catalog c ON c.code = a.code
WHERE a.description IS NULL;
GO

INSERT INTO radar.applications (id, code, name, description, is_active, created_at, updated_at)
SELECT NEWID(), c.code, c.name, c.description, c.is_active, SYSDATETIMEOFFSET(), SYSDATETIMEOFFSET()
FROM radar.application_catalog c
WHERE NOT EXISTS (SELECT 1 FROM radar.applications a WHERE a.code = c.code);
GO
