using FvIntegrityAi.Chassis.Errors;
using FvIntegrityAi.Chassis.Pagination;
using FvIntegrityAi.Chassis.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Suppliers;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Infrastructure.Security;
using Radar.Api.Tenancy;

namespace Radar.Api.Suppliers;

/// <summary>
/// Loads suppliers from an Excel file. The file is rejected as a whole when it is not valid (see <see cref="SupplierWorkbookReader"/>); otherwise each
/// row is validated on its own: the good ones are applied (upsert by supplier key, so uploading the same file twice changes nothing) and the bad
/// ones are reported with their row and a code.
/// </summary>
public sealed class SupplierImportService(RadarDbContext db, RequestContext context, PageRequestFactory pages, IOptions<SupplierOptions> options, TimeProvider clock)
{
    private static readonly SortPolicy Sorting = new(["createdAt"], new SortOrder("createdAt", SortDirection.Desc));

    /// <summary>Applies the file and records the import.</summary>
    /// <param name="fileName">Name of the file.</param>
    /// <param name="contentType">Media type sent by the caller.</param>
    /// <param name="content">The bytes of the file.</param>
    /// <param name="requestedBy">Who uploads it.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<SupplierImportView> ImportAsync(string? fileName, string? contentType, byte[] content, string requestedBy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        var settings = options.Value;
        SupplierImportFile.Check(fileName, contentType, content.Length, settings);
        var rows = SupplierWorkbookReader.Read(content, settings.MaxImportRows);

        var tenantId = context.RequiredTenantId;
        var now = clock.GetUtcNow();
        var import = new SupplierImport
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            RequestedBy = Cut(requestedBy, 320),
            FileName = Cut(Path.GetFileName(fileName!), 260),
            TotalRows = rows.Count,
            CreatedAt = now,
        };

        var valid = new List<(SupplierRow Row, SupplierInput Input)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var validation = SupplierRules.Validate(row.Name, row.Type, row.Country, row.TaxId, row.TradeName, row.DocumentType, row.ThirdPartyType, row.Sector);
            if (validation.Input is not { } input)
            {
                foreach (var issue in validation.Issues)
                {
                    import.Errors.Add(Error(import, row.Number, issue.Field, issue.Code, issue.Message));
                }
            }
            else if (!seen.Add(input.Key))
            {
                import.Errors.Add(Error(import, row.Number, null, SupplierRowCodes.DuplicateInFile, "The same supplier appears earlier in the file; only the first row counts."));
            }
            else
            {
                valid.Add((row, input));
            }
        }

        var keys = valid.Select(item => item.Input.Key).ToList();
        var existing = (await db.Suppliers.Where(supplier => keys.Contains(supplier.SupplierKey)).ToListAsync(cancellationToken))
            .ToDictionary(supplier => supplier.SupplierKey, StringComparer.Ordinal);

        foreach (var (_, input) in valid)
        {
            if (!existing.TryGetValue(input.Key, out var supplier))
            {
                db.Suppliers.Add(new Supplier
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = tenantId,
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
                });
                import.CreatedCount++;
            }
            else if (supplier.Status == SupplierStatus.Active && supplier.Name == input.Name && supplier.SupplierType == input.Type && !ChangesInventory(supplier, input.Inventory))
            {
                import.SkippedCount++;
            }
            else
            {
                supplier.Name = input.Name;
                supplier.NormalizedName = input.NormalizedName;
                supplier.SupplierType = input.Type;
                supplier.TradeName = input.Inventory?.TradeName ?? supplier.TradeName;
                supplier.DocumentType = input.Inventory?.DocumentType ?? supplier.DocumentType;
                supplier.ThirdPartyType = input.Inventory?.ThirdPartyType ?? supplier.ThirdPartyType;
                supplier.Sector = input.Inventory?.Sector ?? supplier.Sector;
                supplier.Status = SupplierStatus.Active;
                supplier.UpdatedAt = now;
                import.UpdatedCount++;
            }
        }

        import.ErrorCount = import.Errors.Select(error => error.RowNumber).Distinct().Count();
        db.SupplierImports.Add(import);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (SqlErrors.IsUniqueViolation(exception))
        {
            throw new DomainException(RadarErrors.SupplierConflict, "Another request added the same suppliers at the same time; upload the file again.");
        }

        return View(import, withErrors: true);
    }

    /// <summary>Lists the imports of the tenant, newest first.</summary>
    public async Task<Page<SupplierImportView>> ListAsync(PageCriteria criteria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var request = pages.ToPageRequest(criteria, Sorting);
        var page = await db.SupplierImports.AsNoTracking()
            .ToPageAsync(request, new Dictionary<string, System.Linq.Expressions.Expression<Func<SupplierImport, object>>>(StringComparer.Ordinal) { ["createdAt"] = import => import.CreatedAt }, import => import.Id, cancellationToken);
        return page.Map(import => View(import, withErrors: false));
    }

    /// <summary>Returns an import with its rejected rows.</summary>
    public async Task<SupplierImportView> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var import = await db.SupplierImports.AsNoTracking().Include(candidate => candidate.Errors).SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            ?? throw new DomainException(RadarErrors.SupplierImportNotFound, $"Supplier import {id} not found.");
        return View(import, withErrors: true);
    }

    /// <summary>Who the import is recorded for: the portal user (email) or else the application.</summary>
    public async Task<string> ActorAsync(System.Security.Claims.ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (Guid.TryParse(user.FindFirst(PortalRoles.PortalUserClaim)?.Value, out var id))
        {
            var email = await db.PortalUsers.AsNoTracking().Where(portalUser => portalUser.Id == id).Select(portalUser => portalUser.Email).SingleOrDefaultAsync(cancellationToken);
            if (email is not null)
            {
                return email;
            }
        }

        return context.ApplicationCode ?? "unknown";
    }

    private static SupplierImportView View(SupplierImport import, bool withErrors) => new(
        import.Id,
        import.FileName,
        import.RequestedBy,
        import.CreatedAt,
        import.TotalRows,
        import.CreatedCount,
        import.UpdatedCount,
        import.SkippedCount,
        import.ErrorCount,
        withErrors
            ? [.. import.Errors.OrderBy(error => error.RowNumber).ThenBy(error => error.Field, StringComparer.Ordinal).Select(error => new SupplierImportErrorView(error.RowNumber, error.Field, error.Code, error.Message))]
            : []);

    private static SupplierImportError Error(SupplierImport import, int row, string? field, string code, string message) => new()
    {
        Id = Guid.CreateVersion7(),
        TenantId = import.TenantId,
        SupplierImportId = import.Id,
        RowNumber = row,
        Field = field,
        Code = code,
        Message = Cut(message, 500),
    };

    // A file without the optional columns, or with empty cells, leaves the inventory data as it is.
    private static bool ChangesInventory(Supplier supplier, SupplierInventory? inventory) =>
        inventory is not null
        && ((inventory.TradeName is not null && inventory.TradeName != supplier.TradeName)
            || (inventory.DocumentType is not null && inventory.DocumentType != supplier.DocumentType)
            || (inventory.ThirdPartyType is not null && inventory.ThirdPartyType != supplier.ThirdPartyType)
            || (inventory.Sector is not null && inventory.Sector != supplier.Sector));

    private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];
}
