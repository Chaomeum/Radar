using Radar.ArchitectureTests.Support;

namespace Radar.ArchitectureTests.Architecture;

/// <summary>
/// Each piece of infrastructure has one owner: the database belongs to the API, Kafka and the evidence store to the messaging and evidence adapters, the browser to the scrapers
/// and ASP.NET Core to the two hosts. Each rule first checks that it sees some user, so it cannot pass by looking at nothing.
/// </summary>
public sealed class InfrastructureTests
{
    [Fact]
    public void only_the_api_reaches_the_database()
    {
        var users = Codebase.UsersOf(Codebase.Database);

        Assert.NotEmpty(users);
        Codebase.AssertNone(
            users.Where(user => user.Project != Codebase.NameOf(Codebase.Api)).Select(user => user.ToString()),
            "only the API owns the database: the workers publish their results to Kafka and the API stores them");
    }

    [Fact]
    public void only_the_messaging_adapters_use_the_kafka_client()
    {
        var users = Codebase.UsersOf(Codebase.Kafka);

        Assert.NotEmpty(users);
        Codebase.AssertNone(
            users.Where(user => !user.IsIn("Radar.Api.Infrastructure.Messaging", "Radar.Execution.Messaging")).Select(user => user.ToString()),
            "the Kafka client stays in Radar.Api.Infrastructure.Messaging and Radar.Execution.Messaging");
    }

    [Fact]
    public void only_the_evidence_adapters_use_the_blob_storage()
    {
        var users = Codebase.UsersOf(Codebase.Blobs);

        Assert.NotEmpty(users);
        Codebase.AssertNone(
            users.Where(user => !user.IsIn("Radar.Api.Infrastructure.Evidences", "Radar.Execution.Evidences")).Select(user => user.ToString()),
            "the blob storage stays in Radar.Api.Infrastructure.Evidences and Radar.Execution.Evidences");
    }

    [Fact]
    public void only_the_sources_drive_the_browser()
    {
        var users = Codebase.UsersOf(Codebase.Browser);

        Assert.NotEmpty(users);
        Codebase.AssertNone(
            users.Where(user => user.Project != Codebase.NameOf(Codebase.Sources)).Select(user => user.ToString()),
            "Playwright is a detail of the scrapers of Radar.Sources");
    }

    [Fact]
    public void only_the_hosts_use_aspnet_core()
    {
        var users = Codebase.UsersOf(Codebase.AspNetCore);
        string[] hosts = [Codebase.NameOf(Codebase.Api), Codebase.NameOf(Codebase.Worker)];

        Assert.NotEmpty(users);
        Codebase.AssertNone(
            users.Where(user => !hosts.Contains(user.Project)).Select(user => user.ToString()),
            "the libraries do not know HTTP hosting: only the API and the worker use ASP.NET Core");
    }
}
