namespace Radar.Api.Monitoring;

/// <summary>How many active suppliers a scope selects today.</summary>
/// <param name="Suppliers">Active suppliers included.</param>
/// <param name="ScopeLabel">The scope in words, in Spanish.</param>
public sealed record MonitoringScopePreview(int Suppliers, string ScopeLabel);
