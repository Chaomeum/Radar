-- INTERPOL es del perfil Python y CD no despliega el worker Python (WP-08, D-1): sus busquedas quedarian en Running hasta expirar.
-- Se reactiva (PATCH /api/v1/admin/sources/INTERPOL con isActive = true) cuando el worker Python este desplegado.
UPDATE radar.sources SET is_active = 0, updated_at = SYSDATETIMEOFFSET() WHERE code = N'INTERPOL' AND is_active = 1;
