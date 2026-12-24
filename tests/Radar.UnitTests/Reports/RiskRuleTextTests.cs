using Radar.Api.Reports;

namespace Radar.UnitTests.Reports;

public sealed class RiskRuleTextTests
{
    [Fact]
    public void the_pdf_and_the_portal_explain_the_risk_level_with_the_same_text()
    {
        var portal = File.ReadAllText(Path.Combine(RepositoryRoot(), "web", "src", "app", "entities", "risk-rule.ts"));

        Assert.Contains($"'{ReportLabels.RiskRuleTitle}'", portal, StringComparison.Ordinal);
        foreach (var block in ReportLabels.RiskRule)
        {
            Assert.Contains($"'{block.Heading}'", portal, StringComparison.Ordinal);
            foreach (var item in block.Items)
            {
                Assert.Contains($"'{item}'", portal, StringComparison.Ordinal);
            }
        }
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Radar.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Radar.slnx not found.");
    }
}
