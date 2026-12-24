using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Tenancy;

/// <summary>Narrowing of the screenings a caller reads: with an API key, only those of its own application (ADR 0013).</summary>
public static class ScreeningVisibility
{
    /// <summary>Keeps the screenings the caller may see; Entra and portal callers keep every screening of the tenant.</summary>
    /// <param name="query">Screenings already limited to the tenant.</param>
    /// <param name="context">The request.</param>
    /// <returns>The query, restricted to the application of the key when the caller used one.</returns>
    public static IQueryable<ScreeningRequest> VisibleTo(this IQueryable<ScreeningRequest> query, RequestContext context)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(context);
        if (context.ApiKeyId is null)
        {
            return query;
        }

        var applicationId = context.RequiredApplicationId;
        return query.Where(screening => screening.ApplicationId == applicationId);
    }
}
