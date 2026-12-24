namespace Radar.Api.Infrastructure.Persistence;

/// <summary>One change of one key of the settings of a source. Secrets and identifiers are stored already masked.</summary>
public sealed class SourceChange
{
    public Guid Id { get; set; }

    public required string SourceCode { get; set; }

    public DateTimeOffset ChangedAt { get; set; }

    /// <summary>Who changed it, as the other audit columns record it: the email of the person, or the calling application.</summary>
    public string? ChangedBy { get; set; }

    /// <summary>Path of the key in the settings (<c>a.b</c>, <c>items[0]</c>).</summary>
    public required string FieldKey { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public string? CorrelationId { get; set; }
}
