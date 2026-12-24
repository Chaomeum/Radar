-- Aliases an EY administrator maps to the subject type (Company or Person) so that integrators can send their own
-- vocabulary in request bodies. One global list (not per tenant), empty by default: with no rows Radar accepts only
-- Company and Person. normalized_alias is the lenient key (no diacritics, lower case, letters and digits only).
CREATE TABLE radar.subject_type_aliases (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_subject_type_aliases PRIMARY KEY,
    alias NVARCHAR(100) NOT NULL,
    normalized_alias NVARCHAR(100) NOT NULL,
    subject_type NVARCHAR(20) NOT NULL,
    created_at DATETIMEOFFSET NOT NULL,
    updated_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT uq_subject_type_aliases_normalized UNIQUE (normalized_alias),
    CONSTRAINT ck_subject_type_aliases_type CHECK (subject_type IN ('Company', 'Person'))
);
GO
