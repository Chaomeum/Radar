namespace Radar.Contracts;

/// <summary>Asks a worker to run one search: one subject against one source (topic <c>radar.search.requested.{profile}</c>).</summary>
public sealed record SearchRequestedMessage
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public required Guid MessageId { get; init; }
    public required Guid SearchId { get; init; }

    /// <summary>Id the worker gives to the result, so a redelivered message never creates two results.</summary>
    public required Guid ResultId { get; init; }

    public required Guid ScreeningRequestId { get; init; }

    /// <summary>Code of the tenant (the client that owns the screening), used to file the evidences (<c>{tenant}/{yyyy}/{MM}/...</c>).</summary>
    public required string TenantCode { get; init; }

    /// <summary>When the screening was requested; its UTC date is the screening date the classifier counts the 5 years to.</summary>
    public required DateTimeOffset RequestedAt { get; init; }
    public required SourceDescriptor Source { get; init; }
    public required SubjectDescriptor Subject { get; init; }

    /// <summary>
    /// When the search stops being worth running. A worker that reads the message after this instant does not run it and
    /// answers <c>Expired</c>. Absent in messages of an API that does not set it: then the worker runs it.
    /// </summary>
    public DateTimeOffset? ExpiresAt { get; init; }

    /// <summary>Risk taxonomy, only for the sources that classify (adverse media).</summary>
    public IReadOnlyList<RiskCategoryDescriptor>? RiskTaxonomy { get; init; }

    /// <summary>
    /// The last complete result of the subject in this source, within <c>previousResultMaxDays</c> of the catalog (ADR 0012,
    /// point 4). Optional: absent when the reuse is off, there is none, it is too large or the refresh was asked by a person
    /// or an application. Sources that do not use it ignore it.
    /// </summary>
    public PreviousResultDescriptor? Previous { get; init; }
}
