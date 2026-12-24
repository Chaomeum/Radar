-- Resultado previo como entrada de la fuente (ADR 0012, punto 4).
-- sources.settings.previousResultMaxDays: edad maxima, en dias, del ultimo resultado completo del sujeto que la API adjunta a la solicitud; 0 o ausente lo apaga.
-- AM y GOBPE clasifican con el mismo clasificador y lo adoptan primero (365 dias). Solo actua con Radar:Reuse:PreviousResult:Mode en Shadow u On.
UPDATE radar.sources
SET settings = JSON_MODIFY(settings, '$.previousResultMaxDays', 365),
    updated_at = SYSDATETIMEOFFSET()
WHERE code IN (N'AM', N'GOBPE');
