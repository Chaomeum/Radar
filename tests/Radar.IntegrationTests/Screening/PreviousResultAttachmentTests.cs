using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Results;
using Radar.Api.Screening;
using Radar.Api.Tenancy;
using Radar.Contracts;
using Radar.IntegrationTests.Infrastructure;
using Radar.IntegrationTests.Support;

namespace Radar.IntegrationTests.Screening;

/// <summary>
/// ADR 0012, point 4: with <c>Radar:Reuse:PreviousResult:Mode</c> on, the request of a search carries the last complete result
/// of the same subject of the tenant in that source, within <c>previousResultMaxDays</c> of the catalog (365 for AM). A manual
/// refresh attaches nothing; a monitoring refresh does; a failed lookup never blocks the screening.
/// </summary>
[Collection(RadarCollection.Name)]
public sealed class PreviousResultAttachmentTests(RadarFixture fixture)
{
    private const string Am = "AM";

    [Fact]
    public async Task t22_scope_change_rejects_both_an_unexpired_cache_hit_and_a_previous_payload()
    {
        await using var factory = WithMode(ReuseMode.On);
        var caller = await SeedAsync("prev-scope");
        var first = await ScreenAsync(factory, caller, searchScope: SearchScope.Exhaustive);
        var request = await RequestAsync(first, Am);
        var settings = request.Source.Settings!.Value;
        var coverageKey = NewsCoverageKey.Compute(settings, request.RiskTaxonomy!);
        var payload = JsonSerializer.SerializeToElement(new { coverageKey, isPartial = false, settings }, ContractJson.Options);
        var original = await CompleteAsync(first, "historical", payload: payload);

        var same = await ScreenAsync(factory, caller, searchScope: SearchScope.Exhaustive);
        Assert.Equal(original, (await AmSearchAsync(same)).ResultId);
        var changed = await ScreenAsync(factory, caller);
        Assert.NotEqual(original, (await AmSearchAsync(changed)).ResultId);
        Assert.True(await HasSearchAsync(changed, Am));
        Assert.Null(await PreviousAsync(changed, Am));

        var monitoring = await ScreenAsync(factory, caller, refresh: true, origin: ScreeningOrigin.Automatic);
        Assert.Null(await PreviousAsync(monitoring, Am));
    }

    [Fact]
    public async Task with_the_mode_off_no_previous_result_is_attached()
    {
        var caller = await SeedAsync("prev-off");
        var first = await ScreenAsync(fixture.Factory, caller);
        await ExpireAsync(await CompleteAsync(first, "first"));

        var second = await ScreenAsync(fixture.Factory, caller);

        Assert.Null(await PreviousAsync(second, Am));
    }

    [Fact]
    public async Task with_the_mode_on_the_last_complete_result_is_attached_once_the_cache_expired()
    {
        await using var factory = WithMode(ReuseMode.On);
        var caller = await SeedAsync("prev-on");
        var first = await ScreenAsync(factory, caller);
        var resultId = await CompleteAsync(first, "first");
        await ExpireAsync(resultId);

        var second = await ScreenAsync(factory, caller);

        var previous = await PreviousAsync(second, Am);
        Assert.NotNull(previous);
        Assert.Equal(ReuseMode.On, previous.Mode);
        Assert.Equal(1, previous.PayloadSchemaVersion);
        Assert.Equal("first", previous.Payload.GetProperty("marker").GetString());
        Assert.Equal(await fixture.ScalarAsync<DateTimeOffset>("SELECT retrieved_at FROM radar.source_results WHERE id = @id", ("@id", resultId)), previous.RetrievedAt);
        Assert.Null(await PreviousAsync(second, "OFAC"));
    }

    [Fact]
    public async Task with_the_mode_shadow_the_previous_result_is_attached_in_shadow_mode()
    {
        await using var factory = WithMode(ReuseMode.Shadow);
        var caller = await SeedAsync("prev-shadow");
        var first = await ScreenAsync(factory, caller);
        await ExpireAsync(await CompleteAsync(first, "first"));

        var second = await ScreenAsync(factory, caller);

        Assert.Equal(ReuseMode.Shadow, (await PreviousAsync(second, Am))?.Mode);
    }

