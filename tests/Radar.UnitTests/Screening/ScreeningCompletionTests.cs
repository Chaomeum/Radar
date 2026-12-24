using Radar.Api.Domain.Screening;
using Radar.Api.Infrastructure.Persistence;
using Radar.Api.Screening;

namespace Radar.UnitTests.Screening;

public sealed class ScreeningCompletionTests
{
    [Theory]
    [InlineData(new[] { SearchStatus.Completed, SearchStatus.Completed }, ScreeningStatus.Completed)]
    [InlineData(new[] { SearchStatus.Completed, SearchStatus.Skipped }, ScreeningStatus.Completed)]
    [InlineData(new[] { SearchStatus.Skipped }, ScreeningStatus.Completed)]
    [InlineData(new[] { SearchStatus.Completed, SearchStatus.Failed }, ScreeningStatus.CompletedWithErrors)]
    [InlineData(new[] { SearchStatus.Skipped, SearchStatus.Expired }, ScreeningStatus.CompletedWithErrors)]
    public void a_screening_ends_with_errors_only_when_a_source_could_not_be_consulted(SearchStatus[] searches, ScreeningStatus expected)
    {
        Assert.Equal(expected, ScreeningCompletion.FinalStatus(searches));
    }

    [Theory]
    [InlineData(new string?[] { }, RiskLevel.None)]
    [InlineData(new string?[] { null, null }, RiskLevel.None)]
    [InlineData(new string?[] { "Low", null }, RiskLevel.Low)]
    [InlineData(new string?[] { "Low", "Medium" }, RiskLevel.Medium)]
    [InlineData(new string?[] { "Medium", "High", "Low" }, RiskLevel.High)]
    public void the_risk_level_is_the_highest_severity_of_the_findings(string?[] severities, RiskLevel expected)
    {
        Assert.Equal(expected, RiskLevels.From(severities));
    }
}
