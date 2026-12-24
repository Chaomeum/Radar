using FvIntegrityAi.Chassis.Errors;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Monitoring;
using Radar.Api.Email;

namespace Radar.Api.Monitoring;

/// <summary>
/// The single monitoring settings of API v1. They are the default schedule ("General") of the tenant, so reading or writing them keeps working
/// next to the schedules of <see cref="MonitoringScheduleService"/>.
/// </summary>
public sealed class MonitoringSettingsService(MonitoringScheduleService schedules, IOptions<EmailOptions> email)
{
    private const string DefaultTime = "09:00";
    private const string DefaultZone = "UTC";

    /// <summary>The settings; a disabled weekly schedule while the client never saved any.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<MonitoringSettingsView> GetAsync(CancellationToken cancellationToken)
    {
        if (await schedules.GetDefaultAsync(cancellationToken) is { } schedule)
        {
            return View(schedule);
        }

        var (status, missing) = schedules.EmailDiagnosis([], false);
        return new MonitoringSettingsView(false, MonitoringFrequency.Weekly, DefaultTime, DefaultZone, (int)DayOfWeek.Monday, 1, false, [], false, email.Value.IsConfigured, null, null, null, status, missing);
    }

    /// <summary>Replaces the settings. The next run is recomputed when the schedule changes or monitoring is turned on.</summary>
    /// <param name="request">The settings.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<MonitoringSettingsView> PutAsync(MonitoringSettingsRequest? request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw CommonExceptions.InvalidField("body", "The body is required.");
        }

        var schedule = await schedules.PutDefaultAsync(
            new MonitoringScheduleRequest(
                null,
                request.Enabled,
                request.Frequency ?? MonitoringFrequency.Weekly,
                request.TimeOfDay ?? DefaultTime,
                request.TimeZone,
                request.DayOfWeek,
                request.DayOfMonth,
                request.NotifyOnlyOnChanges,
                request.NotifyEmails,
                request.NotifyClientUsers),
            cancellationToken);
        return View(schedule);
    }

    private static MonitoringSettingsView View(MonitoringScheduleView schedule) => new(
        schedule.Enabled,
        schedule.Frequency,
        schedule.TimeOfDay,
        schedule.TimeZone,
        schedule.DayOfWeek,
        schedule.DayOfMonth,
        schedule.NotifyOnlyOnChanges,
        schedule.NotifyEmails,
        schedule.NotifyClientUsers,
        schedule.EmailEnabled,
        schedule.NextRunAt,
        schedule.LastRunAt,
        schedule.UpdatedAt,
        schedule.EmailStatus,
        schedule.EmailMissingSettings);
}