    [Theory]
    [InlineData(365, true)]
    [InlineData(3650, false)]
    [InlineData(null, false)]
    public async Task t05_only_a_compatible_news_result_is_reused_and_refresh_always_bypasses_it(int? days, bool reuse)
    {
        var caller = await SeedAsync($"prev-window-{days ?? 0}");
        var first = await ScreenAsync(fixture.Factory, caller);
        var request = await RequestAsync(first, Am);
        var settings = request.Source.Settings!.Value;
        Assert.Equal(365, settings.GetProperty("lookbackDays").GetInt32());
        var historical = settings.Deserialize<Dictionary<string, JsonElement>>()!;
        historical["lookbackDays"] = JsonSerializer.SerializeToElement(days ?? 3650);
        var coverageKey = days.HasValue
            ? NewsCoverageKey.Compute(JsonSerializer.SerializeToElement(historical), request.RiskTaxonomy!)
            : null;
        var payload = JsonSerializer.SerializeToElement(new { coverageKey, isPartial = false, settings = historical }, ContractJson.Options);
        var original = await CompleteAsync(first, "historical", payload: payload);

        var second = await ScreenAsync(fixture.Factory, caller);
        var candidate = await AmSearchAsync(second);
        Assert.Equal(reuse, original == candidate.ResultId);
        Assert.Equal(reuse, await fixture.ScalarAsync<bool>(
            "SELECT from_cache FROM radar.source_searches WHERE id = @id", ("@id", candidate.SearchId)));
        Assert.Equal(!reuse, await HasSearchAsync(second, Am));

        var forced = await ScreenAsync(fixture.Factory, caller, refresh: true);
        Assert.NotEqual(original, (await AmSearchAsync(forced)).ResultId);
        Assert.True(await HasSearchAsync(forced, Am));
    }

    [Fact]
    public async Task a_manual_refresh_attaches_nothing()
    {
        await using var factory = WithMode(ReuseMode.On);
        var caller = await SeedAsync("prev-manual-refresh");
        var first = await ScreenAsync(factory, caller);
        await CompleteAsync(first, "first");

        var second = await ScreenAsync(factory, caller, refresh: true);

        Assert.True(await HasSearchAsync(second, Am));
        Assert.Null(await PreviousAsync(second, Am));
    }

    [Fact]
    public async Task a_monitoring_refresh_attaches_the_previous_result()
    {
        await using var factory = WithMode(ReuseMode.On);
        var caller = await SeedAsync("prev-monitoring");
        var first = await ScreenAsync(factory, caller);
        await CompleteAsync(first, "first");

        var second = await ScreenAsync(factory, caller, refresh: true, origin: ScreeningOrigin.Automatic);

        Assert.Equal("first", (await PreviousAsync(second, Am))?.Payload.GetProperty("marker").GetString());
    }

    [Fact]
    public async Task a_partial_result_is_skipped_for_the_complete_one_before_it()
    {
        await using var factory = WithMode(ReuseMode.On);
        var caller = await SeedAsync("prev-partial");
        var first = await ScreenAsync(factory, caller);
        await ExpireAsync(await CompleteAsync(first, "complete"), ageDays: 2);
        var second = await ScreenAsync(factory, caller);
        await CompleteAsync(second, "partial", isPartial: true);

        var third = await ScreenAsync(factory, caller);

        Assert.Equal("complete", (await PreviousAsync(third, Am))?.Payload.GetProperty("marker").GetString());
    }

    [Fact]
    public async Task a_failed_search_leaves_nothing_to_attach()
    {
        await using var factory = WithMode(ReuseMode.On);
        var caller = await SeedAsync("prev-failed");
        var first = await ScreenAsync(factory, caller);
        await FailAsync(first);

        var second = await ScreenAsync(factory, caller);

        Assert.True(await HasSearchAsync(second, Am));
        Assert.Null(await PreviousAsync(second, Am));
    }

    [Fact]
    public async Task a_result_of_another_payload_schema_version_is_not_attached()
    {
        await using var factory = WithMode(ReuseMode.On);
        var caller = await SeedAsync("prev-schema");
        var first = await ScreenAsync(factory, caller);
        var resultId = await CompleteAsync(first, "first");
        await ExpireAsync(resultId);
        await ExecuteAsync("UPDATE radar.source_results SET payload_schema_version = payload_schema_version + 1 WHERE id = @id", resultId);

        var second = await ScreenAsync(factory, caller);

        Assert.Null(await PreviousAsync(second, Am));
    }

    [Fact]
    public async Task a_result_older_than_previous_result_max_days_is_not_attached()
    {
        await using var factory = WithMode(ReuseMode.On);
        var caller = await SeedAsync("prev-old");
        var first = await ScreenAsync(factory, caller);
        await ExpireAsync(await CompleteAsync(first, "first"), ageDays: 366);

        var second = await ScreenAsync(factory, caller);

        Assert.Null(await PreviousAsync(second, Am));
    }

