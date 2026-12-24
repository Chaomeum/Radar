-- Change history of a source's settings (ADR 0014) and the official website of each source.
-- source_changes keeps one row per key that changes (path such as a.b or items[0]); secrets and identifiers are stored as ********.
-- source_code has no foreign key so the history survives if the source is deleted. The old_value of the first row of a key is its original value:
-- that is the default value DELETE restores.
-- sources.website_url: official public website of the source; NULL if unknown.
CREATE TABLE radar.source_changes (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_source_changes PRIMARY KEY,
    source_code NVARCHAR(20) NOT NULL,
    changed_at DATETIMEOFFSET NOT NULL,
    changed_by NVARCHAR(320) NULL,
    field_key NVARCHAR(200) NOT NULL,
    old_value NVARCHAR(2000) NULL,
    new_value NVARCHAR(2000) NULL,
    correlation_id NVARCHAR(64) NULL
);
GO

CREATE INDEX ix_source_changes_source ON radar.source_changes (source_code, changed_at DESC, id);
GO

ALTER TABLE radar.sources ADD website_url NVARCHAR(500) NULL;
GO

UPDATE radar.sources SET website_url = CASE code
    WHEN N'OFAC' THEN N'https://ofac.treasury.gov/'
    WHEN N'ONU' THEN N'https://main.un.org/securitycouncil/en/content/un-sc-consolidated-list'
    WHEN N'ONUNC' THEN N'https://main.un.org/securitycouncil/'
    WHEN N'SUNAT' THEN N'https://www.sunat.gob.pe/'
    WHEN N'SUNATCOACT' THEN N'https://www.sunat.gob.pe/'
    WHEN N'PJ' THEN N'https://www.pj.gob.pe/'
    WHEN N'SMV' THEN N'https://www.smv.gob.pe/'
    WHEN N'ICIJ' THEN N'https://offshoreleaks.icij.org/'
    WHEN N'INTERPOL' THEN N'https://www.interpol.int/'
    WHEN N'FBI' THEN N'https://www.fbi.gov/wanted'
    WHEN N'DEA' THEN N'https://www.dea.gov/'
    WHEN N'FINRA' THEN N'https://www.finra.org/'
    WHEN N'PCAOB' THEN N'https://pcaobus.org/'
    WHEN N'DIAN' THEN N'https://www.dian.gov.co/'
    WHEN N'GAFI' THEN N'https://www.fatf-gafi.org/'
    WHEN N'IDB' THEN N'https://www.iadb.org/'
    WHEN N'WBDEBARRED' THEN N'https://www.worldbank.org/'
    WHEN N'OEFA' THEN N'https://www.gob.pe/oefa'
    WHEN N'INDECOPI' THEN N'https://www.gob.pe/indecopi'
    WHEN N'INDECOPIMULTA' THEN N'https://www.gob.pe/indecopi'
END
WHERE code IN (N'OFAC', N'ONU', N'ONUNC', N'SUNAT', N'SUNATCOACT', N'PJ', N'SMV', N'ICIJ', N'INTERPOL', N'FBI', N'DEA', N'FINRA', N'PCAOB', N'DIAN', N'GAFI', N'IDB', N'WBDEBARRED', N'OEFA', N'INDECOPI', N'INDECOPIMULTA');
GO
