namespace Radar.Sources;

/// <summary>Whose fault a failed attempt was, at which step, and the exception that shows it.</summary>
/// <param name="Kind">One of <see cref="Contracts.SourceFaultKinds"/>.</param>
/// <param name="Phase">One of <see cref="Contracts.SourceCallPhases"/>, when known.</param>
/// <param name="ExceptionType">Type name, plus the socket or HTTP error name when there is one; never a message.</param>
public sealed record SourceFault(string Kind, string? Phase = null, string? ExceptionType = null);