    [Fact]
    public async Task a_payload_over_max_bytes_is_not_attached()
    {
        await using var factory = WithMode(ReuseMode.On, builder => builder.UseSetting("Radar:Reuse:PreviousResult:MaxBytes", "16"));
        var caller = await SeedAsync("prev-large");
        var first = await ScreenAsync(factory, caller);
        await ExpireAsync(await CompleteAsync(first, "a marker longer than sixteen bytes"));

        var second = await ScreenAsync(factory, caller);

        Assert.True(await HasSearchAsync(second, Am));
        Assert.Null(await PreviousAsync(second, Am));
    }

    [Fact]
    public async Task the_result_of_another_tenant_is_never_attached()
    {
        await using var factory = WithMode(ReuseMode.On);
        var owner = await SeedAsync("prev-owner");
        var other = await SeedAsync("prev-other");
        await ScreenAsync(factory, other);
        await CompleteAsync(await ScreenAsync(factory, owner), "owner");

        var ofOther = await ScreenAsync(factory, other);

        Assert.True(await HasSearchAsync(ofOther, Am));
        Assert.Null(await PreviousAsync(ofOther, Am));
        Assert.Equal(0, await fixture.ScalarAsync<int>(
            """
            SELECT COUNT(*) FROM radar.source_results r JOIN radar.tenants t ON t.id = r.tenant_id
            WHERE t.code = @tenant
            """,
            ("@tenant", other.Tenant)));
    }

    [Fact]
    public async Task a_failed_lookup_does_not_block_the_screening()
    {
        await using var factory = WithMode(ReuseMode.On, builder => builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<RadarDbContext>(options => options.AddInterceptors(new FailingQueryInterceptor(PreviousResultFinder.QueryTag)))));
        var caller = await SeedAsync("prev-lookup-failure");
        var first = await ScreenAsync(factory, caller);
        await ExpireAsync(await CompleteAsync(first, "first"));

        var second = await ScreenAsync(factory, caller);

