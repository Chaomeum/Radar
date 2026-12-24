-- SEC-014: los datos de demostración (clientes demo-a y demo-b, aplicación radar-dev-local) solo existen en Development;
-- los siembra el arranque de la API (DevelopmentSeed), no una migración. Aquí se retiran de los entornos ya desplegados.
-- Solo se tocan las filas exactas de desarrollo (id y código fijos). Una fila con búsquedas o entregas de webhook asociadas
-- es un dato real: no se borra, se desactiva y se le quitan los vínculos.

DECLARE @devApplication UNIQUEIDENTIFIER = 'a0000000-0000-4000-8000-000000000001';

UPDATE radar.applications SET is_active = 0, updated_at = SYSDATETIMEOFFSET()
WHERE id = @devApplication AND code = N'radar-dev-local' AND is_active = 1
  AND (EXISTS (SELECT 1 FROM radar.screening_requests WHERE application_id = @devApplication)
    OR EXISTS (SELECT 1 FROM radar.webhook_deliveries WHERE application_id = @devApplication));

DELETE FROM radar.application_tenants
WHERE application_id = @devApplication
  AND EXISTS (SELECT 1 FROM radar.applications WHERE id = @devApplication AND code = N'radar-dev-local');

DELETE FROM radar.applications
WHERE id = @devApplication AND code = N'radar-dev-local'
  AND NOT EXISTS (SELECT 1 FROM radar.screening_requests WHERE application_id = @devApplication)
  AND NOT EXISTS (SELECT 1 FROM radar.webhook_deliveries WHERE application_id = @devApplication);

-- Un cliente demo que otra aplicación ya usa, o que tiene sujetos o búsquedas, se desactiva en lugar de borrarse.
UPDATE radar.tenants SET is_active = 0, updated_at = SYSDATETIMEOFFSET()
WHERE is_active = 1
  AND ((id = '7e000000-0000-4000-8000-000000000001' AND code = N'demo-a')
    OR (id = '7e000000-0000-4000-8000-000000000002' AND code = N'demo-b'))
  AND (EXISTS (SELECT 1 FROM radar.application_tenants WHERE tenant_id = radar.tenants.id)
    OR EXISTS (SELECT 1 FROM radar.subjects WHERE tenant_id = radar.tenants.id)
    OR EXISTS (SELECT 1 FROM radar.screening_requests WHERE tenant_id = radar.tenants.id));

DELETE FROM radar.tenants
WHERE ((id = '7e000000-0000-4000-8000-000000000001' AND code = N'demo-a')
    OR (id = '7e000000-0000-4000-8000-000000000002' AND code = N'demo-b'))
  AND NOT EXISTS (SELECT 1 FROM radar.application_tenants WHERE tenant_id = radar.tenants.id)
  AND NOT EXISTS (SELECT 1 FROM radar.subjects WHERE tenant_id = radar.tenants.id)
  AND NOT EXISTS (SELECT 1 FROM radar.screening_requests WHERE tenant_id = radar.tenants.id);
