using System.Linq.Expressions;
using FvIntegrityAi.Chassis.Errors;
using FvIntegrityAi.Chassis.Pagination;
using FvIntegrityAi.Chassis.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Monitoring;
using Radar.Api.Domain.Suppliers;
using Radar.Api.Email;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Tenancy;

namespace Radar.Api.Monitoring;

/// <summary>
/// The monitoring schedules of the current tenant: create, read, replace and delete them, validate their scope and compute when each is due next.
/// <c>/monitoring/settings</c> (API v1) is served by the default schedule of the tenant, see <see cref="MonitoringSettingsService"/>.
/// </summary>
public sealed class MonitoringScheduleService(RadarDbContext db, RequestContext context, TimeProvider clock, IOptions<EmailOptions> email, IOptions<MonitoringOptions> options, PageRequestFactory pages)
{
    /// <summary>Name of the schedule that the single settings of API v1 become.</summary>
    public const string DefaultName = "General";

    private const int MaxName = 80;
    private const string DefaultTime = "09:00";
    private const string DefaultZone = "UTC";

    private static readonly SortPolicy Sorting = new(["name", "nextRunAt", "lastRunAt"], new SortOrder("name", SortDirection.Asc));

    private static readonly Dictionary<string, Expression<Func<MonitoringPlan, object>>> SortMap = new(StringComparer.Ordinal)
    {
        ["name"] = plan => plan.Name,
        ["nextRunAt"] = plan => plan.NextRunAt!,
        ["lastRunAt"] = plan => plan.LastRunAt!,
    };

