-- Vinculo usuario del portal <-> cliente (tenant). Un usuario con rol Client solo ve los clientes enlazados aqui; Admin y Operator (personal de EY) no lo necesitan. Ver docs/adr/0007.
CREATE TABLE radar.portal_user_tenants (
    user_id UNIQUEIDENTIFIER NOT NULL,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    linked_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT pk_portal_user_tenants PRIMARY KEY (user_id, tenant_id),
    CONSTRAINT fk_portal_user_tenants_user FOREIGN KEY (user_id) REFERENCES radar.users (id),
    CONSTRAINT fk_portal_user_tenants_tenant FOREIGN KEY (tenant_id) REFERENCES radar.tenants (id)
);
GO

CREATE INDEX ix_portal_user_tenants_tenant ON radar.portal_user_tenants (tenant_id);
GO

-- Se amplia (no se estrecha) el CHECK de users.role para aceptar Client.
ALTER TABLE radar.users DROP CONSTRAINT ck_users_role;
GO

ALTER TABLE radar.users ADD CONSTRAINT ck_users_role CHECK (role IN (N'Admin', N'Operator', N'Client'));
GO