        Assert.True(await HasSearchAsync(second, Am));
        Assert.Null(await PreviousAsync(second, Am));
    }

    private WebApplicationFactory<Program> WithMode(ReuseMode mode, Action<IWebHostBuilder>? configure = null) =>
        fixture.Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Radar:Reuse:PreviousResult:Mode", mode.ToString());
            configure?.Invoke(builder);
        });

    /// <summary>A tenant whose application chose OFAC and AM.</summary>
    private async Task<(string Application, string Tenant, Guid ApplicationId, Guid TenantId)> SeedAsync(string suffix)
    {
        var (application, tenant) = await fixture.SeedTenantAsync(suffix);
        await fixture.ScalarAsync<int>(
            """
            INSERT INTO radar.tenant_sources (application_id, tenant_id, source_id, selected_at)
            SELECT a.id, t.id, s.id, SYSDATETIMEOFFSET()
            FROM radar.applications a, radar.tenants t, radar.sources s
            WHERE a.code = @application AND t.code = @tenant AND s.code = N'AM';
            SELECT @@ROWCOUNT;
            """,
            ("@application", application),
            ("@tenant", tenant));
        var applicationId = await fixture.ScalarAsync<Guid>("SELECT id FROM radar.applications WHERE code = @code", ("@code", application));
        var tenantId = await fixture.ScalarAsync<Guid>("SELECT id FROM radar.tenants WHERE code = @code", ("@code", tenant));
        return (application, tenant, applicationId, tenantId);
    }

    /// <summary>Creates a screening of the same company as the caller would, through the service the API and monitoring use.</summary>
    private static async Task<Guid> ScreenAsync(
        WebApplicationFactory<Program> factory,
        (string Application, string Tenant, Guid ApplicationId, Guid TenantId) caller,
        bool refresh = false,
        ScreeningOrigin origin = ScreeningOrigin.Manual,
        string searchScope = SearchScope.Recommended)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<RequestContext>();
        context.SetApplication(caller.ApplicationId, caller.Application, canManageTenants: false);
        context.SetTenant(caller.TenantId, caller.Tenant);
        var creation = await scope.ServiceProvider.GetRequiredService<ScreeningService>().CreateAsync(
            new CreateScreeningRequest
            {
                ExternalReference = $"previous-{Guid.NewGuid():N}",
                Refresh = refresh,
                Scope = searchScope,
                Subject = new ScreeningSubjectInput { Name = "Previous Result SAC", Type = SubjectType.Company, Country = "PE", TaxId = "20100070970" },
            },
            idempotencyKey: null,
            CancellationToken.None,
            origin,
            origin == ScreeningOrigin.Automatic ? SearchPriority.Bulk : SearchPriority.Interactive);
        return creation.Id;
    }

    /// <summary>Completes the AM search of the screening with a payload marked by <paramref name="marker"/>; returns its result id.</summary>
    private async Task<Guid> CompleteAsync(Guid screeningId, string marker, bool isPartial = false, JsonElement? payload = null)
    {
        var (searchId, resultId) = await AmSearchAsync(screeningId);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var completed = await scope.ServiceProvider.GetRequiredService<SearchResultsIngestor>().CompleteAsync(
            new SearchCompletedMessage
            {
                MessageId = Guid.NewGuid(),
                SearchId = searchId,
                ResultId = resultId,
                SourceCode = Am,
                HasMatches = false,
                MatchCount = 0,
                PayloadSchemaVersion = 1,
                Payload = payload ?? JsonSerializer.SerializeToElement(new { marker }),
                IsPartial = isPartial,
                DurationMs = 10,
                Attempts = 1,
                CompletedAt = DateTimeOffset.UtcNow.AddSeconds(-1),
            },
            CancellationToken.None);
        Assert.True(completed);
        return resultId;
    }

    private async Task FailAsync(Guid screeningId)
    {
        var (searchId, _) = await AmSearchAsync(screeningId);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var failed = await scope.ServiceProvider.GetRequiredService<SearchResultsIngestor>().FailAsync(
            new SearchFailedMessage
            {
                MessageId = Guid.NewGuid(),
                SearchId = searchId,
                SourceCode = Am,
                ErrorCode = SearchErrorCodes.SourceUnavailable,
                ErrorMessage = "Down.",
                Retryable = true,
                DurationMs = 10,
                Attempts = 3,
                FailedAt = DateTimeOffset.UtcNow.AddSeconds(-1),
            },
            CancellationToken.None);
        Assert.True(failed);
    }

    /// <summary>Moves the result <paramref name="ageDays"/> days back and past its cache, as if its TTL had run out.</summary>
    private Task ExpireAsync(Guid resultId, int ageDays = 0) =>
        fixture.ScalarAsync<int>(
            """
            UPDATE radar.source_results
            SET retrieved_at = DATEADD(DAY, -@age, DATEADD(MINUTE, -1, SYSDATETIMEOFFSET())), expires_at = DATEADD(DAY, -@age, DATEADD(MINUTE, -1, SYSDATETIMEOFFSET()))
            WHERE id = @id;
            SELECT @@ROWCOUNT;
            """,
            ("@id", resultId),
            ("@age", ageDays));

    private Task ExecuteAsync(string sql, Guid resultId) =>
        fixture.ScalarAsync<int>(sql + "; SELECT @@ROWCOUNT;", ("@id", resultId));

    private async Task<(Guid SearchId, Guid ResultId)> AmSearchAsync(Guid screeningId)
    {
        var searchId = await fixture.ScalarAsync<Guid>(
            """
            SELECT ss.id FROM radar.source_searches ss JOIN radar.sources s ON s.id = ss.source_id
            WHERE ss.screening_request_id = @id AND s.code = N'AM'
            """,
            ("@id", screeningId));
        var resultId = await fixture.ScalarAsync<Guid>("SELECT source_result_id FROM radar.source_searches WHERE id = @id", ("@id", searchId));
        return (searchId, resultId);
    }

    private async Task<bool> HasSearchAsync(Guid screeningId, string sourceCode) =>
        await fixture.ScalarAsync<int>(
            """
            SELECT COUNT(*) FROM radar.outbox_messages om
            JOIN radar.source_searches ss ON ss.id = om.source_search_id
            JOIN radar.sources s ON s.id = ss.source_id
            WHERE ss.screening_request_id = @id AND s.code = @code
            """,
            ("@id", screeningId),
            ("@code", sourceCode)) == 1;

    /// <summary>The <c>previous</c> of the request the screening left in the outbox for the source.</summary>
    private async Task<PreviousResultDescriptor?> PreviousAsync(Guid screeningId, string sourceCode) =>
        (await RequestAsync(screeningId, sourceCode)).Previous;

    private async Task<SearchRequestedMessage> RequestAsync(Guid screeningId, string sourceCode)
    {
        var payload = await fixture.ScalarAsync<string>(
            """
            SELECT om.payload FROM radar.outbox_messages om
            JOIN radar.source_searches ss ON ss.id = om.source_search_id
            JOIN radar.sources s ON s.id = ss.source_id
            WHERE ss.screening_request_id = @id AND s.code = @code
            """,
            ("@id", screeningId),
            ("@code", sourceCode));
        return ContractJson.Deserialize<SearchRequestedMessage>(payload);
    }
}
