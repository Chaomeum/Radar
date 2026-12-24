using System.Linq.Expressions;
using FvIntegrityAi.Chassis.Errors;
using FvIntegrityAi.Chassis.Pagination;
using FvIntegrityAi.Chassis.Persistence;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Infrastructure.Persistence;

namespace Radar.Api.Admin;

/// <summary>
/// The tenants of Radar, as EY administers them while there is no portal. A new tenant starts without sources:
/// it chooses them with <c>PUT /api/v1/tenant/sources</c>.
/// </summary>
public sealed partial class TenantAdministration(RadarDbContext db, PageRequestFactory pages, TimeProvider clock, ILogger<TenantAdministration> logger)
{
    private static readonly SortPolicy Sorting = new(["code", "name", "createdAt"], new SortOrder("code", SortDirection.Asc));

    private static readonly Dictionary<string, Expression<Func<Tenant, object>>> SortMap = new(StringComparer.Ordinal)
    {
        ["code"] = tenant => tenant.Code,
        ["name"] = tenant => tenant.Name,
        ["createdAt"] = tenant => tenant.CreatedAt,
    };

    public async Task<Page<TenantAdminView>> ListAsync(PageCriteria criteria, bool? active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var request = pages.ToPageRequest(criteria, Sorting);
        var query = db.Tenants.AsNoTracking();
        if (active is { } isActive)
        {
            query = query.Where(tenant => tenant.IsActive == isActive);
        }

        var page = await query.ToPageAsync(request, SortMap, tenant => tenant.Id, cancellationToken);
        var views = await ViewsAsync(page.Content, cancellationToken);
        return page.Map(tenant => views[tenant.Id]);
    }

    public async Task<TenantAdminView> GetAsync(string code, CancellationToken cancellationToken)
    {
        var tenant = await FindAsync(code, tracked: false, cancellationToken);
        return await ViewAsync(tenant, cancellationToken);
    }

    public async Task<TenantAdminView> CreateAsync(CreateTenantRequest? request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw CommonExceptions.InvalidField("body", "Required: provide code and name.");
        }

        var now = clock.GetUtcNow();
        var tenant = new Tenant
        {
            Id = Guid.CreateVersion7(),
            Code = AdminRules.Code(request.Code, "code"),
            Name = AdminRules.Name(request.Name, "name"),
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Tenants.Add(tenant);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (SqlErrors.IsUniqueViolation(exception))
        {
            throw new DomainException(RadarErrors.CodeConflict, $"A tenant with code '{tenant.Code}' already exists.");
        }

        LogCreated(tenant.Code);
        return await ViewAsync(tenant, cancellationToken);
    }

    public async Task<TenantAdminView> UpdateAsync(string code, UpdateTenantRequest? request, string? ifMatch, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw CommonExceptions.InvalidField("body", "Required: provide what changes (name or isActive).");
        }

        var tenant = await FindAsync(code, tracked: true, cancellationToken);
        var precondition = EntityTags.Check(ifMatch, tenant.RowVersion);
        if (request.Name is not null)
        {
            tenant.Name = AdminRules.Name(request.Name, "name");
        }

        if (request.IsActive is { } isActive)
        {
            tenant.IsActive = isActive;
        }

        tenant.UpdatedAt = clock.GetUtcNow();
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw EntityTags.Stale(precondition);
        }

        LogUpdated(tenant.Code, tenant.IsActive);
        return await ViewAsync(tenant, cancellationToken);
    }

    private async Task<Tenant> FindAsync(string code, bool tracked, CancellationToken cancellationToken)
    {
        var wanted = code?.Trim() ?? string.Empty;
        var query = tracked ? db.Tenants : db.Tenants.AsNoTracking();
        return await query.SingleOrDefaultAsync(tenant => tenant.Code == wanted, cancellationToken)
            ?? throw new DomainException(RadarErrors.TenantNotFound, $"Tenant '{wanted}' does not exist.");
    }

    private async Task<TenantAdminView> ViewAsync(Tenant tenant, CancellationToken cancellationToken)
    {
        var views = await ViewsAsync([tenant], cancellationToken);
        return views[tenant.Id];
    }

    private async Task<Dictionary<Guid, TenantAdminView>> ViewsAsync(IReadOnlyCollection<Tenant> tenants, CancellationToken cancellationToken)
    {
        var ids = tenants.Select(tenant => tenant.Id).ToList();
        var applications = await (
                from link in db.ApplicationTenants.AsNoTracking()
                join application in db.Applications.AsNoTracking() on link.ApplicationId equals application.Id
                where ids.Contains(link.TenantId)
                select new { link.TenantId, application.Code })
            .ToListAsync(cancellationToken);
        var codes = tenants.Select(tenant => tenant.Code).ToList();
        var logos = await db.TenantLogos.AsNoTracking()
            .Where(logo => codes.Contains(logo.TenantCode))
            .Select(logo => new { logo.TenantCode, logo.ContentHash })
            .ToDictionaryAsync(logo => logo.TenantCode, logo => logo.ContentHash, StringComparer.OrdinalIgnoreCase, cancellationToken);

        return tenants.ToDictionary(
            tenant => tenant.Id,
            tenant => new TenantAdminView(
                tenant.Id,
                tenant.Code,
                tenant.Name,
                tenant.IsActive,
                [.. applications.Where(row => row.TenantId == tenant.Id).Select(row => row.Code).Order(StringComparer.Ordinal)],
                tenant.CreatedAt,
                tenant.UpdatedAt,
                EntityTags.Version(tenant.RowVersion),
                logos.GetValueOrDefault(tenant.Code)));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Created tenant {TenantCode}")]
    private partial void LogCreated(string tenantCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "Updated tenant {TenantCode} (active: {IsActive})")]
    private partial void LogUpdated(string tenantCode, bool isActive);
}
