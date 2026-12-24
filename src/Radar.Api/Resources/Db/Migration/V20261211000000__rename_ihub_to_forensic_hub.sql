-- Renombra iHub AI a Forensic Hub (el codigo ihub-ai no cambia: es el identificador estable que usan los consumidores).
UPDATE radar.applications SET name = N'Forensic Hub', updated_at = SYSDATETIMEOFFSET() WHERE code = N'ihub-ai' AND name = N'iHub AI';
UPDATE radar.application_catalog SET name = N'Forensic Hub' WHERE code = N'ihub-ai' AND name = N'iHub AI';
