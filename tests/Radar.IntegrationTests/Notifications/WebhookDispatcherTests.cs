using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Notifications;
using Radar.IntegrationTests.Support;

namespace Radar.IntegrationTests.Notifications;

/// <summary>Runs <see cref="WebhookDispatcher"/> against a real SQL Server with a fake receiver: delivery, retry with backoff, exhaustion and the cases that never reach the network.</summary>
[Trait("Category", "Integration")]
public sealed class WebhookDispatcherTests(SqlServerFixture fixture) : IClassFixture<SqlServerFixture>
{
    private const string SecretRef = "test-secret";

    [Fact]
    public async Task Dispatch_OnSuccess_MarksDeliveredAndSignsTheRequest()
    {
        var receiver = new FakeReceiver(HttpStatusCode.OK);
        var delivery = await SeedAsync("https://receiver.example.com/hook", SecretRef);

        await NewDispatcher(receiver).DispatchBatchAsync(CancellationToken.None);

        var saved = await Load(delivery);
        Assert.Equal(WebhookStatus.Delivered, saved.Status);
        Assert.Equal(1, saved.Attempts);
        Assert.NotNull(saved.DeliveredAt);
        var request = Assert.Single(receiver.Requests);
        Assert.Equal("https://receiver.example.com/hook", request.Uri);
        Assert.True(request.Headers.Contains(WebhookSigner.SignatureHeader));
        Assert.True(request.Headers.Contains(WebhookSigner.TimestampHeader));
        Assert.Equal(delivery.ToString(), request.Headers.GetValues(WebhookSigner.DeliveryHeader).Single());
    }

    [Fact]
    public async Task Dispatch_OnServerError_KeepsPendingWithBackoff()
    {
        var delivery = await SeedAsync("https://receiver.example.com/hook", SecretRef);
        var before = DateTimeOffset.UtcNow;

        await NewDispatcher(new FakeReceiver(HttpStatusCode.InternalServerError)).DispatchBatchAsync(CancellationToken.None);

        var saved = await Load(delivery);
        Assert.Equal(WebhookStatus.Pending, saved.Status);
        Assert.Equal(1, saved.Attempts);
        Assert.Equal(500, saved.LastStatusCode);
        Assert.NotNull(saved.LastError);
        Assert.True(saved.NextAttemptAt >= before + WebhookSigner.BackoffAfter(1) - TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Dispatch_AtTheLastAttempt_MarksFailed()
    {
        var delivery = await SeedAsync("https://receiver.example.com/hook", SecretRef, attempts: 7);

        await NewDispatcher(new FakeReceiver(HttpStatusCode.BadGateway)).DispatchBatchAsync(CancellationToken.None);

        var saved = await Load(delivery);
        Assert.Equal(WebhookStatus.Failed, saved.Status);
        Assert.Equal(8, saved.Attempts);
    }

    [Fact]
    public async Task Dispatch_WithoutConfiguredSecret_RetriesWithoutCallingTheReceiver()
    {
        var receiver = new FakeReceiver(HttpStatusCode.OK);
        var delivery = await SeedAsync("https://receiver.example.com/hook", "unknown-ref");

        await NewDispatcher(receiver).DispatchBatchAsync(CancellationToken.None);

        var saved = await Load(delivery);
        Assert.Equal(WebhookStatus.Pending, saved.Status);
        Assert.Empty(receiver.Requests);
        Assert.Contains("unknown-ref", saved.LastError);
    }

    [Fact]
    public async Task Dispatch_WithInvalidUrl_FailsAtOnce()
    {
        var receiver = new FakeReceiver(HttpStatusCode.OK);
        var delivery = await SeedAsync("http://receiver.example.com/hook", SecretRef);

        await NewDispatcher(receiver).DispatchBatchAsync(CancellationToken.None);

        var saved = await Load(delivery);
        Assert.Equal(WebhookStatus.Failed, saved.Status);
        Assert.Empty(receiver.Requests);
    }

    [Fact]
    public async Task Dispatch_ForAnInactiveApplication_FailsAtOnce()
    {
        var receiver = new FakeReceiver(HttpStatusCode.OK);
        var delivery = await SeedAsync("https://receiver.example.com/hook", SecretRef, active: false);

        await NewDispatcher(receiver).DispatchBatchAsync(CancellationToken.None);

        var saved = await Load(delivery);
        Assert.Equal(WebhookStatus.Failed, saved.Status);
        Assert.Empty(receiver.Requests);
    }

    [Fact]
    public async Task Dispatch_OnGone_FailsAtOnceAndKeepsTheStatusCode()
    {
        var delivery = await SeedAsync("https://receiver.example.com/hook", SecretRef);

        await NewDispatcher(new FakeReceiver(HttpStatusCode.Gone)).DispatchBatchAsync(CancellationToken.None);

        var saved = await Load(delivery);
        Assert.Equal(WebhookStatus.Failed, saved.Status);
        Assert.Equal(1, saved.Attempts);
        Assert.Equal(410, saved.LastStatusCode);
    }

    [Fact]
    public async Task Dispatch_OnTooManyRequests_WaitsAtLeastWhatTheReceiverAsked()
    {
        var delivery = await SeedAsync("https://receiver.example.com/hook", SecretRef);
        var before = DateTimeOffset.UtcNow;

        await NewDispatcher(new FakeReceiver(HttpStatusCode.TooManyRequests, TimeSpan.FromMinutes(20))).DispatchBatchAsync(CancellationToken.None);

        var saved = await Load(delivery);
        Assert.Equal(WebhookStatus.Pending, saved.Status);
        Assert.True(saved.NextAttemptAt >= before + TimeSpan.FromMinutes(19));
    }

    private async Task<Guid> SeedAsync(string url, string secretRef, int attempts = 0, bool active = true)
    {
        await using var db = fixture.NewContext();
        var seeded = await ScreeningSeed.RunningAsync(db, "OFAC");
        await db.Applications.IgnoreQueryFilters().Where(a => a.Id == seeded.ApplicationId)
            .ExecuteUpdateAsync(set => set
                .SetProperty(a => a.WebhookUrl, url)
                .SetProperty(a => a.WebhookSecretRef, secretRef)
                .SetProperty(a => a.IsActive, active));
        var delivery = new WebhookDelivery
        {
            Id = Guid.CreateVersion7(),
            TenantId = seeded.TenantId,
            ApplicationId = seeded.ApplicationId,
            ScreeningRequestId = seeded.ScreeningId,
            EventType = "screening.completed",
            Payload = "{\"ok\":true}",
            Status = WebhookStatus.Pending,
            Attempts = attempts,
            NextAttemptAt = DateTimeOffset.UtcNow.AddMinutes(-1),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.WebhookDeliveries.Add(delivery);
        await db.SaveChangesAsync();
        return delivery.Id;
    }

    private async Task<WebhookDelivery> Load(Guid id)
    {
        await using var db = fixture.NewContext();
        return await db.WebhookDeliveries.IgnoreQueryFilters().AsNoTracking().SingleAsync(d => d.Id == id);
    }

    private WebhookDispatcher NewDispatcher(FakeReceiver receiver)
    {
        var options = new WebhookOptions();
        options.Secrets[SecretRef] = "a-signing-secret-for-tests";
        return new WebhookDispatcher(
            fixture.NewServices().GetRequiredService<IServiceScopeFactory>(),
            new FakeHttpClientFactory(receiver),
            Options.Create(options),
            TimeProvider.System,
            NullLogger<WebhookDispatcher>.Instance);
    }
}
