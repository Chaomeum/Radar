using FvIntegrityAi.Chassis.Errors;
using FvIntegrityAi.Chassis.Pagination;
using FvIntegrityAi.Chassis.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Tenancy;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>Filters of the list of screenings.</summary>
/// <param name="ExternalReference">Only the screenings with this reference of the application.</param>
/// <param name="Status">Only the screenings in this state.</param>
/// <param name="SubjectName">Only the screenings whose subject name contains this text.</param>
/// <param name="SubjectType">Only the screenings of this kind of subject.</param>
/// <param name="RequestedBy">Only the screenings requested by someone whose email (or application) contains this text.</param>
/// <param name="RequestedFrom">Only the screenings requested at or after this instant.</param>
/// <param name="RequestedTo">Only the screenings requested before this instant.</param>
/// <param name="Origin">Only the screenings started this way (manual or automatic).</param>
public sealed record ScreeningFilter(
    string? ExternalReference,
    ScreeningStatus? Status,
    string? SubjectName = null,
    SubjectType? SubjectType = null,
    string? RequestedBy = null,
    DateTimeOffset? RequestedFrom = null,
    DateTimeOffset? RequestedTo = null,
    ScreeningOrigin? Origin = null);
