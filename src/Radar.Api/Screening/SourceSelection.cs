using FvIntegrityAi.Chassis.Errors;
using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Screening;

/// <summary>
/// The sources a screening may query: those chosen by the tenant that are active, narrowed to the
/// <c>sources[]</c> of the request when it comes. A request can ask for fewer sources, never for more.
/// </summary>
public static class SourceSelection
{
    /// <param name="tenantSelection">The sources the tenant chose, active or not.</param>
    /// <param name="requestedCodes">The <c>sources[]</c> of the request, normalized; empty means all of the selection.</param>
    public static IReadOnlyList<Source> Resolve(IReadOnlyCollection<Source> tenantSelection, IReadOnlyCollection<string> requestedCodes)
    {
        ArgumentNullException.ThrowIfNull(tenantSelection);
        ArgumentNullException.ThrowIfNull(requestedCodes);

        var candidates = tenantSelection
            .Where(source => source.IsActive)
            .OrderBy(source => source.Code, StringComparer.Ordinal)
            .ToList();
        if (candidates.Count == 0)
        {
            throw new DomainException(
                RadarErrors.NoSourcesSelected,
                "The tenant has no selected and active sources, so nothing is searched. Select them with PUT " + ApiRoutes.Prefix() + "/tenant/sources.");
        }

        if (requestedCodes.Count == 0)
        {
            return candidates;
        }

        var notEnabled = requestedCodes
            .Where(code => !candidates.Any(source => string.Equals(source.Code, code, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        if (notEnabled.Count > 0)
        {
            throw new DomainException(
                RadarErrors.SourceNotEnabled,
                $"These sources are not selected by the tenant or are not active: {string.Join(", ", notEnabled)}.");
        }

        return [.. candidates.Where(source => requestedCodes.Contains(source.Code, StringComparer.OrdinalIgnoreCase))];
    }
}
