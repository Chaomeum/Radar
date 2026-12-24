-- Call log of the external services (ADR-less diagnostics): one row per attempt a worker made against a source.
-- Only the host is stored, never the full URL, and detail is a redacted text of at most 300 characters.
-- No foreign keys: rows are purged by age (Radar:Maintenance:SourceCallRetentionDays), independently of the search.
-- (source_search_id, attempt) is unique so that a redelivered message cannot duplicate the log.
CREATE TABLE radar.source_search_calls (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_source_search_calls PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    screening_request_id UNIQUEIDENTIFIER NOT NULL,
    source_search_id UNIQUEIDENTIFIER NOT NULL,
    source_code NVARCHAR(20) NOT NULL,
    attempt INT NOT NULL,
    outcome NVARCHAR(20) NOT NULL,
    error_code NVARCHAR(50) NULL,
    retryable BIT NOT NULL,
    host NVARCHAR(255) NULL,
    http_status INT NULL,
    duration_ms INT NOT NULL,
    retry_after_seconds INT NULL,
    backoff_ms INT NULL,
    detail NVARCHAR(300) NULL,
    created_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT uq_source_search_calls_attempt UNIQUE (source_search_id, attempt)
);
GO

CREATE INDEX ix_source_search_calls_screening ON radar.source_search_calls (screening_request_id, source_code, attempt);
GO

CREATE INDEX ix_source_search_calls_created ON radar.source_search_calls (created_at);
GO