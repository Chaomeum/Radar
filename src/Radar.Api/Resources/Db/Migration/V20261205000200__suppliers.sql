-- Cartera de proveedores por cliente (tenant): cada cliente mantiene sus proveedores y los escanea con el circuito de screenings.
-- supplier_key = SHA-256 de pais|documento (o pais|tipo|nombre normalizado cuando no hay documento): identidad unica por cliente.
-- last_* resume el ultimo screening del proveedor; los actualiza el cierre del screening (ScreeningCompletion).

CREATE TABLE radar.suppliers (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_suppliers PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    name NVARCHAR(300) NOT NULL,
    normalized_name NVARCHAR(300) NOT NULL,
    supplier_type NVARCHAR(20) NOT NULL,
    country NVARCHAR(2) NOT NULL,
    tax_id NVARCHAR(30) NULL,
    supplier_key CHAR(64) NOT NULL,
    status NVARCHAR(20) NOT NULL,
    last_screening_id UNIQUEIDENTIFIER NULL,
    last_screening_status NVARCHAR(20) NULL,
    last_risk_level NVARCHAR(10) NULL,
    last_screened_at DATETIMEOFFSET NULL,
    created_at DATETIMEOFFSET NOT NULL,
    updated_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT fk_suppliers_tenant FOREIGN KEY (tenant_id) REFERENCES radar.tenants (id),
    CONSTRAINT fk_suppliers_last_screening FOREIGN KEY (last_screening_id) REFERENCES radar.screening_requests (id),
    CONSTRAINT uq_suppliers_key UNIQUE (tenant_id, supplier_key),
    CONSTRAINT ck_suppliers_type CHECK (supplier_type IN (N'Company', N'Person')),
    CONSTRAINT ck_suppliers_status CHECK (status IN (N'Active', N'Archived'))
);
GO

CREATE INDEX ix_suppliers_tenant_name ON radar.suppliers (tenant_id, normalized_name);
GO

CREATE INDEX ix_suppliers_last_screening ON radar.suppliers (last_screening_id) WHERE last_screening_id IS NOT NULL;
GO

CREATE TABLE radar.supplier_imports (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_supplier_imports PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    requested_by NVARCHAR(320) NOT NULL,
    file_name NVARCHAR(260) NOT NULL,
    total_rows INT NOT NULL,
    created_count INT NOT NULL,
    updated_count INT NOT NULL,
    skipped_count INT NOT NULL,
    error_count INT NOT NULL,
    created_at DATETIMEOFFSET NOT NULL,
    CONSTRAINT fk_supplier_imports_tenant FOREIGN KEY (tenant_id) REFERENCES radar.tenants (id)
);
GO

CREATE INDEX ix_supplier_imports_tenant_created ON radar.supplier_imports (tenant_id, created_at DESC);
GO

CREATE TABLE radar.supplier_import_errors (
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT pk_supplier_import_errors PRIMARY KEY,
    tenant_id UNIQUEIDENTIFIER NOT NULL,
    supplier_import_id UNIQUEIDENTIFIER NOT NULL,
    row_number INT NOT NULL,
    field NVARCHAR(20) NULL,
    code NVARCHAR(50) NOT NULL,
    message NVARCHAR(500) NOT NULL,
    CONSTRAINT fk_supplier_import_errors_tenant FOREIGN KEY (tenant_id) REFERENCES radar.tenants (id),
    CONSTRAINT fk_supplier_import_errors_import FOREIGN KEY (supplier_import_id) REFERENCES radar.supplier_imports (id)
);
GO

CREATE INDEX ix_supplier_import_errors_import ON radar.supplier_import_errors (supplier_import_id, row_number);
GO
