using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Contracts;

namespace Radar.Api.Admin;

/// <summary>A row of the history of executions: who asked, for which tenant and how the screening went.</summary>
/// <param name="Id">Screening id.</param>
/// <param name="Status">Screening status.</param>
/// <param name="ApplicationCode">Code of the application that requested it.</param>
/// <param name="ApplicationName">Application name.</param>
/// <param name="TenantCode">Code of the tenant the search was run for.</param>
/// <param name="TenantName">Tenant name.</param>
/// <param name="SubjectName">Name of the subject searched.</param>
/// <param name="SubjectType">Person or company.</param>
/// <param name="Country">Subject's country.</param>
/// <param name="ExternalReference">Opaque reference sent by the application.</param>
/// <param name="Sources">Sources queried.</param>
/// <param name="Completed">Sources that responded.</param>
/// <param name="Failed">Sources that failed or timed out.</param>
/// <param name="Skipped">Sources skipped for lack of a required value.</param>
/// <param name="FromCache">Sources whose result was reused.</param>
/// <param name="RequestedAt">When it was requested.</param>
/// <param name="CompletedAt">When it finished, if it did.</param>
public sealed record ExecutionView(
    Guid Id,
    ScreeningStatus Status,
    string ApplicationCode,
    string ApplicationName,
    string TenantCode,
    string TenantName,
    string? SubjectName,
    SubjectType? SubjectType,
    string? Country,
    string? ExternalReference,
    int Sources,
    int Completed,
    int Failed,
    int Skipped,
    int FromCache,
    DateTimeOffset RequestedAt,
    DateTimeOffset? CompletedAt);
