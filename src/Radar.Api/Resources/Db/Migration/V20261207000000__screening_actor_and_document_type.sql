-- Datos aditivos de la busqueda: quien la pidio (email del usuario del portal o codigo de la aplicacion), si fue manual o automatica
-- (monitoreo programado) y el tipo de documento declarado del tercero (RUC, DNI, ...). Las existentes quedan Manual y sin autor.
ALTER TABLE radar.screening_requests ADD requested_by NVARCHAR(320) NULL;
GO

ALTER TABLE radar.screening_requests ADD origin NVARCHAR(20) NOT NULL CONSTRAINT df_screening_requests_origin DEFAULT N'Manual';
GO

ALTER TABLE radar.screening_requests ADD CONSTRAINT ck_screening_requests_origin CHECK (origin IN (N'Manual', N'Automatic'));
GO

ALTER TABLE radar.subjects ADD tax_id_type NVARCHAR(20) NULL;
GO
