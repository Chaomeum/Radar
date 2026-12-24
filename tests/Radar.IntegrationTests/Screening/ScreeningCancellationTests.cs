using FvIntegrityAi.Chassis.Errors;
using Microsoft.EntityFrameworkCore;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Screening;
using Radar.Api.Tenancy;
using Radar.Contracts;
using Radar.IntegrationTests.Support;

namespace Radar.IntegrationTests.Screening;

/// <summary>Runs <see cref="ScreeningCancellation"/> against a real SQL Server: the rows it closes, the outbox it empties and the tenant it respects.</summary>
[Trait("Category", "Integration")]
public sealed class ScreeningCancellationTests(SqlServerFixture fixture) : IClassFixture<SqlServerFixture>
{
    [Fact]
    public async Task Cancel_FailsOpenSearches_DropsUnpublishedMessagesAndClosesTheScreening()
    {
        await using var setup = fixture.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(setup, "OFAC", "ONU");
        var search = seeded.Searches["OFAC"];
        setup.OutboxMessages.Add(NewMessage(search.SearchId));
        await setup.SaveChangesAsync();

        await using var db = fixture.NewContext(seeded.TenantId, seeded.TenantCode);
        var cancelled = await new ScreeningCancellation(db, TimeProvider.System, new RequestContext()).CancelAsync(seeded.ScreeningId, CancellationToken.None);

        Assert.Equal(2, cancelled);
        await using var check = fixture.NewContext();
        var searches = await check.SourceSearches.IgnoreQueryFilters().Where(s => s.ScreeningRequestId == seeded.ScreeningId).ToListAsync();
        Assert.All(searches, s =>
        {
            Assert.Equal(SearchStatus.Failed, s.Status);
            Assert.Equal("Cancelled", s.ErrorCode);
        });
        Assert.False(await check.OutboxMessages.AnyAsync(message => message.SourceSearchId == search.SearchId));
        var screening = await check.ScreeningRequests.IgnoreQueryFilters().SingleAsync(s => s.Id == seeded.ScreeningId);
        Assert.Equal(ScreeningStatus.CompletedWithErrors, screening.Status);
    }

    [Fact]
    public async Task Cancel_LeavesFinishedSearchesAsTheyWere()
    {
        await using var setup = fixture.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(setup, "OFAC", "ONU");
        var done = seeded.Searches["OFAC"].SearchId;
        await setup.SourceSearches.IgnoreQueryFilters().Where(s => s.Id == done)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.Status, SearchStatus.Completed));

        await using var db = fixture.NewContext(seeded.TenantId, seeded.TenantCode);
        var cancelled = await new ScreeningCancellation(db, TimeProvider.System, new RequestContext()).CancelAsync(seeded.ScreeningId, CancellationToken.None);

        Assert.Equal(1, cancelled);
        await using var check = fixture.NewContext();
        var kept = await check.SourceSearches.IgnoreQueryFilters().SingleAsync(s => s.Id == done);
        Assert.Equal(SearchStatus.Completed, kept.Status);
    }

    [Fact]
    public async Task Cancel_OfAnotherTenantsScreening_IsNotFoundAndChangesNothing()
    {
        await using var setup = fixture.NewContext();
        var mine = await ScreeningSeed.RunningAsync(setup, "OFAC");
        var theirs = await ScreeningSeed.RunningAsync(setup, "OFAC");

        await using var db = fixture.NewContext(mine.TenantId, mine.TenantCode);
        await Assert.ThrowsAsync<DomainException>(
            () => new ScreeningCancellation(db, TimeProvider.System, new RequestContext()).CancelAsync(theirs.ScreeningId, CancellationToken.None));

        await using var check = fixture.NewContext();
        var search = await check.SourceSearches.IgnoreQueryFilters().SingleAsync(s => s.Id == theirs.Searches["OFAC"].SearchId);
        Assert.Equal(SearchStatus.Running, search.Status);
    }

    private static OutboxMessage NewMessage(Guid searchId) => new()
    {
        Id = Guid.CreateVersion7(),
        Topic = "radar.search.requested.http",
        MessageKey = "k",
        EventType = "search.requested",
        Payload = "{}",
        SourceSearchId = searchId,
        CreatedAt = DateTimeOffset.UtcNow,
    };
}
