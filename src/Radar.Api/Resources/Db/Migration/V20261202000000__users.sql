CREATE TABLE radar.users (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_users PRIMARY KEY,
    email NVARCHAR(320) NOT NULL,
    display_name NVARCHAR(200) NOT NULL,
    entra_object_id NVARCHAR(100) NULL,
    role NVARCHAR(20) NOT NULL,
    is_active BIT NOT NULL CONSTRAINT df_users_is_active DEFAULT 1,
    created_at DATETIMEOFFSET NOT NULL,
    updated_at DATETIMEOFFSET NOT NULL,
    last_login_at DATETIMEOFFSET NULL,
    CONSTRAINT uq_users_email UNIQUE (email),
    CONSTRAINT ck_users_role CHECK (role IN ('Admin', 'Operator'))
);
GO

CREATE UNIQUE INDEX ux_users_entra_object_id ON radar.users (entra_object_id) WHERE entra_object_id IS NOT NULL;
GO
