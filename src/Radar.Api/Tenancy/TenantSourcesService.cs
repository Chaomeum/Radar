using FvIntegrityAi.Chassis.Errors;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Catalog;
using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Tenancy;

/// <summary>Reads the current tenant and replaces its selection of sources for an application.</summary>
public sealed partial class TenantSourcesService(RadarDbContext db, RequestContext context, CatalogQueries catalog, TimeProvider clock, ILogger<TenantSourcesService> logger)
{
    /// <summary>Gets the current tenant with its selection.</summary>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The tenant, the application and the chosen sources.</returns>
    public async Task<TenantView> GetAsync(CancellationToken cancellationToken)
    {
        var tenantId = context.RequiredTenantId;
        var applicationId = context.RequiredApplicationId;
        var tenant = await db.Tenants.AsNoTracking()
            .Where(candidate => candidate.Id == tenantId)
            .Select(candidate => new { candidate.Code, candidate.Name })
            .SingleAsync(cancellationToken);
        var application = await db.Applications.AsNoTracking()
            .Where(candidate => candidate.Id == applicationId)
            .Select(candidate => new { candidate.Code, candidate.Name })
            .SingleAsync(cancellationToken);
        var sources = await SelectedCodesAsync(applicationId, tenantId, cancellationToken);
        return new TenantView(tenant.Code, tenant.Name, application.Code, application.Name, sources);
    }

    /// <summary>Replaces the selection of sources of the current tenant for the calling application.</summary>
    /// <param name="request">The codes of the new selection; an empty list leaves the tenant without sources.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The catalog with the new selection marked.</returns>
    public async Task<IReadOnlyList<SourceView>> ReplaceAsync(SelectSourcesRequest? request, CancellationToken cancellationToken)
    {
        var codes = ReadCodes(request);
        var tenantId = context.RequiredTenantId;
        var applicationId = context.RequiredApplicationId;
        await ReplaceCoreAsync(codes, applicationId, tenantId, context.RequiredTenantCode, context.ApplicationCode, cancellationToken);
        return await catalog.ListSourcesAsync(applicationId, tenantId, cancellationToken);
    }

    /// <summary>Replaces the selection of sources of a tenant for an application, for EY administration (the caller is not acting for it).</summary>
    /// <param name="applicationCode">Code of the application.</param>
    /// <param name="tenantCode">Code of the tenant, which the application must act for.</param>
    /// <param name="request">The codes of the new selection; an empty list leaves the tenant without sources.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the selection is saved.</returns>
    public async Task ReplaceForAsync(string applicationCode, string tenantCode, SelectSourcesRequest? request, CancellationToken cancellationToken)
    {
        var codes = ReadCodes(request);
        var wantedApplication = applicationCode?.Trim() ?? string.Empty;
        var wantedTenant = tenantCode?.Trim() ?? string.Empty;
        var applicationId = await db.Applications.AsNoTracking()
            .Where(application => application.Code == wantedApplication)
            .Select(application => (Guid?)application.Id)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainException(RadarErrors.ApplicationNotFound, $"Application '{wantedApplication}' does not exist.");
        var tenantId = await db.Tenants.AsNoTracking()
            .Where(tenant => tenant.Code == wantedTenant)
            .Select(tenant => (Guid?)tenant.Id)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainException(RadarErrors.TenantNotFound, $"Tenant '{wantedTenant}' does not exist.");
        var linked = await db.ApplicationTenants.AsNoTracking()
            .AnyAsync(link => link.ApplicationId == applicationId && link.TenantId == tenantId, cancellationToken);
        if (!linked)
        {
            throw new DomainException(RadarErrors.TenantNotAllowed, $"Application '{wantedApplication}' does not act for tenant '{wantedTenant}': link it first.");
        }

        await ReplaceCoreAsync(codes, applicationId, tenantId, wantedTenant, wantedApplication, cancellationToken);
    }

    private async Task ReplaceCoreAsync(IReadOnlyList<string> codes, Guid applicationId, Guid tenantId, string tenantCode, string? applicationCode, CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(
            (Codes: codes, ApplicationId: applicationId, TenantId: tenantId, TenantCode: tenantCode, ApplicationCode: applicationCode),
            (_, state, ct) => ReplaceInTransactionAsync(state.Codes, state.ApplicationId, state.TenantId, state.TenantCode, state.ApplicationCode, ct),
            verifySucceeded: null,
            cancellationToken);
    }

    /// <summary>Validates the codes of a selection and removes the repeated ones.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The distinct trimmed codes.</returns>
    internal static IReadOnlyList<string> ReadCodes(SelectSourcesRequest? request)
    {
        if (request?.Sources is not { } sources)
        {
            throw CommonExceptions.InvalidField("sources", "Required: provide the list of source codes (it may be empty).");
        }

        if (sources.Any(string.IsNullOrWhiteSpace))
        {
            throw CommonExceptions.InvalidField("sources", "Each source must be a catalog code, for example OFAC.");
        }

        return [.. sources.Select(code => code.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private async Task<bool> ReplaceInTransactionAsync(IReadOnlyList<string> codes, Guid applicationId, Guid tenantId, string tenantCode, string? applicationCode, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var now = clock.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var active = await db.Sources.AsNoTracking()
            .Where(source => source.IsActive)
            .Select(source => new { source.Id, source.Code })
            .ToListAsync(cancellationToken);
        var unavailable = codes
            .Where(code => !active.Any(source => string.Equals(source.Code, code, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        if (unavailable.Count > 0)
        {
            throw new DomainException(
                RadarErrors.SourceNotAvailable,
                $"These sources do not exist in the catalog or are not active: {string.Join(", ", unavailable)}.");
        }

        var chosen = active
            .Where(source => codes.Contains(source.Code, StringComparer.OrdinalIgnoreCase))
            .Select(source => source.Id)
            .ToHashSet();
        var current = await db.TenantSources
            .Where(choice => choice.ApplicationId == applicationId && choice.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        // Sources kept in the selection preserve their original selected_at.
        db.TenantSources.RemoveRange(current.Where(choice => !chosen.Contains(choice.SourceId)));
        foreach (var sourceId in chosen.Where(id => current.All(choice => choice.SourceId != id)))
        {
            db.TenantSources.Add(new TenantSource { ApplicationId = applicationId, TenantId = tenantId, SourceId = sourceId, SelectedAt = now });
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        LogReplaced(tenantCode, applicationCode, chosen.Count);
        return true;
    }

    private async Task<IReadOnlyList<string>> SelectedCodesAsync(Guid applicationId, Guid tenantId, CancellationToken cancellationToken)
    {
        var codes = await db.TenantSources.AsNoTracking()
            .Where(choice => choice.ApplicationId == applicationId && choice.TenantId == tenantId)
            .Join(db.Sources.AsNoTracking(), choice => choice.SourceId, source => source.Id, (_, source) => source.Code)
            .ToListAsync(cancellationToken);
        return [.. codes.Order(StringComparer.Ordinal)];
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Tenant {TenantCode} now uses {Count} source(s), changed by application {ApplicationCode}")]
    private partial void LogReplaced(string tenantCode, string? applicationCode, int count);
}
