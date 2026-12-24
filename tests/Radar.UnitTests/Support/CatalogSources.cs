using Radar.Api.Infrastructure.Persistence;
using Radar.Contracts;

namespace Radar.UnitTests.Support;

/// <summary>The sources of the seed (V20261201000100__seed_catalog.sql), with the fields the planner reads.</summary>
internal static class CatalogSources
{
    public static readonly Guid OfacId = Guid.Parse("50000000-0000-4000-8000-000000000001");
    public static readonly Guid OnuId = Guid.Parse("50000000-0000-4000-8000-000000000002");
    public static readonly Guid SunatId = Guid.Parse("50000000-0000-4000-8000-000000000003");
    public static readonly Guid PjId = Guid.Parse("50000000-0000-4000-8000-000000000004");
    public static readonly Guid AmId = Guid.Parse("50000000-0000-4000-8000-000000000005");

    public static Source Ofac() => Create(OfacId, "OFAC", Source.International, ExecutionProfile.Http, "Person,Company", "{}");

    public static Source Onu() => Create(OnuId, "ONU", Source.International, ExecutionProfile.Http, "Person,Company", "{}");

    public static Source Sunat() => Create(SunatId, "SUNAT", "PE", ExecutionProfile.Browser, "Company", """{"searchField":"document","taxIdChecksum":"pe-ruc"}""");

    /// <summary>A Colombian source for persons and companies, to tell a country mismatch from a subject-type one.</summary>
    public static Source Procu() => Create(Guid.Parse("50000000-0000-4000-8000-000000000006"), "PROCU", "CO", ExecutionProfile.Http, "Person,Company", "{}");

    public static Source Pj() => Create(PjId, "PJ", "PE", ExecutionProfile.Python, "Person,Company", "{}", isActive: false);

    public static Source Am() => Create(AmId, "AM", Source.International, ExecutionProfile.Http, "Person,Company", """{"minMentionScore":0.5}""");

    /// <summary>The sources demo-a chose: OFAC, ONU, SUNAT and AM.</summary>
    public static IReadOnlyList<Source> DemoA() => [Ofac(), Onu(), Sunat(), Am()];

    /// <summary>The sources demo-b chose: OFAC, ONU and AM.</summary>
    public static IReadOnlyList<Source> DemoB() => [Ofac(), Onu(), Am()];

    private static Source Create(Guid id, string code, string country, ExecutionProfile profile, string subjectTypes, string settings, bool isActive = true) => new()
    {
        Id = id,
        Code = code,
        Name = code,
        Description = code,
        Country = country,
        Category = "Test",
        ExecutionProfile = profile,
        SubjectTypes = subjectTypes,
        Settings = settings,
        IsActive = isActive,
    };
}
