using Radar.Contracts;

namespace Radar.Api.Domain.Screening;

/// <summary>Disjoint execution states. Completion does not imply a conclusive or complete response.</summary>
public sealed record ScreeningCoverage(
    int? Selected, int? Excluded, int Fresh, int Cached, int Skipped, int Failed, int Expired, int Cancelled, int InProgress)
{
    public int Planned => Fresh + Cached + Skipped + Failed + Expired + Cancelled + InProgress;

    public bool? Reconciled => Selected is null || Excluded is null ? null : Selected == Planned + Excluded;

    public static ScreeningCoverage Count(int? selected, int? excluded,
        IEnumerable<(SearchStatus Status, bool FromCache, string? ErrorCode)> searches)
    {
        ArgumentNullException.ThrowIfNull(searches);
        int fresh = 0, cached = 0, skipped = 0, failed = 0, expired = 0, cancelled = 0, open = 0;
        foreach (var (status, fromCache, error) in searches)
        {
            switch (status)
            {
                case SearchStatus.Completed when fromCache: cached++; break;
                case SearchStatus.Completed: fresh++; break;
                case SearchStatus.Skipped: skipped++; break;
                case SearchStatus.Failed when error == SearchErrorCodes.Cancelled: cancelled++; break;
                case SearchStatus.Failed: failed++; break;
                case SearchStatus.Expired: expired++; break;
                default: open++; break;
            }
        }

        return new ScreeningCoverage(selected, excluded, fresh, cached, skipped, failed, expired, cancelled, open);
    }
}
