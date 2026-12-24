-- Medios adversos: ediciones en español de más países (antes solo Perú y el inglés de EE. UU.).
UPDATE radar.sources
SET settings = JSON_MODIFY(settings, '$.editions', JSON_QUERY(N'[{"country":"PE","market":"es-PE","language":"es"},{"country":"CL","market":"es-CL","language":"es"},{"country":"CO","market":"es-CO","language":"es"},{"country":"MX","market":"es-MX","language":"es"},{"country":"AR","market":"es-AR","language":"es"},{"country":"ES","market":"es-ES","language":"es"},{"market":"en-US","language":"en"}]')),
    updated_at = SYSDATETIMEOFFSET()
WHERE code = N'AM';
