using System.Text.Json;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>
/// Decides, for each candidate source, whether it applies to the subject and how it runs. A source that needs a datum
/// that did not come is skipped with its reason and does not block the others.
/// </summary>
public static class SearchPlanner
{
    public const string SearchFieldSetting = "searchField";
    public const string DocumentSearchField = "document";
    public const string TaxIdChecksumSetting = "taxIdChecksum";

    /// <param name="type">Type of the subject.</param>
    /// <param name="country">Country of the subject (ISO alpha-2), if it came.</param>
    /// <param name="taxId">Normalized tax id of the subject, if it came.</param>
    /// <param name="candidates">The sources chosen by the tenant, active and requested.</param>
    /// <param name="cachedResults">The valid cached result of the subject, by source id.</param>
    /// <param name="cachedNewsPayload">Payload of the AM candidate after checking its schema version.</param>
    /// <param name="taxonomy">Current catalog rules, needed to validate a cached AM search.</param>
    /// <param name="scope">Geographic policy after tenant selection.</param>
    public static IReadOnlyList<PlannedSearch> Plan(
        SubjectType type,
        string? country,
        string? taxId,
        IReadOnlyList<Source> candidates,
        IReadOnlyDictionary<Guid, Guid> cachedResults,
        string? cachedNewsPayload = null,
        IReadOnlyList<RiskCategoryDescriptor>? taxonomy = null,
        string scope = SearchScope.Recommended)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(cachedResults);

        var plan = new List<PlannedSearch>(candidates.Count);
        foreach (var source in candidates)
        {
            if (Exclusion(source, type, country, scope) is not null)
            {
                continue;
            }

            if (!source.IsInternational && country is null)
            {
                plan.Add(Skip(source, SearchErrorCodes.MissingCountry, $"{source.Code} is a {source.Country} source: the subject's country is missing."));
                continue;
            }

            var settings = SourceSettings.Parse(source.Settings);
            if (string.Equals(settings.GetString(SearchFieldSetting, "name"), DocumentSearchField, StringComparison.OrdinalIgnoreCase))
            {
                if (taxId is null)
                {
                    plan.Add(Skip(source, SearchErrorCodes.MissingTaxId, $"{source.Code} searches by document and the subject's taxId was not sent."));
                    continue;
                }

                if (settings.GetStringOrNull(TaxIdChecksumSetting) is { } checksum && !TaxIds.IsValid(checksum, taxId))
                {
                    plan.Add(Skip(source, SearchErrorCodes.InvalidTaxId, $"The taxId {taxId} is not valid for {source.Code} (check {checksum})."));
                    continue;
                }
            }

            var reuse = cachedResults.TryGetValue(source.Id, out var resultId);
            if (reuse && source.Code == NewsCoverage.SourceCode)
            {
                using var catalog = JsonDocument.Parse(source.Settings);
                reuse = settings.GetBool("usesRiskTaxonomy", false) && taxonomy is { Count: > 0 } &&
                    NewsCoverage.CanReuse(cachedNewsPayload, NewsCoverageKey.Compute(catalog.RootElement, taxonomy));
            }

            plan.Add(reuse
                ? new PlannedSearch(source, SearchStatus.Completed, null, null, resultId)
                : new PlannedSearch(source, SearchStatus.Pending, null, null, null));
        }

        return plan;
    }

    /// <summary>
    /// The candidates <see cref="Plan"/> leaves out because they do not apply to the subject: another type of subject, or
    /// another country. A national source with no subject country is not listed: it is planned as skipped.
    /// </summary>
    public static IReadOnlyList<NotApplicableSource> NotApplicable(SubjectType type, string? country, IReadOnlyList<Source> candidates, string scope = SearchScope.Recommended)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        var excluded = new List<NotApplicableSource>();
        foreach (var source in candidates)
        {
            if (Exclusion(source, type, country, scope) is { } reason)
            {
                excluded.Add(new NotApplicableSource(source.Code, reason));
            }
        }

        return excluded;
    }

    private static string? Exclusion(Source source, SubjectType type, string? country, string scope)
    {
        if (!source.Supports(type))
        {
            return NotApplicableReasons.SubjectTypeNotSupported;
        }

        return !source.IsInternational && country is not null &&
            !string.Equals(country, source.Country, StringComparison.OrdinalIgnoreCase) &&
            !SearchScope.ForeignNameOnly(source, country, scope)
            ? NotApplicableReasons.CountryMismatch : null;
    }

    private static PlannedSearch Skip(Source source, string errorCode, string errorMessage) =>
        new(source, SearchStatus.Skipped, errorCode, errorMessage, null);
}
