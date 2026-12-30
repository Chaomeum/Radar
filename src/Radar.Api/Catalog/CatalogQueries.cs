using Microsoft.EntityFrameworkCore;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Screening;
using Radar.Contracts;

namespace Radar.Api.Catalog;

/// <summary>Reads the catalog of sources and the risk taxonomy.</summary>
public sealed class CatalogQueries(RadarDbContext db)
{
    /// <summary>Lists the active sources, marking the ones chosen by the tenant for the application.</summary>
    /// <param name="applicationId">The application that searches for the tenant.</param>
    /// <param name="tenantId">The tenant whose selection is marked.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The active sources, ordered by code.</returns>
    public async Task<IReadOnlyList<SourceView>> ListSourcesAsync(Guid applicationId, Guid tenantId, CancellationToken cancellationToken)
    {
        var sources = await db.Sources.AsNoTracking()
            .Where(source => source.IsActive)
            .ToListAsync(cancellationToken);
        var selected = await db.TenantSources.AsNoTracking()
            .Where(choice => choice.TenantId == tenantId && choice.ApplicationId == applicationId)
            .Select(choice => choice.SourceId)
            .ToListAsync(cancellationToken);
        var retrieved = (await db.SourceResults.AsNoTracking()
                .GroupBy(result => result.SourceId)
                .Select(group => new { SourceId = group.Key, At = group.Max(result => result.RetrievedAt) })
                .ToListAsync(cancellationToken))
            .ToDictionary(row => row.SourceId, row => row.At);

        return
        [
            .. sources
                .OrderBy(source => source.Code, StringComparer.Ordinal)
                .Select(source => ToView(source, selected.Contains(source.Id)) with
                {
                    LastRetrievedAt = retrieved.TryGetValue(source.Id, out var at) ? at : null,
                }),
        ];
    }

    /// <summary>Lists the risk categories with their terms.</summary>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The categories ordered by number.</returns>
    public async Task<IReadOnlyList<RiskCategoryView>> ListRiskCategoriesAsync(CancellationToken cancellationToken)
    {
        var categories = await db.RiskCategories.AsNoTracking()
            .Include(category => category.Terms)
            .OrderBy(category => category.Number)
            .ToListAsync(cancellationToken);

        return
        [
            .. categories.Select(category => new RiskCategoryView(
                category.Number,
                category.Code,
                category.Name,
                category.Definition,
                category.DefaultSeverity,
                [
                    .. category.Terms
                        .OrderBy(term => term.Language, StringComparer.Ordinal)
                        .ThenBy(term => term.Term, StringComparer.Ordinal)
                        .Select(term => new RiskTermView(term.Language, term.Term)),
                ])),
        ];
    }

    /// <summary>Maps a source to its public view, without its internal settings.</summary>
    /// <param name="source">The source.</param>
    /// <param name="selected">Whether the tenant chose it.</param>
    /// <returns>The view.</returns>
    internal static SourceView ToView(Source source, bool selected) => new(
        source.Code,
        source.Name,
        source.Description,
        source.Country,
        source.Category,
        source.SupportedSubjectTypes(),
        Requirements(source),
        source.ExecutionProfile.ToString(),
        source.CacheTtlHours,
        source.TimeoutSeconds,
        source.UpdatedAt,
        selected,
        WebsiteUrl: source.WebsiteUrl,
        AllowsForeignName: SearchScope.AllowsForeignName(source),
        TaxIdChecksum: SourceSettings.Parse(source.Settings).GetStringOrNull(SearchPlanner.TaxIdChecksumSetting));

    /// <summary>Data of the subject that a source needs, following the rules of <see cref="SearchPlanner"/>.</summary>
    /// <param name="source">The source.</param>
    /// <returns>The requirements; empty if it only needs the name.</returns>
    internal static IReadOnlyList<SourceRequirement> Requirements(Source source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var requirements = new List<SourceRequirement>();
        if (!source.IsInternational)
        {
            requirements.Add(new SourceRequirement("country", SearchScope.AllowsForeignName(source)
                ? $"Subject country {source.Country} in recommended mode. Expanded searches also accept foreign subjects by name."
                : $"Subject country {source.Country}: only queried for subjects of that country."));
        }

        var settings = SourceSettings.Parse(source.Settings);
        if (string.Equals(settings.GetString(SearchPlanner.SearchFieldSetting, "name"), SearchPlanner.DocumentSearchField, StringComparison.OrdinalIgnoreCase))
        {
            var checksum = settings.GetStringOrNull(SearchPlanner.TaxIdChecksumSetting);
            requirements.Add(new SourceRequirement(
                "taxId",
                string.Equals(checksum, TaxIds.PeruRuc, StringComparison.OrdinalIgnoreCase)
                    ? "Valid 11-digit RUC: searches by document and, without it, the search is Skipped."
                    : "Subject document: searches by document and, without it, the search is Skipped."));
        }

        return requirements;
    }
}
