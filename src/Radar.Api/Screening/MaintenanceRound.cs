using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Messaging;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Notifications;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>What a round of maintenance did.</summary>
/// <param name="ExpiredSearches">Searches marked Expired.</param>
/// <param name="CompletedScreenings">Screenings that completed because of them.</param>
/// <param name="DiscardedMessages">Requests of those searches that were still in the outbox and were discarded.</param>
/// <param name="PurgedMessages">Published outbox messages older than the retention that were deleted.</param>
/// <param name="ReleasedKeys">Idempotency keys older than the retention that were forgotten.</param>
public sealed record MaintenanceRound(int ExpiredSearches, int CompletedScreenings, int DiscardedMessages, int PurgedMessages, int ReleasedKeys = 0);
