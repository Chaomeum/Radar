using Confluent.Kafka;
using FvIntegrityAi.Chassis.Messaging.Kafka;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Radar.Api.Infrastructure.Messaging;
using Radar.Api.Infrastructure.Persistence;
using Radar.IntegrationTests.Support;

namespace Radar.IntegrationTests.Messaging;

/// <summary>Runs <see cref="OutboxRelay"/> against a real SQL Server with a scripted publisher: a poison message must not block the rest.</summary>
[Trait("Category", "Integration")]
public sealed class OutboxRelayTests(SqlServerFixture fixture) : IClassFixture<SqlServerFixture>
{
    [Fact]
    public async Task APoisonMessageIsParkedAfterItsAttemptsWhileTheOthersArePublished()
    {
        var poison = await SeedAsync();
        var healthy = Guid.Empty;
        var relay = NewRelay((message, _) => message.Id == poison ? throw new KafkaException(new Error(ErrorCode.Local_MsgTimedOut)) : Task.CompletedTask);

        for (var round = 0; round < new OutboxOptions().MaxAttempts + 1; round++)
        {
            healthy = await SeedAsync();
            await relay.PublishBatchAsync(100, CancellationToken.None);
        }

        await using var db = fixture.NewContext();
        var parked = await db.OutboxMessages.AsNoTracking().SingleAsync(message => message.Id == poison);
        Assert.NotNull(parked.ParkedAt);
        Assert.Null(parked.PublishedAt);
        Assert.Equal(new OutboxOptions().MaxAttempts, parked.Attempts);
        Assert.NotNull((await db.OutboxMessages.AsNoTracking().SingleAsync(message => message.Id == healthy)).PublishedAt);
    }

    [Fact]
    public async Task ABrokerThatRejectsEverythingParksNothing()
    {
        var message = await SeedAsync();
        var relay = NewRelay((_, _) => throw new KafkaException(new Error(ErrorCode.Local_Transport)));

        for (var round = 0; round < new OutboxOptions().MaxAttempts + 2; round++)
        {
            await relay.PublishBatchAsync(100, CancellationToken.None);
        }

        await using var db = fixture.NewContext();
        var saved = await db.OutboxMessages.AsNoTracking().SingleAsync(m => m.Id == message);
        Assert.Null(saved.ParkedAt);
        Assert.Null(saved.PublishedAt);
    }

    private async Task<Guid> SeedAsync()
    {
        await using var db = fixture.NewContext();
        var message = new OutboxMessage
        {
            Id = Guid.CreateVersion7(),
            Topic = "radar.search.requested.http",
            MessageKey = "k",
            EventType = "search.requested",
            Payload = "{}",
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.OutboxMessages.Add(message);
        await db.SaveChangesAsync();
        return message.Id;
    }

    private OutboxRelay NewRelay(Func<OutboxMessage, CancellationToken, Task> publish) => new(
        fixture.NewServices().GetRequiredService<IServiceScopeFactory>(),
        Options.Create(new KafkaOptions()),
        Options.Create(new OutboxOptions()),
        TimeProvider.System,
        NullLogger<OutboxRelay>.Instance,
        publish);
}
