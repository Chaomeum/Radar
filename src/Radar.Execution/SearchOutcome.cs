using Radar.Contracts;

namespace Radar.Execution;

/// <summary>What a search ended with: exactly one of <see cref="Completed"/> or <see cref="Failed"/>.</summary>
public sealed record SearchOutcome
{
    private SearchOutcome()
    {
    }

    public SearchCompletedMessage? Completed { get; private init; }

    public SearchFailedMessage? Failed { get; private init; }

    public static SearchOutcome Of(SearchCompletedMessage completed) =>
        new() { Completed = completed ?? throw new ArgumentNullException(nameof(completed)) };

    public static SearchOutcome Of(SearchFailedMessage failed) =>
        new() { Failed = failed ?? throw new ArgumentNullException(nameof(failed)) };
}
