using System.Linq.Expressions;
using FvIntegrityAi.Chassis.Errors;
using FvIntegrityAi.Chassis.Pagination;
using FvIntegrityAi.Chassis.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Monitoring;
using Radar.Api.Domain.Screening;
using Radar.Api.Domain.Suppliers;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Infrastructure.Validation;
using Radar.Api.Screening;
using Radar.Api.Tenancy;

namespace Radar.Api.Suppliers;

/// <summary>
/// The portfolio of suppliers of the current tenant. The global filter of <see cref="RadarDbContext"/> hides those of the other
/// tenants, so the id of a supplier of another client answers as not found.
/// </summary>
public sealed class SupplierService(RadarDbContext db, RequestContext context, PageRequestFactory pages, ScreeningQueries screenings, IOptions<SupplierOptions> options, TimeProvider clock)
{
    private static readonly SortPolicy Sorting = new(["name", "createdAt", "lastScreenedAt", "country"], new SortOrder("name", SortDirection.Asc));

    private static readonly Dictionary<string, Expression<Func<Supplier, object>>> SortMap = new(StringComparer.Ordinal)
    {
        ["name"] = supplier => supplier.NormalizedName,
        ["createdAt"] = supplier => supplier.CreatedAt,
        ["lastScreenedAt"] = supplier => supplier.LastScreenedAt!,
        ["country"] = supplier => supplier.Country,
    };

    /// <summary>Lists the suppliers, by name.</summary>
    public async Task<Page<SupplierView>> ListAsync(PageCriteria criteria, SupplierFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentNullException.ThrowIfNull(filter);
        var request = pages.ToPageRequest(criteria, Sorting);

        var query = Filtered(db.Suppliers.AsNoTracking(), filter);
        var page = await query.ToPageAsync(request, SortMap, supplier => supplier.Id, cancellationToken);
        var frequency = await ReviewFrequencyAsync(cancellationToken);
        return page.Map(supplier => View(supplier, frequency));
    }

    /// <summary>The suppliers that match the filters, by name, up to the configured cap, for the Excel export.</summary>
    public async Task<IReadOnlyList<SupplierView>> ExportAsync(SupplierFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var suppliers = await Filtered(db.Suppliers.AsNoTracking(), filter)
            .OrderBy(supplier => supplier.NormalizedName).ThenBy(supplier => supplier.Id)
            .Take(options.Value.MaxExportRows)
            .ToListAsync(cancellationToken);
        var frequency = await ReviewFrequencyAsync(cancellationToken);
        return [.. suppliers.Select(supplier => View(supplier, frequency))];
    }

    /// <summary>The screenings of a supplier, newest first.</summary>
    public async Task<Page<ScreeningListItem>> ListScreeningsAsync(Guid id, PageCriteria criteria, CancellationToken cancellationToken)
    {
        if (!await db.Suppliers.AsNoTracking().AnyAsync(supplier => supplier.Id == id, cancellationToken))
        {
            throw NotFound(id);
        }

        return await screenings.ListAsync(criteria, new ScreeningFilter(SupplierScreeningService.ReferenceFor(id), null), cancellationToken);
    }