    /// <summary>Lists the schedules.</summary>
    /// <param name="criteria">Page, size and sort (name, nextRunAt, lastRunAt).</param>
    /// <param name="query">Text contained in the name.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<Page<MonitoringScheduleView>> ListAsync(PageCriteria criteria, string? query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var request = pages.ToPageRequest(criteria, Sorting);
        var plans = db.MonitoringPlans.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query))
        {
            var text = query.Trim();
            plans = plans.Where(plan => plan.Name.Contains(text));
        }

        var page = await plans.ToPageAsync(request, SortMap, plan => plan.Id, cancellationToken);
        var counts = new Dictionary<Guid, int>();
        foreach (var plan in page.Content)
        {
            counts[plan.Id] = await CountAsync(MonitoringScope.Of(plan), cancellationToken);
        }

        return page.Map(plan => View(plan, counts[plan.Id]));
    }

    /// <summary>Returns a schedule.</summary>
    /// <param name="id">Id of the schedule.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<MonitoringScheduleView> GetAsync(Guid id, CancellationToken cancellationToken) =>
        await ViewAsync(await db.MonitoringPlans.AsNoTracking().SingleOrDefaultAsync(plan => plan.Id == id, cancellationToken) ?? throw NotFound(id), cancellationToken);

    /// <summary>Creates a schedule; the address of the caller is the recipient unless the request names others.</summary>
    /// <param name="request">The schedule.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public Task<MonitoringScheduleView> CreateAsync(MonitoringScheduleRequest? request, CancellationToken cancellationToken) =>
        CreateAsync(request, false, prefillCaller: true, cancellationToken);

    /// <summary>Replaces a schedule.</summary>
    /// <param name="id">Id of the schedule.</param>
    /// <param name="request">The schedule.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<MonitoringScheduleView> ReplaceAsync(Guid id, MonitoringScheduleRequest? request, CancellationToken cancellationToken)
    {
        var plan = await db.MonitoringPlans.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken) ?? throw NotFound(id);
        return await SaveAsync(plan, request, creating: false, prefillCaller: false, cancellationToken);
    }

    /// <summary>Deletes a schedule (soft delete); its runs keep their <c>schedule_id</c> and the snapshot they stored.</summary>
    /// <param name="id">Id of the schedule.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <exception cref="DomainException">The schedule does not exist, or one of its runs is still open.</exception>
    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var plan = await db.MonitoringPlans.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken) ?? throw NotFound(id);
        if (await db.MonitoringRuns.AnyAsync(run => run.ScheduleId == id && (run.Status == MonitoringRunStatus.Starting || run.Status == MonitoringRunStatus.Running), cancellationToken))
        {
            throw new DomainException(RadarErrors.MonitoringRunInProgress, "A run of this schedule is still in progress.");
        }

        var now = clock.GetUtcNow();
        plan.DeletedAt = now;
        plan.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>How many active suppliers a scope selects today.</summary>
    /// <param name="scope">The scope; null or <c>All</c> for the whole portfolio.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<MonitoringScopePreview> PreviewAsync(MonitoringScope? scope, CancellationToken cancellationToken)
    {
        var normalized = NormalizeScope(scope) ?? MonitoringScope.Everything;
        return new MonitoringScopePreview(await CountAsync(normalized, cancellationToken), normalized.Describe());
    }

    /// <summary>The schedule that <c>/monitoring/settings</c> reads, if the tenant has any.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<MonitoringScheduleView?> GetDefaultAsync(CancellationToken cancellationToken)
    {
        var plan = await db.MonitoringPlans.AsNoTracking().Where(candidate => candidate.IsDefault).SingleOrDefaultAsync(cancellationToken);
        return plan is null ? null : await ViewAsync(plan, cancellationToken);
    }

    /// <summary>Saves the single settings of API v1 in the default schedule, creating it ("General") the first time.</summary>
    /// <param name="request">The settings, as a schedule without name or scope.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<MonitoringScheduleView> PutDefaultAsync(MonitoringScheduleRequest? request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var plan = await db.MonitoringPlans.Where(candidate => candidate.IsDefault).SingleOrDefaultAsync(cancellationToken)
            ?? await db.MonitoringPlans.Where(candidate => candidate.Name == DefaultName).SingleOrDefaultAsync(cancellationToken);
        if (plan is null)
        {
            return await CreateAsync(request with { Name = DefaultName }, true, prefillCaller: false, cancellationToken);
        }

        plan.IsDefault = true;
        return await SaveAsync(plan, request with { Name = plan.Name }, creating: false, prefillCaller: false, cancellationToken);
    }

    /// <summary>Why the email of a schedule is or is not sent.</summary>
    /// <param name="recipients">Addresses of the schedule.</param>
    /// <param name="notifyClientUsers">Whether the Client users are also emailed.</param>
    /// <returns>The status code and the environment variables that are missing.</returns>
    public (string Status, IReadOnlyList<string> Missing) EmailDiagnosis(IReadOnlyList<string> recipients, bool notifyClientUsers)
    {
        ArgumentNullException.ThrowIfNull(recipients);
        var status = email.Value.Describe();
        var code = status.Issue == EmailConfigurationIssue.Ready && recipients.Count == 0 && !notifyClientUsers ? "NoRecipients" : status.Issue.ToString();
        return (code, status.MissingSettings);
    }

    private async Task<MonitoringScheduleView> CreateAsync(MonitoringScheduleRequest? request, bool isDefault, bool prefillCaller, CancellationToken cancellationToken)
    {
        if (await db.MonitoringPlans.CountAsync(cancellationToken) >= Math.Max(1, options.Value.MaxSchedulesPerTenant))
        {
            throw new DomainException(RadarErrors.ScheduleLimitReached, $"A client can have up to {options.Value.MaxSchedulesPerTenant} monitoring schedules.");
        }

        var now = clock.GetUtcNow();
        var plan = new MonitoringPlan
        {
            Id = Guid.CreateVersion7(),
            TenantId = context.RequiredTenantId,
            Name = string.Empty,
            TimeOfDay = DefaultTime,
            TimeZone = DefaultZone,
            IsDefault = isDefault,
            IsEnabled = true,
            Frequency = MonitoringFrequency.Weekly,
            DayOfWeek = (int)DayOfWeek.Monday,
            DayOfMonth = 1,
            CreatedAt = now,
        };
        return await SaveAsync(plan, request, creating: true, prefillCaller, cancellationToken);
    }

    private async Task<MonitoringScheduleView> SaveAsync(MonitoringPlan plan, MonitoringScheduleRequest? request, bool creating, bool prefillCaller, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw CommonExceptions.InvalidField("body", "The body is required.");
        }

        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > MaxName)
        {
            throw CommonExceptions.InvalidField("name", $"It is required and can have up to {MaxName} characters.");
        }

        var frequency = request.Frequency ?? (creating ? MonitoringFrequency.Weekly : plan.Frequency);
        var time = request.TimeOfDay ?? (creating ? DefaultTime : plan.TimeOfDay);
        if (!MonitoringSchedule.TryParseTime(time, out var timeOfDay))
        {
            throw CommonExceptions.InvalidField("timeOfDay", "It must be a time of the day as HH:mm, for example 09:30.");
        }

        var zoneId = string.IsNullOrWhiteSpace(request.TimeZone) ? (creating ? DefaultZone : plan.TimeZone) : request.TimeZone.Trim();
        TimeZoneInfo zone;
        try
        {
            zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        }
        catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            throw CommonExceptions.InvalidField("timeZone", "It must be an IANA time zone id, for example America/Lima.");
        }

        var dayOfWeek = request.DayOfWeek ?? (creating ? (int)DayOfWeek.Monday : plan.DayOfWeek);
        if (dayOfWeek is < 0 or > 6)
        {
            throw CommonExceptions.InvalidField("dayOfWeek", "It must be between 0 (Sunday) and 6 (Saturday).");
        }

        var dayOfMonth = request.DayOfMonth ?? (creating ? 1 : plan.DayOfMonth);
        if (dayOfMonth is < 1 or > 31)
        {
            throw CommonExceptions.InvalidField("dayOfMonth", "It must be between 1 and 31.");
        }

        var recipients = request.NotifyEmails is null ? null : EmailAddresses.Validate(request.NotifyEmails, email.Value.MaxRecipients);
        var scope = NormalizeScope(request.Scope);
        if (await db.MonitoringPlans.AnyAsync(candidate => candidate.Id != plan.Id && candidate.Name == name, cancellationToken))
        {
            throw NameTaken(name);
        }

        var now = clock.GetUtcNow();
        var enabled = request.Enabled ?? (creating || plan.IsEnabled);
        var scheduleChanged = creating
            || plan.Frequency != frequency || plan.TimeOfDay != time || plan.TimeZone != zoneId
            || plan.DayOfWeek != dayOfWeek || plan.DayOfMonth != dayOfMonth || plan.ApplicationId != context.RequiredApplicationId;

        plan.Name = name;
        plan.ApplicationId = context.RequiredApplicationId;
        plan.IsEnabled = enabled;
        plan.Frequency = frequency;
        plan.TimeOfDay = time;
        plan.TimeZone = zoneId;
        plan.DayOfWeek = dayOfWeek;
        plan.DayOfMonth = dayOfMonth;
        plan.NotifyOnlyOnChanges = request.NotifyOnlyOnChanges ?? (!creating && plan.NotifyOnlyOnChanges);
        if (recipients is null && creating && prefillCaller && context.Actor is { } actor && actor.Contains('@', StringComparison.Ordinal))
        {
            recipients = EmailAddresses.Validate([actor], email.Value.MaxRecipients);
        }

        if (recipients is not null)
        {
            plan.NotifyEmails = recipients.Count == 0 ? null : string.Join(EmailAddresses.Separator, recipients);
        }

        if (request.NotifyClientUsers is { } notifyClients)
        {
            plan.NotifyClientUsers = notifyClients;
        }

        if (scope is not null)
        {
            plan.ScopeAll = scope.All;
            plan.ScopeFilter = scope.ToJson();
        }

        plan.UpdatedAt = now;
        if (!enabled)
        {
            plan.NextRunAt = null;
        }
        else if (scheduleChanged || plan.NextRunAt is null)
        {
            plan.NextRunAt = MonitoringSchedule.Next(frequency, zone, timeOfDay, (DayOfWeek)dayOfWeek, dayOfMonth, now);
        }

        if (creating)
        {
            db.MonitoringPlans.Add(plan);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            if (await NameExistsAfterFailureAsync(plan, name, cancellationToken))
            {
                throw NameTaken(name);
            }

            throw;
        }

        return await ViewAsync(plan, cancellationToken);
    }

    private async Task<bool> NameExistsAfterFailureAsync(MonitoringPlan plan, string name, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        return await db.MonitoringPlans.AsNoTracking().AnyAsync(candidate => candidate.Id != plan.Id && candidate.Name == name, cancellationToken);
    }

    /// <summary>Validates and canonicalises the filters; null when the caller sent none.</summary>
    private static MonitoringScope? NormalizeScope(MonitoringScope? scope)
    {
        if (scope is null)
        {
            return null;
        }

        if (scope.All)
        {
            return MonitoringScope.Everything;
        }

        var normalized = new MonitoringScope(
            false,
            Canonical("scope.thirdPartyTypes", scope.ThirdPartyTypes, Suppliers.ThirdPartyTypes.Parse),
            Canonical("scope.sectors", scope.Sectors, Suppliers.ThirdPartySectors.Parse),
            Canonical("scope.countries", scope.Countries, Screening.CountryResolver.Resolve),
            Canonical("scope.riskLevels", scope.RiskLevels, value => ParseEnum<Domain.Screening.RiskLevel>(value)),
            Canonical("scope.personTypes", scope.PersonTypes, value => ParseEnum<Radar.Contracts.SubjectType>(value)));
        return normalized.HasFilters
            ? normalized
            : throw CommonExceptions.InvalidField("scope", "Choose at least one filter, or set all to true for every supplier.");
    }

    private static string? ParseEnum<T>(string value)
        where T : struct, Enum =>
        Enum.TryParse<T>(value.Trim(), ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) ? parsed.ToString() : null;

    private static List<string>? Canonical(string field, IReadOnlyList<string>? values, Func<string, string?> parse)
    {
        if (values is null or { Count: 0 })
        {
            return null;
        }

        if (values.Count > 250)
        {
            throw CommonExceptions.InvalidField(field, "It can have up to 250 values.");
        }

        var result = new List<string>();
        foreach (var value in values)
        {
            var parsed = string.IsNullOrWhiteSpace(value) ? null : parse(value);
            result.Add(parsed ?? throw CommonExceptions.InvalidField(field, $"'{value}' is not a valid value."));
        }

        return [.. result.Distinct(StringComparer.Ordinal)];
    }

    private async Task<int> CountAsync(MonitoringScope scope, CancellationToken cancellationToken) =>
        await scope.Apply(db.Suppliers.AsNoTracking().Where(supplier => supplier.Status == SupplierStatus.Active)).CountAsync(cancellationToken);

    private async Task<MonitoringScheduleView> ViewAsync(MonitoringPlan plan, CancellationToken cancellationToken) =>
        View(plan, await CountAsync(MonitoringScope.Of(plan), cancellationToken));

    private MonitoringScheduleView View(MonitoringPlan plan, int suppliersInScope)
    {
        var scope = MonitoringScope.Of(plan);
        var recipients = EmailAddresses.Split(plan.NotifyEmails);
        var (status, missing) = EmailDiagnosis(recipients, plan.NotifyClientUsers);
        return new MonitoringScheduleView(
            plan.Id,
            plan.Name,
            plan.IsDefault,
            plan.IsEnabled,
            plan.Frequency,
            plan.TimeOfDay,
            plan.TimeZone,
            plan.DayOfWeek,
            plan.DayOfMonth,
            plan.NotifyOnlyOnChanges,
            recipients,
            plan.NotifyClientUsers,
            scope,
            scope.Describe(),
            suppliersInScope,
            email.Value.IsConfigured,
            status,
            missing,
            plan.NextRunAt,
            plan.LastRunAt,
            plan.CreatedAt,
            plan.UpdatedAt);
    }

    private static DomainException NotFound(Guid id) => new(RadarErrors.ScheduleNotFound, $"Monitoring schedule {id} not found.");

    private static DomainException NameTaken(string name) => new(RadarErrors.ScheduleNameTaken, $"The client already has a schedule named '{name}'.");
}
