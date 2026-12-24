using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Monitoring;
using Radar.Api.Tenancy;
using Radar.IntegrationTests.Infrastructure;

namespace Radar.IntegrationTests.Monitoring;

/// <summary>Helpers shared by the monitoring tests: suppliers, schedulers and the completion of screenings that Kafka would do.</summary>
public static class MonitoringTestData
{
    /// <summary>A scheduler like the one another API instance would run.</summary>
    public static MonitoringScheduler NewScheduler(RadarFixture fixture, MonitoringOptions? options = null) =>
        NewScheduler(fixture.Factory.Services, options ?? new MonitoringOptions());

    /// <summary>A scheduler over the services of a host configured apart (its options must match those of the host).</summary>
    public static MonitoringScheduler NewScheduler(IServiceProvider services, MonitoringOptions options) =>
        new(services.GetRequiredService<IServiceScopeFactory>(), Options.Create(options), new MonitoringLaunchSignal(), TimeProvider.System, NullLogger<MonitoringScheduler>.Instance);

    /// <summary>Creates suppliers through the API and returns their ids.</summary>
    public static async Task<List<Guid>> CreateSuppliersAsync(HttpClient client, string application, string tenant, int count)
    {
        var ids = new List<Guid>();
        for (var i = 0; i < count; i++)
        {
            using var response = await client.SendAsync(SupplierRequests.Json(HttpMethod.Post, application, tenant, "/api/v1/suppliers", new { name = $"Supplier {i} SAC", type = "Company", country = "PE", taxId = $"2010007{i:D4}1" }));
            response.EnsureSuccessStatusCode();
            ids.Add((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
        }

        return ids;
    }

    /// <summary>Enables the monitoring of a client through the API.</summary>
    public static async Task EnableAsync(HttpClient client, string application, string tenant, bool notifyOnlyOnChanges)
    {
        using var response = await client.SendAsync(SupplierRequests.Json(HttpMethod.Put, application, tenant, "/api/v1/monitoring/settings", new { enabled = true, frequency = "Daily", timeOfDay = "03:00", timeZone = "UTC", notifyOnlyOnChanges }));
        response.EnsureSuccessStatusCode();
    }

    /// <summary>Gets the id of a tenant by its code.</summary>
    public static Task<Guid> TenantIdAsync(RadarFixture fixture, string tenant) =>
        fixture.ScalarAsync<Guid>("SELECT id FROM radar.tenants WHERE code = @code", ("@code", tenant));

    /// <summary>Runs a statement and returns the rows it touched.</summary>
    public static Task<int> ExecuteAsync(RadarFixture fixture, string sql, params (string Name, object Value)[] parameters) =>
        fixture.ScalarAsync<int>(sql + "; SELECT @@ROWCOUNT", parameters);

    /// <summary>Ends every pending screening of a client, as the pipeline would, answering with the findings of its supplier.</summary>
    public static async Task CompletePendingAsync(RadarFixture fixture, Guid tenantId, Func<string, string[]> findingsOf)
    {
        await using var db = new RadarDbContext(new DbContextOptionsBuilder<RadarDbContext>().UseSqlServer(fixture.ConnectionString).Options, new RequestContext());
        var screenings = await db.ScreeningRequests.IgnoreQueryFilters()
            .Where(screening => screening.TenantId == tenantId && (screening.Status == ScreeningStatus.Pending || screening.Status == ScreeningStatus.Running))
            .ToListAsync();
        foreach (var screening in screenings)
        {
            var name = await db.ScreeningSubjects.IgnoreQueryFilters().Where(link => link.ScreeningRequestId == screening.Id).Select(link => link.Subject!.FullName).SingleAsync();
            var searches = await db.SourceSearches.IgnoreQueryFilters().Where(search => search.ScreeningRequestId == screening.Id).ToListAsync();
            foreach (var search in searches)
            {
                var resultId = search.SourceResultId ?? Guid.CreateVersion7();
                var findings = findingsOf(name);
                var result = new SourceResult
                {
                    Id = resultId,
                    TenantId = tenantId,
                    SubjectId = search.SubjectId,
                    SourceId = search.SourceId,
                    SourceSearchId = search.Id,
                    HasMatches = findings.Length > 0,
                    MatchCount = findings.Length,
                    Payload = "{}",
                    RetrievedAt = DateTimeOffset.UtcNow,
                    ExpiresAt = DateTimeOffset.UtcNow.AddDays(30),
                };
                for (var i = 0; i < findings.Length; i++)
                {
                    result.Findings.Add(new Finding
                    {
                        Id = Guid.CreateVersion7(),
                        TenantId = tenantId,
                        SourceId = search.SourceId,
                        Ordinal = i,
                        FindingType = "Sanction",
                        Severity = "High",
                        MatchedName = name,
                        Description = findings[i],
                    });
                }

                db.SourceResults.Add(result);
                search.SourceResultId = resultId;
                search.Status = SearchStatus.Completed;
            }

            screening.Status = ScreeningStatus.Completed;
            foreach (var supplier in await db.Suppliers.IgnoreQueryFilters().Where(supplier => supplier.LastScreeningId == screening.Id).ToListAsync())
            {
                supplier.LastScreeningStatus = ScreeningStatus.Completed;
            }
        }

        await db.SaveChangesAsync();
    }
}
