using System.Text.Json;
using System.Text.Json.Serialization;
using Radar.Contracts;

namespace Radar.Api.Admin;

/// <summary>A source of the catalog with its internal settings.</summary>
/// <param name="Id">Source id.</param>
/// <param name="Code">Code.</param>
/// <param name="Name">Name.</param>
/// <param name="Description">Description for the catalog.</param>
/// <param name="Country">Country (ISO 3166-1) or INT if international.</param>
/// <param name="Category">Category (Sanctions, Tax, Judicial, AdverseMedia…).</param>
/// <param name="ExecutionProfile">Worker that runs it: Http, Browser or Python.</param>
/// <param name="SubjectTypes">Subject types it supports.</param>
/// <param name="CacheTtlHours">Hours a result is reused.</param>
/// <param name="TimeoutSeconds">Seconds a search may take.</param>
/// <param name="MaxConcurrency">Simultaneous searches per worker.</param>
/// <param name="PayloadSchemaVersion">Payload schema version.</param>
/// <param name="Settings">Source-specific settings.</param>
/// <param name="IsActive">Whether it is active.</param>
/// <param name="SelectedBy">How many tenants chose it.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="UpdatedAt">When it last changed.</param>
/// <param name="Version">Version of the record: the same value as the <c>ETag</c> header; send it back in <c>If-Match</c> to avoid overwriting another change.</param>
public sealed record SourceAdminView(
    Guid Id,
    string Code,
    string Name,
    string Description,
    string Country,
    string Category,
    ExecutionProfile ExecutionProfile,
    IReadOnlyList<SubjectType> SubjectTypes,
    int CacheTtlHours,
    int TimeoutSeconds,
    int MaxConcurrency,
    int PayloadSchemaVersion,
    JsonElement Settings,
    bool IsActive,
    int SelectedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string Version);
