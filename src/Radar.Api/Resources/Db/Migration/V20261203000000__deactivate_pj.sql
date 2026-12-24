-- PJ (CEJ) no figura en el catálogo de fuentes de Perú definido por el negocio y exige la identidad de un consultante.
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'PJ' AND is_active = 1;
