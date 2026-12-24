namespace Radar.Api.Admin;

/// <summary>One change of one key of the settings of a source.</summary>
/// <param name="Id">Id of the change.</param>
/// <param name="SourceCode">Source code.</param>
/// <param name="ChangedAt">When it changed.</param>
/// <param name="ChangedBy">Who changed it: the person or, failing that, the calling application.</param>
/// <param name="Key">Path of the key in the settings (<c>a.b</c>, <c>items[0]</c>).</param>
/// <param name="OldValue">Value before; null if the key did not exist. Secrets and identifiers show as <c>********</c>.</param>
/// <param name="NewValue">Value after; null if the key was removed. Secrets and identifiers show as <c>********</c>.</param>
/// <param name="CorrelationId">Trace id of the request that made the change, to find it in the logs.</param>
public sealed record SourceChangeView(
    Guid Id,
    string SourceCode,
    DateTimeOffset ChangedAt,
    string? ChangedBy,
    string Key,
    string? OldValue,
    string? NewValue,
    string? CorrelationId);
