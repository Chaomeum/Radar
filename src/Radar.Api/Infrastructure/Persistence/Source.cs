using Radar.Contracts;

namespace Radar.Api.Infrastructure.Persistence;

/// <summary>A source of the catalog. Adding a source is a row here and a scraper class, without migrations.</summary>
public sealed class Source
{
    /// <summary>Country code of the sources that are not tied to a country.</summary>
    public const string International = "INT";

    public Guid Id { get; set; }

    public required string Code { get; set; }

    public required string Name { get; set; }

    public required string Description { get; set; }

    public required string Country { get; set; }

    public required string Category { get; set; }

    public ExecutionProfile ExecutionProfile { get; set; }

    /// <summary>Comma-separated subject types, for example <c>Person,Company</c>.</summary>
    public required string SubjectTypes { get; set; }

    public int CacheTtlHours { get; set; }

    public int TimeoutSeconds { get; set; }

    public int MaxConcurrency { get; set; }

    public int PayloadSchemaVersion { get; set; }

    /// <summary>JSON object with the settings of the scraper.</summary>
    public string Settings { get; set; } = "{}";

    /// <summary>Official public site of the source; null if unknown.</summary>
    public string? WebsiteUrl { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Changes on every update: the basis of the entity tag and of optimistic concurrency.</summary>
    public byte[] RowVersion { get; set; } = [];

    public bool IsInternational => string.Equals(Country, International, StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<SubjectType> SupportedSubjectTypes() =>
        [.. SubjectTypes
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(value => Enum.TryParse<SubjectType>(value, ignoreCase: true, out var type) ? type : (SubjectType?)null)
            .OfType<SubjectType>()
            .Distinct()];

    public bool Supports(SubjectType type) => SupportedSubjectTypes().Contains(type);
}
