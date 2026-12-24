using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>Builds the journey of a search from what Radar already stores: the search itself and its outbox message.</summary>
internal static class SearchTrace
{
    private const string Done = "Done";
    private const string Active = "Active";
    private const string Waiting = "Pending";
    private const string Failed = "Failed";
    private const string Skipped = "Skipped";

    public static SearchView ToView(SourceSearch search, OutboxMessage? outbox, MaintenanceOptions maintenance, DateTimeOffset now)
    {
        var source = search.Source!;
        var topic = outbox?.Topic;
        var profile = ProfileOf(source, topic);
        var timeoutMinutes = Math.Max(1, maintenance.SearchTimeoutMinutes);
        return new SearchView(
            search.Id,
            source.Code,
            search.Status,
            search.FromCache,
            search.Attempts,
            search.DurationMs,
            search.ErrorCode,
            search.ErrorMessage,
            search.StartedAt,
            search.CompletedAt,
            profile,
            topic,
            search.CreatedAt,
            Deadline(search, maintenance),
            Diagnose(search, source, profile, topic, timeoutMinutes, now),
            Steps(search, outbox, profile, now));
    }

    /// <summary>
    /// When maintenance expires an open search: in the outbox, the queue deadline; once dispatched, the execution deadline
    /// from its dispatch. Without <see cref="MaintenanceOptions.DeadlineFromDispatch"/>, the search timeout from its creation.
    /// </summary>
    private static DateTimeOffset? Deadline(SourceSearch search, MaintenanceOptions maintenance)
    {
        var execution = Math.Max(1, maintenance.SearchTimeoutMinutes);
        return search.Status switch
        {
            SearchStatus.Pending or SearchStatus.Running when !maintenance.DeadlineFromDispatch => search.CreatedAt.AddMinutes(execution),
            SearchStatus.Pending => search.CreatedAt.AddMinutes(Math.Max(1, maintenance.QueueTimeoutMinutes)),
            SearchStatus.Running => (search.StartedAt ?? search.CreatedAt).AddMinutes(execution),
            _ => null,
        };
    }

    /// <summary>The profile whose topic carries the search: the one of the catalog, unless the API routed it to another (Slow).</summary>
    private static string ProfileOf(Source source, string? topic) =>
        topic is not null
        && topic.StartsWith(Topics.SearchRequestedPrefix, StringComparison.Ordinal)
        && Enum.TryParse<ExecutionProfile>(topic[Topics.SearchRequestedPrefix.Length..], ignoreCase: true, out var routed)
        && Enum.IsDefined(routed)
            ? routed.ToString()
            : source.ExecutionProfile.ToString();

    private static string? Diagnose(SourceSearch search, Source source, string profile, string? topic, int timeoutMinutes, DateTimeOffset now)
    {
        var late = search.Status == SearchStatus.Running
            && search.StartedAt is { } started
            && now - started > TimeSpan.FromSeconds(source.TimeoutSeconds + 30);
        if (!late && search.Status != SearchStatus.Expired)
        {
            return null;
        }

        var waited = Format(now - (search.StartedAt ?? search.CreatedAt));
        var where = topic ?? $"radar.search.requested.{profile.ToLowerInvariant()}";
        if (source.ExecutionProfile == ExecutionProfile.Python)
        {
            return $"The message has been waiting on topic {where} for {waited}: the Python worker is not connected (the local worker only reads Http and Browser). It will be marked as expired after {timeoutMinutes} min.";
        }

        return $"No answer for {waited} (the source allows {source.TimeoutSeconds} s). Check that the {profile} worker is running and that {where} has a consumer. It will be marked as expired after {timeoutMinutes} min.";
    }

    private static List<SearchStep> Steps(SourceSearch search, OutboxMessage? outbox, string profile, DateTimeOffset now)
    {
        var steps = new List<SearchStep>
        {
            new("Planned", Done, search.CreatedAt, $"Source {search.Source!.Code} · profile {profile}"),
        };

        if (search.Status == SearchStatus.Skipped)
        {
            steps.Add(new SearchStep("Skipped", Skipped, search.CompletedAt ?? search.CreatedAt, search.ErrorMessage ?? search.ErrorCode));
            return steps;
        }

        if (search.FromCache)
        {
            steps.Add(new SearchStep("Result reused", Done, search.CompletedAt, "Taken from a recent search: the source was not queried."));
            return steps;
        }

        steps.Add(outbox is null
            ? new SearchStep("Queued", Waiting, null, null)
            : new SearchStep("Queued", Done, outbox.CreatedAt, outbox.Topic));

        if (outbox?.PublishedAt is { } published)
        {
            steps.Add(new SearchStep("Published to Kafka", Done, published, outbox.Attempts > 1 ? $"{outbox.Attempts} attempts" : null));
        }
        else if (outbox?.LastError is { } publishError)
        {
            steps.Add(new SearchStep("Published to Kafka", Failed, null, $"{outbox.Attempts} attempts: {publishError}"));
        }
        else
        {
            steps.Add(new SearchStep("Published to Kafka", outbox is null ? Waiting : Active, null, outbox is null ? null : "Waiting for the outbox relay"));
        }

        steps.Add(Execution(search, profile, now));
        steps.Add(Answer(search));
        return steps;
    }

    private static SearchStep Execution(SourceSearch search, string profile, DateTimeOffset now)
    {
        var name = $"Execution on {profile} worker";
        var attempts = search.Attempts > 1 ? $"{search.Attempts} attempts" : null;
        return search.Status switch
        {
            SearchStatus.Pending => new SearchStep(name, Waiting, null, null),
            SearchStatus.Running => new SearchStep(name, Active, search.StartedAt, $"Waiting for an answer for {Format(now - (search.StartedAt ?? now))}"),
            SearchStatus.Expired => new SearchStep(name, Failed, search.StartedAt, "The worker did not answer in time"),
            _ => new SearchStep(name, search.Status == SearchStatus.Failed ? Failed : Done, search.StartedAt, search.DurationMs is { } ms ? $"{ms} ms" + (attempts is null ? string.Empty : $" · {attempts}") : attempts),
        };
    }

    private static SearchStep Answer(SourceSearch search) => search.Status switch
    {
        SearchStatus.Completed => new SearchStep("Result saved", Done, search.CompletedAt, null),
        SearchStatus.Failed => new SearchStep("Result saved", Failed, search.CompletedAt, search.ErrorMessage ?? search.ErrorCode),
        SearchStatus.Expired => new SearchStep("Result saved", Failed, search.CompletedAt, search.ErrorMessage ?? "Expired without an answer"),
        _ => new SearchStep("Result saved", Waiting, null, null),
    };

    private static string Format(TimeSpan span) =>
        span.TotalMinutes >= 1 ? $"{(int)span.TotalMinutes} min {span.Seconds} s" : $"{Math.Max(0, (int)span.TotalSeconds)} s";
}
