using System.Text.Json;

namespace Radar.Api.Monitoring;

/// <summary>A message of the inbox of the client.</summary>
/// <param name="Id">Id of the notification.</param>
/// <param name="Type">For example <c>monitoring.run.completed</c>.</param>
/// <param name="Data">Body of the notification; its shape depends on the type.</param>
/// <param name="Link">Portal route it points to.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="ReadAt">When it was read; null while unread.</param>
/// <param name="ArchivedAt">When it was archived; null while it is in the inbox.</param>
public sealed record NotificationView(Guid Id, string Type, JsonElement Data, string? Link, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt, DateTimeOffset? ArchivedAt);
