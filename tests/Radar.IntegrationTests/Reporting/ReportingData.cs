namespace Radar.IntegrationTests.Reporting;

/// <summary>The ids of one tenant seeded for the reporting views.</summary>
public sealed class ReportingData
{
    public required string Application { get; init; }
    public required Guid ApplicationId { get; init; }
    public required Guid TenantId { get; init; }
    public required string LinkedUserEmail { get; init; }
    public required Guid LinkedUserId { get; init; }
    public required string SearcherEmail { get; init; }
    public required Guid SearcherId { get; init; }
    public required Guid Company { get; init; }
    public required Guid Person { get; init; }
    public required Guid CompanyCut { get; init; }
    public required Guid UserScreening { get; init; }
    public required Guid IntegrationScreening { get; init; }
    public required Guid MonitoringScreening { get; init; }
    public required Guid LooseScreening { get; init; }
    public required Guid FirstRun { get; init; }
    public required Guid Run { get; init; }
}
