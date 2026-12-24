-- Fuentes elegidas que no aplican al sujeto (otro tipo de persona u otro pais). El planificador las omite sin crear busqueda,
-- asi que se guarda aqui, al crear el caso, cuantas se habian elegido y cuales no aplicaron (JSON: [{"source","reason"}]).
-- Los casos anteriores quedan en NULL: no se registro entonces.
ALTER TABLE radar.screening_requests ADD selected_count INT NULL;
GO

ALTER TABLE radar.screening_requests ADD not_applicable_json NVARCHAR(MAX) NULL;
GO

ALTER TABLE radar.screening_requests ADD CONSTRAINT ck_screening_requests_not_applicable_json CHECK (not_applicable_json IS NULL OR ISJSON(not_applicable_json) = 1);
GO
