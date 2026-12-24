namespace Radar.Api.Monitoring;

/// <summary>How many notifications of the client are unread.</summary>
/// <param name="Count">Unread notifications.</param>
public sealed record UnreadCountView(int Count);