    private static IQueryable<Supplier> Filtered(IQueryable<Supplier> query, SupplierFilter filter)
    {
        if (!string.IsNullOrWhiteSpace(filter.Query))
        {
            var text = filter.Query.Trim();
            query = query.Where(supplier => supplier.Name.Contains(text) || (supplier.TradeName != null && supplier.TradeName.Contains(text)) || (supplier.TaxId != null && supplier.TaxId.Contains(text)));
        }

        if (!string.IsNullOrWhiteSpace(filter.Country))
        {
            var country = filter.Country.Trim().ToUpperInvariant();
            query = query.Where(supplier => supplier.Country == country);
        }

        if (!string.IsNullOrWhiteSpace(filter.DocumentType))
        {
            var documentType = filter.DocumentType.Trim().ToUpperInvariant();
            query = query.Where(supplier => supplier.DocumentType == documentType);
        }

        if (!string.IsNullOrWhiteSpace(filter.ThirdPartyType))
        {
            var kind = ThirdPartyTypes.Parse(filter.ThirdPartyType) ?? filter.ThirdPartyType;
            query = query.Where(supplier => supplier.ThirdPartyType == kind);
        }

        if (!string.IsNullOrWhiteSpace(filter.Sector))
        {
            var sector = ThirdPartySectors.Parse(filter.Sector) ?? filter.Sector;
            query = query.Where(supplier => supplier.Sector == sector);
        }

        if (filter.RiskLevel is { } risk)
        {
            query = query.Where(supplier => supplier.LastRiskLevel == risk);
        }

        if (filter.Status is { } status)
        {
            query = query.Where(supplier => supplier.Status == status);
        }

        if (filter.HasFindings is { } hasFindings)
        {
            query = hasFindings
                ? query.Where(supplier => supplier.LastRiskLevel != null && supplier.LastRiskLevel != RiskLevel.None)
                : query.Where(supplier => supplier.LastRiskLevel == null || supplier.LastRiskLevel == RiskLevel.None);
        }

        return query;
    }

    /// <summary>Returns a supplier.</summary>
    public async Task<SupplierView> GetAsync(Guid id, CancellationToken cancellationToken) =>
        View(await db.Suppliers.AsNoTracking().SingleOrDefaultAsync(supplier => supplier.Id == id, cancellationToken) ?? throw NotFound(id), await ReviewFrequencyAsync(cancellationToken));

    /// <summary>Adds a supplier.</summary>
    public async Task<SupplierView> CreateAsync(SupplierRequest? request, CancellationToken cancellationToken)
    {
        var input = Validate(request);
        var now = clock.GetUtcNow();
        var supplier = new Supplier
        {
            Id = Guid.CreateVersion7(),
            TenantId = context.RequiredTenantId,
            Name = input.Name,
            NormalizedName = input.NormalizedName,
            SupplierType = input.Type,
            Country = input.Country,
            TaxId = input.TaxId,
            SupplierKey = input.Key,
            TradeName = input.Inventory?.TradeName,
            DocumentType = input.Inventory?.DocumentType,
            ThirdPartyType = input.Inventory?.ThirdPartyType,
            Sector = input.Inventory?.Sector,
            Status = SupplierStatus.Active,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Suppliers.Add(supplier);
        await SaveAsync(cancellationToken);
        return View(supplier, await ReviewFrequencyAsync(cancellationToken));
    }

    /// <summary>Replaces the four parameters of a supplier.</summary>
    public async Task<SupplierView> UpdateAsync(Guid id, SupplierRequest? request, CancellationToken cancellationToken)
    {
        var input = Validate(request);
        var supplier = await db.Suppliers.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken) ?? throw NotFound(id);
        var changed = supplier.SupplierKey != input.Key || supplier.Name != input.Name || supplier.SupplierType != input.Type
            || supplier.Country != input.Country || supplier.TaxId != input.TaxId;
        var inventory = input.Inventory;
        var inventoryChanged = supplier.TradeName != inventory?.TradeName || supplier.DocumentType != inventory?.DocumentType
            || supplier.ThirdPartyType != inventory?.ThirdPartyType || supplier.Sector != inventory?.Sector;
        if (inventoryChanged)
        {
            supplier.TradeName = inventory?.TradeName;
            supplier.DocumentType = inventory?.DocumentType;
            supplier.ThirdPartyType = inventory?.ThirdPartyType;
            supplier.Sector = inventory?.Sector;
            supplier.UpdatedAt = clock.GetUtcNow();
            await SaveAsync(cancellationToken);
        }

        if (changed)
        {
            supplier.Name = input.Name;
            supplier.NormalizedName = input.NormalizedName;
            supplier.SupplierType = input.Type;
            supplier.Country = input.Country;
            supplier.TaxId = input.TaxId;
            supplier.SupplierKey = input.Key;
            supplier.LastScreeningId = null;
            supplier.LastScreeningStatus = null;
            supplier.LastRiskLevel = null;
            supplier.LastMatchCount = null;
            supplier.LastScreenedAt = null;
            supplier.UpdatedAt = clock.GetUtcNow();
            await SaveAsync(cancellationToken);
        }

        return View(supplier);
    }

