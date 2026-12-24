-- Inventario de terceros (B1): datos adicionales de cada proveedor. name sigue siendo la razon social.
-- last_match_count es el total de coincidencias de la ultima busqueda terminada; lo escribe el cierre de la busqueda.
ALTER TABLE radar.suppliers ADD trade_name NVARCHAR(300) NULL;
GO

ALTER TABLE radar.suppliers ADD document_type NVARCHAR(20) NULL;
GO

ALTER TABLE radar.suppliers ADD third_party_type NVARCHAR(20) NULL;
GO

ALTER TABLE radar.suppliers ADD sector NVARCHAR(40) NULL;
GO

ALTER TABLE radar.suppliers ADD last_match_count INT NULL;
GO
