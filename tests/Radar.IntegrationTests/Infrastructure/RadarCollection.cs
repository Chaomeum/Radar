namespace Radar.IntegrationTests.Infrastructure;

/// <summary>Shares <see cref="RadarFixture"/> (one container) across the test classes.</summary>
[CollectionDefinition(Name)]
public sealed class RadarCollection : ICollectionFixture<RadarFixture>
{
    public const string Name = "radar";
}
