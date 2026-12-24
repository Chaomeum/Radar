using FvIntegrityAi.Chassis.Errors;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Notifications;
using Radar.Api.Tenancy;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>
/// Stops a screening that is still running: the searches that nobody answered are closed as <c>Failed</c> with the code
/// <see cref="SearchErrorCodes.Cancelled"/>, those not yet published are discarded, and the screening is completed. An answer
/// that arrives afterwards is ignored because its search is no longer running.
/// </summary>
public sealed class ScreeningCancellation(RadarDbContext db, TimeProvider clock, RequestContext context, IOptions<WebhookOptions>? webhooks = null)
{
    /// <summary>Cancels the pending and running searches of a screening of the current tenant.</summary>
    /// <param name="id">Id of the screening.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>How many searches were cancelled (0 if the screening had already ended).</returns>
    public async Task<int> CancelAsync(Guid id, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var visible = await db.ScreeningRequests.AsNoTracking().VisibleTo(context).AnyAsync(screening => screening.Id == id, cancellationToken);
        if (!visible)
        {
            throw new DomainException(RadarErrors.ScreeningNotFound, $"Screening {id} does not exist for this tenant.");
        }

        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(
            (Db: db, Id: id),
            (_, state, ct) => CancelInTransactionAsync(state.Db, state.Id, ct),
            verifySucceeded: null,
            cancellationToken);
    }

    private async Task<int> CancelInTransactionAsync(RadarDbContext context, Guid id, CancellationToken cancellationToken)
    {
        context.ChangeTracker.Clear();
        var now = clock.GetUtcNow();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        // The outbox before the screening, as the relay and the maintenance do, to avoid deadlocks with them.
        var open = await context.SourceSearches.IgnoreQueryFilters().AsNoTracking()
            .Where(search => search.ScreeningRequestId == id && (search.Status == SearchStatus.Pending || search.Status == SearchStatus.Running))
            .Select(search => (Guid?)search.Id)
            .ToListAsync(cancellationToken);
        await context.OutboxMessages
            .Where(message => message.PublishedAt == null && open.Contains(message.SourceSearchId))
            .ExecuteDeleteAsync(cancellationToken);

        var screening = await ScreeningLocks.LockAsync(context, id, cancellationToken);
        if (screening is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return 0;
        }

        var searches = await context.SourceSearches.IgnoreQueryFilters()
            .Where(search => search.ScreeningRequestId == id && (search.Status == SearchStatus.Pending || search.Status == SearchStatus.Running))
            .ToListAsync(cancellationToken);
        foreach (var search in searches)
        {
            search.Status = SearchStatus.Failed;
            search.SourceResultId = null;
            search.ErrorCode = SearchErrorCodes.Cancelled;
            search.ErrorMessage = "Search cancelled by the user.";
            search.CompletedAt = now;
        }

        await context.SaveChangesAsync(cancellationToken);
        if (await ScreeningCompletion.TryCompleteAsync(context, screening, now, cancellationToken, webhooks?.Value.PublicBaseUrl))
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return searches.Count;
    }
}
