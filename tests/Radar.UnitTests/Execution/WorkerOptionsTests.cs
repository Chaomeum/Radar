using Radar.Contracts;
using Radar.Execution;

namespace Radar.UnitTests.Execution;

/// <summary>Consumer loops never exceed the partitions of the topic, which is what really bounds the parallelism of a profile.</summary>
public sealed class WorkerOptionsTests
{
    [Fact]
    public void the_defaults_keep_three_http_loops_and_one_browser_loop_on_three_partitions()
    {
        var options = new WorkerOptions();

        Assert.Equal(3, options.PartitionsPerTopic);
        Assert.Equal(3, options.ConsumersFor(ExecutionProfile.Http));
        Assert.Equal(1, options.ConsumersFor(ExecutionProfile.Browser));
    }

    [Fact]
    public void more_loops_than_partitions_are_trimmed_to_the_partitions()
    {
        var options = new WorkerOptions { Partitions = 3, Consumers = { ["Http"] = 12 } };

        Assert.Equal(3, options.ConsumersFor(ExecutionProfile.Http));
    }

    [Fact]
    public void raising_the_partitions_allows_more_loops()
    {
        var options = new WorkerOptions { Partitions = 12, Consumers = { ["Http"] = 8 } };

        Assert.Equal(8, options.ConsumersFor(ExecutionProfile.Http));
    }

    [Fact]
    public void by_default_the_worker_also_reads_the_slow_profile_with_two_loops()
    {
        var options = new WorkerOptions();

        Assert.Equal([ExecutionProfile.Http, ExecutionProfile.Browser, ExecutionProfile.Slow], options.ResolveProfiles());
        Assert.Equal(2, options.ConsumersFor(ExecutionProfile.Slow));
    }

    [Fact]
    public void the_slow_loops_are_trimmed_to_the_partitions()
    {
        var options = new WorkerOptions { Partitions = 1 };

        Assert.Equal(1, options.ConsumersFor(ExecutionProfile.Slow));
    }

    [Fact]
    public void the_slow_profile_can_be_listed_on_its_own()
    {
        var options = new WorkerOptions { Profiles = ["slow"] };

        Assert.Equal([ExecutionProfile.Slow], options.ResolveProfiles());
    }

    [Fact]
    public void an_unknown_profile_names_every_profile_the_worker_accepts()
    {
        var options = new WorkerOptions { Profiles = ["Fast"] };

        var error = Assert.Throws<InvalidOperationException>(options.ResolveProfiles);
        Assert.Contains("use Http, Browser or Slow", error.Message, StringComparison.Ordinal);
    }
}
