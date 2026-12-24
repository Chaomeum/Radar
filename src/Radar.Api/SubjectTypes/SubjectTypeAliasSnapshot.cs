using Microsoft.EntityFrameworkCore;
using Radar.Api.Infrastructure.Persistence;
using Radar.Contracts;

namespace Radar.Api.SubjectTypes;

/// <summary>
/// The configured aliases in memory, so that reading a request body never touches the database: a singleton replaced as a
/// whole (normalized key to type) at startup, on every write of this instance and every minute by <see cref="SubjectTypeAliasRefresher"/>.
/// </summary>
public sealed class SubjectTypeAliasSnapshot
{
    private volatile IReadOnlyDictionary<string, SubjectType> _aliases = new Dictionary<string, SubjectType>(StringComparer.Ordinal);

    /// <summary>Looks a value up by its normalized key.</summary>
    /// <param name="value">The incoming text, not normalized.</param>
    /// <param name="type">The type it stands for.</param>
    /// <returns>Whether the value is a configured alias.</returns>
    public bool TryResolve(string value, out SubjectType type) =>
        _aliases.TryGetValue(SubjectTypeAliasNormalizer.Normalize(value), out type);

    /// <summary>Loads every alias from the database and replaces the snapshot; on failure the previous one is kept and the exception propagates.</summary>
    /// <param name="db">The database.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task RefreshAsync(RadarDbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var rows = await db.SubjectTypeAliases.AsNoTracking()
            .Select(alias => new { alias.NormalizedAlias, alias.SubjectType })
            .ToListAsync(cancellationToken);
        _aliases = rows.ToDictionary(row => row.NormalizedAlias, row => row.SubjectType, StringComparer.Ordinal);
    }

    /// <summary>Replaces the snapshot with the given aliases (normalized key to type).</summary>
    /// <param name="aliases">The aliases.</param>
    public void Replace(IReadOnlyDictionary<string, SubjectType> aliases) => _aliases = aliases;
}