    /// <summary>Archives or restores a supplier; it is idempotent.</summary>
    public async Task<SupplierView> SetStatusAsync(Guid id, SupplierStatus status, CancellationToken cancellationToken)
    {
        var supplier = await db.Suppliers.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken) ?? throw NotFound(id);
        if (supplier.Status != status)
        {
            supplier.Status = status;
            supplier.UpdatedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(cancellationToken);
        }

        return View(supplier);
    }

    /// <summary>The results of the latest screening of a supplier.</summary>
    public async Task<ScreeningResultsResponse> GetResultsAsync(Guid id, CancellationToken cancellationToken)
    {
        var screeningId = await db.Suppliers.AsNoTracking().Where(supplier => supplier.Id == id).Select(supplier => supplier.LastScreeningId).SingleOrDefaultAsync(cancellationToken);
        if (!await db.Suppliers.AsNoTracking().AnyAsync(supplier => supplier.Id == id, cancellationToken))
        {
            throw NotFound(id);
        }

        return screeningId is { } known
            ? await screenings.GetResultsAsync(known, cancellationToken)
            : throw new DomainException(RadarErrors.ScreeningNotFound, "The supplier has not been screened yet.");
    }

    /// <summary>The API view of a stored supplier.</summary>
    /// <param name="supplier">The stored supplier.</param>
    /// <param name="reviewFrequency">The client review frequency in Spanish, as <see cref="ReviewFrequencyAsync"/> returns it.</param>
    public static SupplierView View(Supplier supplier, string? reviewFrequency = null)
    {
        ArgumentNullException.ThrowIfNull(supplier);
        var last = supplier is { LastScreeningId: { } screeningId, LastScreeningStatus: { } status, LastScreenedAt: { } at }
            ? new SupplierLastResult(screeningId, status, supplier.LastRiskLevel, at)
            : null;
        return new SupplierView(supplier.Id, supplier.Name, supplier.SupplierType, supplier.Country, supplier.TaxId, supplier.Status, last, supplier.CreatedAt, supplier.UpdatedAt,
            supplier.TradeName, supplier.DocumentType, supplier.ThirdPartyType, supplier.Sector, supplier.LastMatchCount, reviewFrequency);
    }

    private async Task<string> ReviewFrequencyAsync(CancellationToken cancellationToken)
    {
        var settings = await db.MonitoringPlans.AsNoTracking().Where(row => row.IsEnabled).OrderBy(row => row.Frequency).Select(row => new { row.IsEnabled, row.Frequency }).FirstOrDefaultAsync(cancellationToken);
        return settings is null ? "Sin monitoreo periódico" : settings.Frequency switch
        {
            MonitoringFrequency.Daily => "Diaria",
            MonitoringFrequency.Weekly => "Semanal",
            MonitoringFrequency.Biweekly => "Quincenal",
            _ => "Mensual",
        };
    }

    private static SupplierInput Validate(SupplierRequest? request)
    {
        if (request is null)
        {
            throw CommonExceptions.InvalidField("body", "The body is required.");
        }

        var validation = SupplierRules.Validate(request.Name, request.Type?.ToString(), request.Country, request.TaxId, request.TradeName, request.DocumentType, request.ThirdPartyType, request.Sector);
        if (validation.Input is { } input)
        {
            return input;
        }

        var errors = new FieldErrors();
        foreach (var issue in validation.Issues)
        {
            errors.Add(issue.Field, issue.Message);
        }

        errors.ThrowIfAny();
        throw new InvalidOperationException("Invalid supplier without issues.");
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (SqlErrors.IsUniqueViolation(exception))
        {
            throw new DomainException(RadarErrors.SupplierConflict, "The client already has a supplier with that tax id (or, without a tax id, that name, type and country).");
        }
    }

    private static DomainException NotFound(Guid id) => new(RadarErrors.SupplierNotFound, $"Supplier {id} not found.");
}
