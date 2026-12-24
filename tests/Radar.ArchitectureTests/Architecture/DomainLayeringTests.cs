using Radar.ArchitectureTests.Support;

namespace Radar.ArchitectureTests.Architecture;

/// <summary>The domain vocabulary of a screening does not depend on the persistence layer: the REST contract cannot change because a table or an entity does.</summary>
public sealed class DomainLayeringTests
{
    private static readonly string[] ContractTypes =
    [
        "CreateScreeningRequest", "ScreeningSubjectInput", "ScreeningResponse", "SubjectView", "SearchView", "SearchStep", "ScreeningLinks",
        "ScreeningListItem", "ScreeningResultsResponse", "SubjectResultsView", "SourceResultView", "ResultView", "FindingView", "EvidenceView",
    ];

    [Fact]
    public void the_domain_does_not_depend_on_the_infrastructure()
    {
        var users = Codebase.UsersOf("Radar.Api.Infrastructure");

        Assert.Contains(Codebase.TypesOf(Codebase.Api), type => type.Namespace?.FullName == "Radar.Api.Domain.Screening");
        Codebase.AssertNone(
            users.Where(user => user.IsIn("Radar.Api.Domain")).Select(user => user.ToString()),
            "the types of Radar.Api.Domain describe the business and know nothing of the infrastructure");
    }

    [Fact]
    public void the_screening_contracts_do_not_reference_the_persistence_layer()
    {
        var root = SourceFiles.RepositoryRoot();
        var contracts = ContractTypes
            .Select(name => $"Radar.Api.Screening.{name}")
            .Where(name => File.Exists(Path.Combine(root, "src", "Radar.Api", "Screening", $"{name[(name.LastIndexOf('.') + 1)..]}.cs")))
            .ToHashSet(StringComparer.Ordinal);
        Assert.Equal(ContractTypes.Length, contracts.Count);
        var users = Codebase.UsersOf("Radar.Api.Infrastructure.Persistence");

        Assert.NotEmpty(contracts);
        Assert.NotEmpty(users);
        Codebase.AssertNone(
            users.Where(user => contracts.Contains(user.Name)).Select(user => user.ToString()),
            "the request and response types of Radar.Api.Screening use the domain enums, not the persistence namespace");
    }
}
