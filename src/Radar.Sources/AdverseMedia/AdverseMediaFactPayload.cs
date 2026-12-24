namespace Radar.Sources.AdverseMedia;

/// <summary>A fact the adverse media search reports once, however many articles repeat it (ADR 0015).</summary>
public sealed record AdverseMediaFactPayload
{
    /// <summary>Title of the article that represents the fact (the most severe, most relevant copy).</summary>
    public required string Title { get; init; }

    public DateTimeOffset? PublishedAt { get; init; }

    /// <summary>Address of every article that reports the fact.</summary>
    public required IReadOnlyList<string> Urls { get; init; }

    /// <summary>Every category of the fact, with its highest severity.</summary>
    public required IReadOnlyList<AdverseMediaFactCategoryPayload> Categories { get; init; }

    /// <summary>False when every category is a government/PEP link, which is not a conduct.</summary>
    public required bool IsConduct { get; init; }
}
