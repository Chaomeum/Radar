using System.Text.Json;
using System.Text.Json.Serialization;
using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Screening;
using Radar.Contracts;

namespace Radar.Api.Notifications;

/// <summary>
/// The body of a webhook. It goes to the application that created the screening and names the tenant, since an
/// integrating application acts for several tenants. It carries no results: the application reads them from the links.
/// </summary>
/// <param name="Version">Version of this body (<see cref="WebhookEvents.CurrentVersion"/>); it changes only when the body does in a way a receiver must know.</param>
/// <param name="Id">Id of the delivery; the same in every retry (header <c>X-Radar-Delivery</c>), to discard duplicates.</param>
/// <param name="Type">Type of the event: <c>screening.completed</c>, <c>screening.cancelled</c> or <c>screening.expired</c>.</param>
/// <param name="OccurredAt">When the event happened.</param>
/// <param name="Tenant">Code of the tenant that owns the screening.</param>
/// <param name="Data">The screening and its summary.</param>
public sealed record WebhookEvent(int Version, Guid Id, string Type, DateTimeOffset OccurredAt, string Tenant, ScreeningCompletedData Data);
