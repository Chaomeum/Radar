using Radar.Api.Infrastructure.Persistence;

namespace Radar.IntegrationTests.Reporting;

/// <summary>The embedded migration script of the reporting views.</summary>
public static class ReportingScript
{
    /// <summary>Reads the script as the migrator would.</summary>
    public static string Read()
    {
        var assembly = typeof(RadarDbContext).Assembly;
        var name = assembly.GetManifestResourceNames().Single(resource => resource.EndsWith("__reporting_views_v1.sql", StringComparison.Ordinal));
        using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
        return reader.ReadToEnd();
    }
}
