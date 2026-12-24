namespace Radar.Api.Monitoring;

/// <summary>Result of marking every notification as read.</summary>
/// <param name="Updated">Notifications that were unread.</param>
public sealed record MarkedReadView(int Updated);
