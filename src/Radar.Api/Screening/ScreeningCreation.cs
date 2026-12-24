using System.Text.Json;
using FvIntegrityAi.Chassis.Errors;
using FvIntegrityAi.Chassis.Messaging.Kafka;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Notifications;
using Radar.Api.Tenancy;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>The screening created, or the one a replayed <c>Idempotency-Key</c> points to.</summary>
public sealed record ScreeningCreation(Guid Id, bool Replayed);
