-- NULL preserves historical screenings whose selection mode was not recorded.
ALTER TABLE radar.screening_requests ADD search_scope NVARCHAR(16) NULL;
GO
ALTER TABLE radar.screening_requests ADD CONSTRAINT ck_screening_requests_search_scope
    CHECK (search_scope IN ('Recommended', 'Exhaustive', 'Custom'));
GO
