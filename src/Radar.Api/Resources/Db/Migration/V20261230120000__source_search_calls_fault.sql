-- Whose fault a failed attempt was (SourceDown, Network, Tls, Blocked, Changed, Ours, Unknown), the step where it failed and the
-- exception type that shows it. Nullable: rows written before this script, or by a worker that does not classify, have none.
-- exception_type holds a type name and an error name only (e.g. SocketException:HostNotFound), never a message.
ALTER TABLE radar.source_search_calls ADD
    fault_kind NVARCHAR(20) NULL,
    phase NVARCHAR(20) NULL,
    exception_type NVARCHAR(100) NULL;
GO
