using System.Linq.Expressions;
using FvIntegrityAi.Chassis.Errors;
using FvIntegrityAi.Chassis.Pagination;
using FvIntegrityAi.Chassis.Persistence;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.SubjectTypes;
using Radar.Contracts;

namespace Radar.Api.Admin;

/// <summary>The list of aliases of the subject type that EY administers; every write refreshes the snapshot of this instance at once.</summary>
public sealed class SubjectTypeAliasAdministration(
    RadarDbContext db,
    PageRequestFactory pages,
    SubjectTypeAliasRefresher refresher,
    TimeProvider clock)
{
    private const int MaxAliasLength = 100;

    private static readonly SortPolicy Sorting = new(["alias", "type", "createdAt"], new SortOrder("alias", SortDirection.Asc));

    private static readonly Dictionary<string, Expression<Func<SubjectTypeAlias, object>>> SortMap = new(StringComparer.Ordinal)
    {
        ["alias"] = alias => alias.NormalizedAlias,
        ["type"] = alias => alias.SubjectType,
        ["createdAt"] = alias => alias.CreatedAt,
    };

    private static readonly string[] ReservedKeys =
    [
        SubjectTypeAliasNormalizer.Normalize(nameof(SubjectType.Company)),
        SubjectTypeAliasNormalizer.Normalize(nameof(SubjectType.Person)),
    ];

    public async Task<Page<SubjectTypeAliasView>> ListAsync(PageCriteria criteria, SubjectType? type, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var query = db.SubjectTypeAliases.AsNoTracking();
        if (type is { } wanted)
        {
            query = query.Where(alias => alias.SubjectType == wanted);
        }

        var page = await query.ToPageAsync(pages.ToPageRequest(criteria, Sorting), SortMap, alias => alias.Id, cancellationToken);
        return page.Map(View);
    }

    public async Task<SubjectTypeAliasView> CreateAsync(SubjectTypeAliasRequest? request, CancellationToken cancellationToken)
    {
        var (text, key, type) = Validate(request);
        await EnsureFreeAsync(key, except: null, cancellationToken);
        var now = clock.GetUtcNow();
        var alias = new SubjectTypeAlias
        {
            Id = Guid.CreateVersion7(),
            Alias = text,
            NormalizedAlias = key,
            SubjectType = type,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.SubjectTypeAliases.Add(alias);
        await SaveAsync(key, cancellationToken);
        await refresher.RefreshAsync(cancellationToken);
        return View(alias);
    }

    public async Task<SubjectTypeAliasView> UpdateAsync(Guid id, SubjectTypeAliasRequest? request, CancellationToken cancellationToken)
    {
        var (text, key, type) = Validate(request);
        var alias = await FindAsync(id, cancellationToken);
        await EnsureFreeAsync(key, except: id, cancellationToken);
        alias.Alias = text;
        alias.NormalizedAlias = key;
        alias.SubjectType = type;
        alias.UpdatedAt = clock.GetUtcNow();
        await SaveAsync(key, cancellationToken);
        await refresher.RefreshAsync(cancellationToken);
        return View(alias);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var alias = await FindAsync(id, cancellationToken);
        db.SubjectTypeAliases.Remove(alias);
        await db.SaveChangesAsync(cancellationToken);
        await refresher.RefreshAsync(cancellationToken);
    }

    private static (string Alias, string Key, SubjectType Type) Validate(SubjectTypeAliasRequest? request)
    {
        var text = request?.Alias?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            throw Invalid("Required: provide the alias.");
        }

        if (text.Length > MaxAliasLength)
        {
            throw Invalid($"The alias must have at most {MaxAliasLength} characters.");
        }

        var key = SubjectTypeAliasNormalizer.Normalize(text);
        if (key.Length == 0)
        {
            throw Invalid("The alias must contain at least one letter or digit.");
        }

        if (ReservedKeys.Contains(key, StringComparer.Ordinal))
        {
            throw Invalid("Company and Person are always accepted and cannot be registered as aliases.");
        }

        if (request?.Type is not { } type)
        {
            throw Invalid("Required: type must be Company or Person.");
        }

        return (text, key, type);
    }

    private static DomainException Invalid(string detail) => new(RadarErrors.SubjectTypeAliasInvalid, detail);

    private async Task EnsureFreeAsync(string key, Guid? except, CancellationToken cancellationToken)
    {
        var existing = await db.SubjectTypeAliases.AsNoTracking()
            .Where(alias => alias.NormalizedAlias == key && alias.Id != except)
            .Select(alias => alias.Alias)
            .FirstOrDefaultAsync(cancellationToken);
        if (existing is not null)
        {
            throw Exists(existing);
        }
    }

    private static DomainException Exists(string existing) =>
        new(RadarErrors.SubjectTypeAliasExists, $"The alias '{existing}' already covers that value.");

    private async Task SaveAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (SqlErrors.IsUniqueViolation(exception))
        {
            var existing = await db.SubjectTypeAliases.AsNoTracking()
                .Where(alias => alias.NormalizedAlias == key)
                .Select(alias => alias.Alias)
                .FirstOrDefaultAsync(cancellationToken);
            throw Exists(existing ?? key);
        }
    }

    private async Task<SubjectTypeAlias> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await db.SubjectTypeAliases.SingleOrDefaultAsync(alias => alias.Id == id, cancellationToken)
            ?? throw new DomainException(RadarErrors.SubjectTypeAliasNotFound, $"Subject type alias '{id}' does not exist.");

    private static SubjectTypeAliasView View(SubjectTypeAlias alias) =>
        new(alias.Id, alias.Alias, alias.NormalizedAlias, alias.SubjectType, alias.CreatedAt, alias.UpdatedAt);
}
