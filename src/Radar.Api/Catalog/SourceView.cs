using Radar.Contracts;

namespace Radar.Api.Catalog;

/// <summary>A source of the catalog, as a tenant sees it.</summary>
/// <param name="Code">Code to use in <c>sources[]</c> and in the selection of the tenant.</param>
/// <param name="Name">Name of the source.</param>
/// <param name="Description">What the source checks.</param>
/// <param name="Country">Country of the source (ISO alpha-2), or <c>INT</c> if it is international.</param>
/// <param name="Category">Kind of information: sanctions, tax, judicial or adverse media.</param>
/// <param name="SubjectTypes">Types of subject it applies to.</param>
/// <param name="Requirements">Data of the subject it needs; without them its search is skipped.</param>
/// <param name="ExecutionProfile">How it runs: <c>Http</c>, <c>Browser</c> or <c>Python</c>.</param>
/// <param name="CacheTtlHours">Hours its results are reused before searching again.</param>
/// <param name="TimeoutSeconds">Time limit of one search.</param>
/// <param name="UpdatedAt">When its catalog row last changed.</param>
/// <param name="Selected">Whether the current tenant chose it.</param>
/// <param name="LastRetrievedAt">When the source was last queried live for the current tenant; null if never.</param>
/// <param name="WebsiteUrl">Official public site of the source; null if unknown.</param>
/// <param name="AllowsForeignName">Whether expanded searches can query this national source by name from another country.</param>
/// <param name="TaxIdChecksum">Public document validation rule for the preview, if required.</param>
public sealed record SourceView(
    string Code,
    string Name,
    string Description,
    string Country,
    string Category,
    IReadOnlyList<SubjectType> SubjectTypes,
    IReadOnlyList<SourceRequirement> Requirements,
    string ExecutionProfile,
    int CacheTtlHours,
    int TimeoutSeconds,
    DateTimeOffset UpdatedAt,
    bool Selected,
    DateTimeOffset? LastRetrievedAt = null,
    string? WebsiteUrl = null,
    bool AllowsForeignName = false,
    string? TaxIdChecksum = null);
