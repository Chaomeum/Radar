using Radar.ArchitectureTests.Support;

namespace Radar.ArchitectureTests.Architecture;

/// <summary>
/// The projects depend in one direction: the hosts (API and worker) on the libraries, and never the other way. The API does not run searches, so it does not see the scrapers nor
/// their executor: it only shares the contracts with the workers, through Kafka.
/// </summary>
public sealed class ProjectDependencyTests
{
    [Fact]
    public void the_contracts_depend_on_no_other_project() =>
        Codebase.AssertNoDependency(Codebase.Contracts, Codebase.Sources, Codebase.Execution, Codebase.Api, Codebase.Worker);

    [Fact]
    public void the_sources_do_not_depend_on_their_executor_nor_on_the_hosts() =>
        Codebase.AssertNoDependency(Codebase.Sources, Codebase.Execution, Codebase.Api, Codebase.Worker);

    [Fact]
    public void the_executor_does_not_depend_on_the_hosts() =>
        Codebase.AssertNoDependency(Codebase.Execution, Codebase.Api, Codebase.Worker);

    [Fact]
    public void the_api_does_not_depend_on_the_sources_their_executor_nor_the_worker() =>
        Codebase.AssertNoDependency(Codebase.Api, Codebase.Sources, Codebase.Execution, Codebase.Worker);

    [Fact]
    public void the_worker_does_not_depend_on_the_api() =>
        Codebase.AssertNoDependency(Codebase.Worker, Codebase.Api);

    [Fact]
    public void the_rule_sees_the_dependencies_between_projects() =>
        Assert.Contains(Codebase.TypesOf(Codebase.Sources), type => type.Dependencies.Any(dependency => Codebase.AssemblyOf(dependency.Target) == Codebase.NameOf(Codebase.Contracts)));
}
