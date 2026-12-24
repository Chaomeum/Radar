using System.Linq.Expressions;
using FvIntegrityAi.Chassis.Errors;
using FvIntegrityAi.Chassis.Pagination;
using FvIntegrityAi.Chassis.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Notifications;
using Radar.Api.Tenancy;

namespace Radar.Api.Admin;

/// <summary>
/// The applications that call Radar and the tenants for which each one can act, as EY administers them while
/// there is no portal.
/// </summary>
public sealed partial class ApplicationAdministration(
    RadarDbContext db,
    RequestContext context,
    PageRequestFactory pages,
    TimeProvider clock,
    IOptions<WebhookOptions> webhookOptions,
    ILogger<ApplicationAdministration> logger)
{
    private static readonly SortPolicy Sorting = new(["code", "name", "createdAt"], new SortOrder("code", SortDirection.Asc));

    private static readonly Dictionary<string, Expression<Func<ClientApplication, object>>> SortMap = new(StringComparer.Ordinal)
    {
        ["code"] = application => application.Code,
        ["name"] = application => application.Name,
        ["createdAt"] = application => application.CreatedAt,
    };

    public async Task<Page<ApplicationAdminView>> ListAsync(PageCriteria criteria, bool? active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var request = pages.ToPageRequest(criteria, Sorting);
        var query = db.Applications.AsNoTracking();
        if (active is { } isActive)
        {
            query = query.Where(application => application.IsActive == isActive);
        }

        var page = await query.ToPageAsync(request, SortMap, application => application.Id, cancellationToken);
        var views = await ViewsAsync(page.Content, cancellationToken);
        return page.Map(application => views[application.Id]);
    }

    public async Task<ApplicationAdminView> GetAsync(string code, CancellationToken cancellationToken)
    {
        var application = await FindAsync(code, tracked: false, cancellationToken);
        return await ViewAsync(application, cancellationToken);
    }

    public async Task<ApplicationAdminView> CreateAsync(CreateApplicationRequest? request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw CommonExceptions.InvalidField("body", "Required: provide at least code and name.");
        }

        var now = clock.GetUtcNow();
        var application = new ClientApplication
        {
            Id = Guid.CreateVersion7(),
            Code = AdminRules.Code(request.Code, "code"),
            Name = AdminRules.Name(request.Name, "name"),
            Description = AdminRules.ApplicationDescription(request.Description),
            EntraAppId = AdminRules.EntraAppId(request.EntraAppId),
            WebhookUrl = await WebhookUrlAsync(request.WebhookUrl, cancellationToken),
            WebhookSecretRef = AdminRules.SecretRef(request.WebhookSecretRef),
            Color = ApplicationColors.Normalize(request.Color),
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Applications.Add(application);
        await SaveAsync(application.Code, precondition: false, cancellationToken);
        LogCreated(application.Code);
        return await ViewAsync(application, cancellationToken);
    }

    public async Task<ApplicationAdminView> UpdateAsync(string code, UpdateApplicationRequest? request, string? ifMatch, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw CommonExceptions.InvalidField("body", "Required: provide what changes.");
        }

        var application = await FindAsync(code, tracked: true, cancellationToken);
        var precondition = EntityTags.Check(ifMatch, application.RowVersion);
        if (request.IsActive == false && application.Id == context.ApplicationId)
        {
            throw CommonExceptions.InvalidField("isActive", "You cannot deactivate the application you are calling with.");
        }

        if (request.Name is not null)
        {
            application.Name = AdminRules.Name(request.Name, "name");
        }

        if (request.Description is not null)
        {
            application.Description = AdminRules.ApplicationDescription(request.Description);
        }

        if (request.EntraAppIdSpecified)
        {
            application.EntraAppId = AdminRules.EntraAppId(request.EntraAppId);
        }

        if (request.WebhookUrlSpecified)
        {
            application.WebhookUrl = await WebhookUrlAsync(request.WebhookUrl, cancellationToken);
        }

        if (request.WebhookSecretRefSpecified)
        {
            application.WebhookSecretRef = AdminRules.SecretRef(request.WebhookSecretRef);
        }

        if (request.ColorSpecified)
        {
            application.Color = ApplicationColors.Normalize(request.Color);
        }

        if (request.IsActive is { } isActive)
        {
            application.IsActive = isActive;
        }

        application.UpdatedAt = clock.GetUtcNow();
        await SaveAsync(application.Code, precondition, cancellationToken);
        LogUpdated(application.Code, application.IsActive);
        return await ViewAsync(application, cancellationToken);
    }

    /// <summary>The webhook URL, valid in form and resolving only to addresses Radar may call; DNS is checked again on every delivery.</summary>
    private async Task<string?> WebhookUrlAsync(string? value, CancellationToken cancellationToken)
    {
        var allowLocalReceivers = webhookOptions.Value.AllowLocalReceivers;
        var url = AdminRules.WebhookUrl(value, allowLocalReceivers);
        if (url is not null
            && !await WebhookUrls.EnsureResolvesToPublicAsync(new Uri(url), allowLocalReceivers, resolver: null, cancellationToken))
        {
            throw CommonExceptions.InvalidField("webhookUrl", "The host does not resolve or points to an address that is not public.");
        }

        return url;
    }

    /// <summary>Replaces the tenants for which the application can act; a tenant that does not exist is rejected.</summary>
    public async Task<ApplicationAdminView> ReplaceTenantsAsync(string code, LinkTenantsRequest? request, string? ifMatch, CancellationToken cancellationToken)
    {
        var codes = AdminRules.Codes(request?.Tenants, "tenants");
        var application = await FindAsync(code, tracked: true, cancellationToken);
        var precondition = EntityTags.Check(ifMatch, application.RowVersion);

        var tenants = await db.Tenants.AsNoTracking()
            .Where(tenant => codes.Contains(tenant.Code))
            .Select(tenant => new { tenant.Id, tenant.Code })
            .ToListAsync(cancellationToken);
        var unknown = codes.Where(wanted => !tenants.Any(tenant => string.Equals(tenant.Code, wanted, StringComparison.OrdinalIgnoreCase))).ToList();
        if (unknown.Count > 0)
        {
            throw new DomainException(RadarErrors.TenantNotFound, $"Tenants not found: {string.Join(", ", unknown)}.");
        }

        var now = clock.GetUtcNow();
        var wantedIds = tenants.Select(tenant => tenant.Id).ToHashSet();
        var current = await db.ApplicationTenants
            .Where(link => link.ApplicationId == application.Id)
            .ToListAsync(cancellationToken);
        db.ApplicationTenants.RemoveRange(current.Where(link => !wantedIds.Contains(link.TenantId)));
        foreach (var tenantId in wantedIds.Where(id => current.All(link => link.TenantId != id)))
        {
            db.ApplicationTenants.Add(new ApplicationTenant { ApplicationId = application.Id, TenantId = tenantId, LinkedAt = now });
        }

        application.UpdatedAt = now;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw EntityTags.Stale(precondition);
        }
        catch (DbUpdateException exception) when (SqlErrors.IsUniqueViolation(exception))
        {
            throw new DomainException(RadarErrors.CodeConflict, "Another request changed the application's tenants at the same time; try again.");
        }

        LogTenantsReplaced(application.Code, wantedIds.Count);
        return await ViewAsync(application, cancellationToken);
    }

    private async Task SaveAsync(string code, bool precondition, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw EntityTags.Stale(precondition);
        }
        catch (DbUpdateException exception) when (SqlErrors.IsUniqueViolation(exception))
        {
            throw new DomainException(RadarErrors.CodeConflict, $"Another application with code '{code}' or that entraAppId already exists.");
        }
    }

    private async Task<ClientApplication> FindAsync(string code, bool tracked, CancellationToken cancellationToken)
    {
        var wanted = code?.Trim() ?? string.Empty;
        var query = tracked ? db.Applications : db.Applications.AsNoTracking();
        return await query.SingleOrDefaultAsync(application => application.Code == wanted, cancellationToken)
            ?? throw new DomainException(RadarErrors.ApplicationNotFound, $"Application '{wanted}' does not exist.");
    }

    private async Task<ApplicationAdminView> ViewAsync(ClientApplication application, CancellationToken cancellationToken)
    {
        var views = await ViewsAsync([application], cancellationToken);
        return views[application.Id];
    }

    private async Task<Dictionary<Guid, ApplicationAdminView>> ViewsAsync(IReadOnlyCollection<ClientApplication> applications, CancellationToken cancellationToken)
    {
        var ids = applications.Select(application => application.Id).ToList();
        var links = await (
                from link in db.ApplicationTenants.AsNoTracking()
                join tenant in db.Tenants.AsNoTracking() on link.TenantId equals tenant.Id
                where ids.Contains(link.ApplicationId)
                select new { link.ApplicationId, link.TenantId, tenant.Code, tenant.Name, tenant.IsActive })
            .ToListAsync(cancellationToken);
        var sources = await (
                from selection in db.TenantSources.AsNoTracking()
                join source in db.Sources.AsNoTracking() on selection.SourceId equals source.Id
                where ids.Contains(selection.ApplicationId)
                select new { selection.ApplicationId, selection.TenantId, source.Code })
            .ToListAsync(cancellationToken);

        return applications.ToDictionary(
            application => application.Id,
            application => new ApplicationAdminView(
                application.Id,
                application.Code,
                application.Name,
                application.EntraAppId,
                application.WebhookUrl,
                application.WebhookSecretRef,
                application.IsActive,
                [
                    .. links
                        .Where(row => row.ApplicationId == application.Id)
                        .OrderBy(row => row.Code, StringComparer.Ordinal)
                        .Select(row => new LinkedTenantView(
                            row.Code,
                            row.Name,
                            row.IsActive,
                            [.. sources.Where(s => s.ApplicationId == application.Id && s.TenantId == row.TenantId).Select(s => s.Code).Order(StringComparer.Ordinal)])),
                ],
                application.CreatedAt,
                application.UpdatedAt,
                EntityTags.Version(application.RowVersion),
                application.Description,
                application.Color));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Created application {ApplicationCode}")]
    private partial void LogCreated(string applicationCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "Updated application {ApplicationCode} (active: {IsActive})")]
    private partial void LogUpdated(string applicationCode, bool isActive);

    [LoggerMessage(Level = LogLevel.Information, Message = "Application {ApplicationCode} now acts for {Count} tenant(s)")]
    private partial void LogTenantsReplaced(string applicationCode, int count);
}
