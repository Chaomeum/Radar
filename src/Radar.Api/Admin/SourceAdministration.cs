using System.Text.Json;
using FvIntegrityAi.Chassis.Errors;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Tenancy;

namespace Radar.Api.Admin;

/// <summary>
/// The catalog of sources as EY administers it. Adding a source is a row in <c>radar.sources</c> plus its class in the
/// workers; here only its operational settings change.
/// </summary>
public sealed partial class SourceAdministration(RadarDbContext db, TimeProvider clock, IConfiguration configuration, RequestContext context, ILogger<SourceAdministration> logger)
{
    public async Task<IReadOnlyList<SourceAdminView>> ListAsync(CancellationToken cancellationToken)
    {
        var sources = await db.Sources.AsNoTracking()
            .OrderBy(source => source.Code)
            .ToListAsync(cancellationToken);
        var selections = await db.TenantSources.AsNoTracking()
            .GroupBy(selection => selection.SourceId)
            .Select(group => new { SourceId = group.Key, Count = group.Select(selection => selection.TenantId).Distinct().Count() })
            .ToDictionaryAsync(row => row.SourceId, row => row.Count, cancellationToken);
        return [.. sources.Select(source => ToView(source, selections.GetValueOrDefault(source.Id)))];
    }

    public async Task<SourceAdminView> UpdateAsync(string code, UpdateSourceRequest? request, string? ifMatch, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw CommonExceptions.InvalidField("body", "Required: provide what changes.");
        }

        var wanted = code?.Trim() ?? string.Empty;
        var source = await db.Sources.SingleOrDefaultAsync(candidate => candidate.Code == wanted, cancellationToken)
            ?? throw new DomainException(RadarErrors.SourceNotFound, $"Source '{wanted}' does not exist.");
        var precondition = EntityTags.Check(ifMatch, source.RowVersion);

        if (request.Description is not null)
        {
            source.Description = AdminRules.Description(request.Description);
        }

        if (request.IsActive is { } isActive)
        {
            source.IsActive = isActive;
        }

        if (request.CacheTtlHours is { } cacheTtlHours)
        {
            source.CacheTtlHours = AdminRules.Range(cacheTtlHours, 0, AdminRules.MaxCacheTtlHours, "cacheTtlHours");
        }

        if (request.TimeoutSeconds is { } timeoutSeconds)
        {
            source.TimeoutSeconds = AdminRules.Range(timeoutSeconds, AdminRules.MinTimeoutSeconds, AdminRules.MaxTimeoutSeconds, "timeoutSeconds");
        }

        if (request.MaxConcurrency is { } maxConcurrency)
        {
            source.MaxConcurrency = AdminRules.Range(maxConcurrency, 1, AdminRules.MaxConcurrency, "maxConcurrency");
        }

        if (request.Settings is { } settings)
        {
            AdminRules.Settings(settings);
            var before = source.Settings;
            source.Settings = SourceSettingsRules.Apply(settings, source.Settings, configuration.GetSection("Radar:Sources:AllowedHosts").Get<string[]>() ?? []);
            db.SourceChanges.AddRange(SourceChanges.Diff(source.Code, before, source.Settings, clock.GetUtcNow(), context.ActorOrApplication));
        }

        source.UpdatedAt = clock.GetUtcNow();
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw EntityTags.Stale(precondition);
        }

        LogUpdated(source.Code, source.IsActive);

        var selectedBy = await db.TenantSources.AsNoTracking().Where(selection => selection.SourceId == source.Id).Select(selection => selection.TenantId).Distinct().CountAsync(cancellationToken);
        return ToView(source, selectedBy);
    }

    public async Task DeleteAsync(string code, CancellationToken cancellationToken)
    {
        var wanted = code?.Trim() ?? string.Empty;
        var source = await db.Sources.SingleOrDefaultAsync(candidate => candidate.Code == wanted, cancellationToken)
            ?? throw new DomainException(RadarErrors.SourceNotFound, $"Source '{wanted}' does not exist.");

        var hasHistory = await db.SourceSearches.IgnoreQueryFilters().AnyAsync(search => search.SourceId == source.Id, cancellationToken)
            || await db.SourceResults.IgnoreQueryFilters().AnyAsync(result => result.SourceId == source.Id, cancellationToken);
        if (hasHistory)
        {
            throw new DomainException(RadarErrors.SourceInUse, $"Source '{wanted}' already has searches or stored results; disable it instead of deleting it.");
        }

        db.TenantSources.RemoveRange(await db.TenantSources.Where(selection => selection.SourceId == source.Id).ToListAsync(cancellationToken));
        db.Sources.Remove(source);
        await db.SaveChangesAsync(cancellationToken);
        LogDeleted(wanted);
    }

    internal static SourceAdminView ToView(Source source, int selectedBy)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var settings = JsonDocument.Parse(string.IsNullOrWhiteSpace(source.Settings) ? "{}" : source.Settings);
        return new SourceAdminView(
            source.Id,
            source.Code,
            source.Name,
            source.Description,
            source.Country,
            source.Category,
            source.ExecutionProfile,
            source.SupportedSubjectTypes(),
            source.CacheTtlHours,
            source.TimeoutSeconds,
            source.MaxConcurrency,
            source.PayloadSchemaVersion,
            SourceSettingsRules.Redact(settings.RootElement),
            source.IsActive,
            selectedBy,
            source.CreatedAt,
            source.UpdatedAt,
            EntityTags.Version(source.RowVersion));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted source {SourceCode}")]
    private partial void LogDeleted(string sourceCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "Updated source {SourceCode} (active: {IsActive})")]
    private partial void LogUpdated(string sourceCode, bool isActive);
}
