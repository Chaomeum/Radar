using System.Text.Json;
using System.Text.Json.Nodes;
using FvIntegrityAi.Chassis.Errors;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Tenancy;

namespace Radar.Api.Admin;

/// <summary>
/// The addresses a source queries (the keys of its settings that are URLs): reading them, changing one and restoring the
/// value it started with. The starting value of a key is the old value of its first recorded change (ADR 0014).
/// </summary>
public sealed partial class SourceEndpoints(RadarDbContext db, TimeProvider clock, IConfiguration configuration, RequestContext context, ILogger<SourceEndpoints> logger)
{
    /// <summary>Lists the addresses of a source; never any other setting.</summary>
    /// <param name="code">Source code.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <exception cref="DomainException">The source does not exist (404).</exception>
    public async Task<IReadOnlyList<SourceEndpointView>> ListAsync(string code, CancellationToken cancellationToken)
    {
        var wanted = Normalize(code);
        var source = await db.Sources.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Code == wanted, cancellationToken)
            ?? throw SourceMissing(wanted);
        var addresses = SourceSettingsRules.Addresses(Settings(source));
        var history = await HistoryAsync(wanted, addresses.Select(address => address.Key), cancellationToken);
        return [.. addresses.OrderBy(address => address.Key, StringComparer.Ordinal).Select(address => ToView(address.Key, address.Value, history))];
    }

    /// <summary>Changes one address after validating it.</summary>
    /// <param name="code">Source code.</param>
    /// <param name="key">Path of the key.</param>
    /// <param name="request">The new address.</param>
    /// <param name="ifMatch">Optional ETag of the source.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <exception cref="DomainException">The source or the key does not exist (404), the address is not valid (400) or the source changed (412/409).</exception>
    public async Task<SourceEndpointView> ChangeAsync(string code, string key, UpdateSourceEndpointRequest? request, string? ifMatch, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw CommonExceptions.InvalidField("body", "Required: provide the new url.");
        }

        var wanted = Normalize(code);
        var source = await db.Sources.SingleOrDefaultAsync(candidate => candidate.Code == wanted, cancellationToken)
            ?? throw SourceMissing(wanted);
        _ = Find(source, key);
        var url = request.Url?.Trim();
        SourceSettingsRules.ValidateAddress(key, url, source.Settings, configuration.GetSection("Radar:Sources:AllowedHosts").Get<string[]>() ?? []);
        return await SaveAsync(source, key, url!, ifMatch, cancellationToken);
    }

    /// <summary>Restores the address a key started with.</summary>
    /// <param name="code">Source code.</param>
    /// <param name="key">Path of the key.</param>
    /// <param name="ifMatch">Optional ETag of the source.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <exception cref="DomainException">The source or the key does not exist (404), the starting value is not known (409) or the source changed (412/409).</exception>
    public async Task<SourceEndpointView> RestoreAsync(string code, string key, string? ifMatch, CancellationToken cancellationToken)
    {
        var wanted = Normalize(code);
        var source = await db.Sources.SingleOrDefaultAsync(candidate => candidate.Code == wanted, cancellationToken)
            ?? throw SourceMissing(wanted);
        var current = Find(source, key);
        var history = await HistoryAsync(wanted, [key], cancellationToken);
        var first = history.GetValueOrDefault(key)?.First;
        if (first is null)
        {
            // Never changed: it already is the starting value.
            return ToView(key, current, history);
        }

        if (first.OldValue is null)
        {
            throw new DomainException(RadarErrors.SourceEndpointNoDefault, $"Key '{key}' was added after the source was created, so there is no default value to restore.");
        }

        return current == first.OldValue
            ? ToView(key, current, history)
            : await SaveAsync(source, key, first.OldValue, ifMatch, cancellationToken);
    }

    private static string Normalize(string? code) => code?.Trim() ?? string.Empty;

    private static DomainException SourceMissing(string code) => new(RadarErrors.SourceNotFound, $"Source '{code}' does not exist.");

    private static JsonElement Settings(Source source)
    {
        using var settings = JsonDocument.Parse(string.IsNullOrWhiteSpace(source.Settings) ? "{}" : source.Settings);
        return settings.RootElement.Clone();
    }

    private static SourceEndpointView ToView(string key, string url, Dictionary<string, KeyHistory> history)
    {
        if (!history.TryGetValue(key, out var changes))
        {
            return new SourceEndpointView(key, url, true, null, null);
        }

        return new SourceEndpointView(key, url, changes.First.OldValue is null ? null : url == changes.First.OldValue, changes.Last.ChangedAt, changes.Last.ChangedBy);
    }

    private static string Find(Source source, string key)
    {
        var address = SourceSettingsRules.Addresses(Settings(source)).Where(candidate => candidate.Key == key).ToList();
        return address.Count == 1
            ? address[0].Value
            : throw new DomainException(RadarErrors.SourceEndpointNotFound, $"Source '{source.Code}' has no address '{key}'.");
    }

    private async Task<SourceEndpointView> SaveAsync(Source source, string key, string url, string? ifMatch, CancellationToken cancellationToken)
    {
        var precondition = EntityTags.Check(ifMatch, source.RowVersion);
        var settings = JsonNode.Parse(source.Settings);
        if (!SourceSettingsPaths.TrySetString(settings, key, url))
        {
            throw new DomainException(RadarErrors.SourceEndpointNotFound, $"Source '{source.Code}' has no address '{key}'.");
        }

        var now = clock.GetUtcNow();
        var before = source.Settings;
        source.Settings = settings!.ToJsonString();
        source.UpdatedAt = now;
        db.SourceChanges.AddRange(SourceChanges.Diff(source.Code, before, source.Settings, now, context.ActorOrApplication));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw EntityTags.Stale(precondition);
        }

        LogChanged(source.Code, key, context.ActorOrApplication);
        var history = await HistoryAsync(source.Code, [key], cancellationToken);
        return ToView(key, url, history);
    }

    private async Task<Dictionary<string, KeyHistory>> HistoryAsync(string code, IEnumerable<string> keys, CancellationToken cancellationToken)
    {
        var wanted = keys.ToList();
        var rows = await db.SourceChanges.AsNoTracking()
            .Where(change => change.SourceCode == code && wanted.Contains(change.FieldKey))
            .OrderBy(change => change.ChangedAt)
            .ThenBy(change => change.Id)
            .ToListAsync(cancellationToken);
        return rows.GroupBy(change => change.FieldKey, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => new KeyHistory(group.First(), group.Last()), StringComparer.Ordinal);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Source {SourceCode}: changed address {Key} by {Actor}")]
    private partial void LogChanged(string sourceCode, string key, string? actor);

    private sealed record KeyHistory(SourceChange First, SourceChange Last);
}
