using Radar.Contracts;

namespace Radar.Execution;

/// <summary>The <c>Radar:Worker</c> section: which searches this worker runs and how it retries them.</summary>
public sealed class WorkerOptions
{
    public const string SectionName = "Radar:Worker";

    public static IReadOnlyList<ExecutionProfile> DefaultProfiles { get; } = [ExecutionProfile.Http, ExecutionProfile.Browser, ExecutionProfile.Slow];

    /// <summary>
    /// The execution profiles this process reads (<c>Http</c>, <c>Browser</c>, <c>Slow</c>); empty means all three.
    /// <c>Python</c> belongs to the Python worker.
    /// </summary>
    public string[]? Profiles { get; set; }

    /// <summary>
    /// Partitions of each topic when this worker creates it (<c>Radar:Worker:Partitions</c>); a topic that already exists keeps
    /// its own. The parallelism of a profile never exceeds them: with <c>n</c> partitions only <c>n</c> loops of a group read.
    /// Scale rule: partitions &gt;= replicas x consumer loops of the busiest profile; raise them before the loops.
    /// </summary>
    public int Partitions { get; set; } = DefaultPartitions;

    /// <summary>Partitions when <c>Radar:Worker:Partitions</c> is not set.</summary>
    public const int DefaultPartitions = 3;

    /// <summary>The partitions to create a topic with, kept in a sane range.</summary>
    public int PartitionsPerTopic => Math.Clamp(Partitions, 1, 64);

    /// <summary>
    /// Consumer loops per profile (<c>Radar:Worker:Consumers:Http</c>), each one running a search at a time. They are limited
    /// to <c>Partitions</c> per process (more would sit idle). Defaults: 3 for <c>Http</c>, 1 for <c>Browser</c>, whose
    /// only source (SUNAT) runs one search at a time, and 2 for <c>Slow</c> (ADR 0011 step 5).
    /// </summary>
    public Dictionary<string, int> Consumers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Attempts per search for the errors that are worth retrying (timeouts, source down).</summary>
    public int MaxAttempts { get; set; } = 2;

    /// <summary>
    /// Base wait before the second attempt; it grows with each attempt. The actual wait is random between half of it and
    /// all of it, and never shorter than the <c>Retry-After</c> of the source.
    /// </summary>
    public int RetryDelaySeconds { get; set; } = 5;

    /// <summary>
    /// Time a search may take with all its attempts. Kept below the 5 minutes Kafka allows between two reads of a
    /// consumer; past them the broker takes its partitions away and the message would be read again.
    /// </summary>
    public int MaxProcessingSeconds { get; set; } = 270;

    public int ConsumersFor(ExecutionProfile profile) =>
        Consumers.TryGetValue(profile.ToString(), out var consumers)
            ? Math.Clamp(consumers, 1, PartitionsPerTopic)
            : Math.Min(DefaultConsumers(profile), PartitionsPerTopic);

    private static int DefaultConsumers(ExecutionProfile profile) => profile switch
    {
        ExecutionProfile.Browser => 1,
        ExecutionProfile.Slow => 2,
        _ => 3,
    };

    public IReadOnlyList<ExecutionProfile> ResolveProfiles()
    {
        if (Profiles is not { Length: > 0 })
        {
            return DefaultProfiles;
        }

        var profiles = new List<ExecutionProfile>();
        foreach (var value in Profiles)
        {
            if (!Enum.TryParse<ExecutionProfile>(value, ignoreCase: true, out var profile) || !Enum.IsDefined(profile))
            {
                throw new InvalidOperationException($"{SectionName}:Profiles has an unknown profile '{value}' (use Http, Browser or Slow).");
            }

            if (profile == ExecutionProfile.Python)
            {
                throw new InvalidOperationException($"{SectionName}:Profiles cannot include Python: those searches belong to the Python worker.");
            }

            if (!profiles.Contains(profile))
            {
                profiles.Add(profile);
            }
        }

        return profiles;
    }
}
