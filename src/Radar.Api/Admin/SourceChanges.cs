using System.Diagnostics;
using System.Linq.Expressions;
using System.Text.Json.Nodes;
using FvIntegrityAi.Chassis.Errors;
using FvIntegrityAi.Chassis.Pagination;
using FvIntegrityAi.Chassis.Persistence;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Admin;

/// <summary>
/// The history of the settings of the sources: records what a change touched (secrets and identifiers masked) and reads it
/// back, paged. The administrator view and the operator view of the addresses share one query.
/// </summary>
public sealed class SourceChanges(RadarDbContext db, PageRequestFactory pages)
{
    private const int MaxValueLength = 2000;

    private static readonly SortPolicy Sorting = new(["changedAt"], new SortOrder("changedAt", SortDirection.Desc));

    private static readonly Dictionary<string, Expression<Func<SourceChange, object>>> SortMap = new(StringComparer.Ordinal)
    {
        ["changedAt"] = change => change.ChangedAt,
    };

    /// <summary>Lists the changes of one source, the latest first.</summary>
    /// <param name="code">Source code.</param>
    /// <param name="criteria">Page, size and sort (changedAt).</param>
    /// <param name="addressesOnly">Only the changes of addresses (keys ending in <c>Url</c> or http(s) values).</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <exception cref="DomainException">The source does not exist (404).</exception>
    public async Task<Page<SourceChangeView>> ListAsync(string code, PageCriteria criteria, bool addressesOnly, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var wanted = code?.Trim() ?? string.Empty;
        if (!await db.Sources.AsNoTracking().AnyAsync(source => source.Code == wanted, cancellationToken))
        {
            throw new DomainException(RadarErrors.SourceNotFound, $"Source '{wanted}' does not exist.");
        }

        var request = pages.ToPageRequest(criteria, Sorting);
        var query = db.SourceChanges.AsNoTracking().Where(change => change.SourceCode == wanted);
        if (addressesOnly)
        {
            query = query.Where(change => change.FieldKey.EndsWith("Url")
                || (change.OldValue != null && change.OldValue.StartsWith("http"))
                || (change.NewValue != null && change.NewValue.StartsWith("http")));
        }

        var page = await query.ToPageAsync(request, SortMap, change => change.Id, cancellationToken);
        return page.Map(change => new SourceChangeView(change.Id, change.SourceCode, change.ChangedAt, change.ChangedBy, change.FieldKey, change.OldValue, change.NewValue, change.CorrelationId));
    }

    /// <summary>The rows for every leaf of the settings that differs between two versions of them.</summary>
    /// <param name="code">Source code.</param>
    /// <param name="before">The settings before, as JSON.</param>
    /// <param name="after">The settings after, as JSON.</param>
    /// <param name="at">When the change happens.</param>
    /// <param name="actor">Who changes it.</param>
    internal static IReadOnlyList<SourceChange> Diff(string code, string? before, string? after, DateTimeOffset at, string? actor)
    {
        var correlation = Activity.Current?.TraceId.ToString();
        var old = Values(before);
        var current = Values(after);
        var rows = new List<SourceChange>();
        foreach (var key in old.Keys.Union(current.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            old.TryGetValue(key, out var was);
            current.TryGetValue(key, out var now);
            if (was == now)
            {
                continue;
            }

            var sensitive = SourceSettingsRules.IsSensitivePath(key);
            rows.Add(new SourceChange
            {
                Id = Guid.NewGuid(),
                SourceCode = code,
                ChangedAt = at,
                ChangedBy = actor,
                FieldKey = key.Length > 200 ? key[..200] : key,
                OldValue = Shown(was, sensitive),
                NewValue = Shown(now, sensitive),
                CorrelationId = correlation,
            });
        }

        return rows;
    }

    private static string? Shown(string? value, bool sensitive) => value switch
    {
        null => null,
        _ when sensitive => SourceSettingsRules.Mask,
        _ => value.Length > MaxValueLength ? value[..MaxValueLength] : value,
    };

    private static Dictionary<string, string> Values(string? settings) =>
        string.IsNullOrWhiteSpace(settings)
            ? []
            : SourceSettingsPaths.Leaves(JsonNode.Parse(settings))
                .ToDictionary(
                    leaf => leaf.Key,
                    leaf => leaf.Value.TryGetValue<string>(out var text) ? text : leaf.Value.ToJsonString(),
                    StringComparer.Ordinal);
}
