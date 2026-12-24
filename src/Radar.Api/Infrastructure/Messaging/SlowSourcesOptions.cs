using Radar.Contracts;

namespace Radar.Api.Infrastructure.Messaging;

/// <summary>
/// The <c>Radar:Outbox:SlowSources</c> section (ADR 0011 step 5, bulkhead): the sources whose searches go to the topic of the
/// <see cref="ExecutionProfile.Slow"/> profile instead of <see cref="ExecutionProfile.Http"/>, with their own consumer loops.
/// </summary>
public sealed class SlowSourcesOptions
{
    /// <summary>The sources routed when <see cref="Sources"/> is not set: those that use the risk classifier.</summary>
    public static IReadOnlyList<string> DefaultSources { get; } = ["AM", "GOBPE"];

    /// <summary>Whether the searches of <see cref="Sources"/> go to the <c>Slow</c> topic. Off by default.</summary>
    public bool Enabled { get; set; }

    /// <summary>Codes of the sources to route (<c>Radar:Outbox:SlowSources:Sources:0</c>); empty means <see cref="DefaultSources"/>.</summary>
    public string[]? Sources { get; set; }

    /// <summary>The profile whose topic receives the searches of a source with the given catalog profile.</summary>
    public ExecutionProfile ProfileFor(string sourceCode, ExecutionProfile profile) =>
        Enabled && profile == ExecutionProfile.Http && (Sources is { Length: > 0 } ? Sources : DefaultSources).Contains(sourceCode, StringComparer.OrdinalIgnoreCase)
            ? ExecutionProfile.Slow
            : profile;
}
