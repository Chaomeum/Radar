-- Medios adversos (AM): por defecto busca el ultimo ano en ventanas de fecha, en lugar de 10 anos sin fechas.
-- sources.settings.lookbackDays: 3650 -> 365. Solo si sigue en el valor sembrado; un valor cambiado por un administrador se respeta.
-- sources.settings.googleWindowDays: 92. Google Noticias se consulta una vez por ventana (after:/before:), unas 4 por ano;
-- 0 vuelve a una sola consulta sin fechas. Se revierte sin desplegar con PATCH /admin/sources/AM.
UPDATE radar.sources
SET settings = JSON_MODIFY(settings, '$.lookbackDays', 365),
    updated_at = SYSDATETIMEOFFSET()
WHERE code = N'AM' AND JSON_VALUE(settings, '$.lookbackDays') = '3650';

UPDATE radar.sources
SET settings = JSON_MODIFY(settings, '$.googleWindowDays', 92),
    updated_at = SYSDATETIMEOFFSET()
WHERE code = N'AM' AND JSON_VALUE(settings, '$.googleWindowDays') IS NULL;
