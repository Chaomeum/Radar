using Radar.ArchitectureTests.Support;

namespace Radar.ArchitectureTests.Architecture;

/// <summary>The model the rules look at is complete: a rule over a namespace without types passes by looking at nothing.</summary>
public sealed class ModelTests
{
    public static TheoryData<string> Namespaces() => new()
    {
        "Radar.Contracts",
        "Radar.Sources",
        "Radar.Execution",
        "Radar.Api",
        "Radar.Api.Admin",
        "Radar.Api.Infrastructure.Messaging",
        "Radar.Api.Infrastructure.Evidences",
        "Radar.Execution.Messaging",
        "Radar.Execution.Evidences",
        "Microsoft.EntityFrameworkCore",
        "Microsoft.Data.SqlClient",
        "FvIntegrityAi.Chassis.Persistence",
        "Confluent.Kafka",
        "Azure.Storage.Blobs",
        "Microsoft.Playwright",
        "Microsoft.AspNetCore",
    };

    [Theory]
    [MemberData(nameof(Namespaces))]
    public void every_namespace_a_rule_names_has_types_in_the_model(string ns)
    {
        var inside = Codebase.Namespace(ns);
        Assert.Contains(Codebase.Model.Types, type => inside.IsMatch(type.Namespace.FullName));
    }

    [Fact]
    public void every_project_and_the_chassis_are_in_the_model()
    {
        Assert.All(Codebase.Projects, project => Assert.NotEmpty(Codebase.TypesOf(project)));
        Assert.NotEmpty(Codebase.Chassis);
        Assert.All(Codebase.Chassis, chassis => Assert.NotEmpty(Codebase.TypesOf(chassis)));
    }
}
