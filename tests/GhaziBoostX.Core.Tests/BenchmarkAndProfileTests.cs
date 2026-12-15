using GhaziBoostX.Core.Benchmark;
using GhaziBoostX.Core.Hardware;
using GhaziBoostX.Core.Profiles;
using Xunit;

namespace GhaziBoostX.Core.Tests;

public class BenchmarkAndProfileTests
{
    private static BenchmarkSnapshot Snap(double? cpu, double? fps = null) =>
        new("t", DateTimeOffset.UtcNow, null, 10, cpu, null, 50, 10, null, null, fps, null);

    [Fact]
    public void LowerCpuUsage_IsImproved()
    {
        var c = BenchmarkComparer.Compare(Snap(60), Snap(40));
        var cpu = c.Metrics.Single(m => m.Metric == "CPU usage");
        Assert.Equal(MetricOutcome.Improved, cpu.Outcome);
        Assert.Equal(-20, cpu.Delta);
    }

    [Fact]
    public void MissingFps_IsNotComparable_AndSummarySaysEffectUnknown()
    {
        var c = BenchmarkComparer.Compare(Snap(60), Snap(40));
        var fps = c.Metrics.Single(m => m.Metric == "Measured FPS");
        Assert.Equal(MetricOutcome.NotComparable, fps.Outcome);
        Assert.Null(fps.Delta);
        Assert.Contains("effect on frame rate is unknown", c.Summary);
    }

    [Fact]
    public void HigherFps_IsImproved()
    {
        var c = BenchmarkComparer.Compare(Snap(50, fps: 40), Snap(50, fps: 55));
        Assert.Equal(MetricOutcome.Improved, c.Metrics.Single(m => m.Metric == "Measured FPS").Outcome);
    }

    [Fact]
    public void NothingMeasuredInBoth_SaysNoComparisonPossible()
    {
        var empty = new BenchmarkSnapshot("t", DateTimeOffset.UtcNow, null, 0, null, null, null, null, null, null, null, null);
        var c = BenchmarkComparer.Compare(empty, empty);
        Assert.Contains("no comparison is possible", c.Summary);
    }

    [Fact]
    public void Catalog_HasThreeGames_AndAllTiers()
    {
        var catalog = new GameProfileCatalog();
        Assert.Contains(catalog.All, p => p.Id == "pubg-mobile");
        Assert.Contains(catalog.All, p => p.Id == "free-fire");
        Assert.Contains(catalog.All, p => p.Id == "cod-mobile");
        Assert.All(catalog.All, p =>
        {
            Assert.NotNull(p.ForTier(HardwareTier.Low));
            Assert.NotNull(p.ForTier(HardwareTier.Mid));
            Assert.NotNull(p.ForTier(HardwareTier.High));
        });
    }

    [Fact]
    public void Catalog_RejectsDuplicateIds_AndAllowsNewGames()
    {
        var catalog = new GameProfileCatalog();
        var existing = catalog.All[0];
        Assert.Throws<InvalidOperationException>(() => catalog.Add(existing));

        catalog.Add(existing with { Id = "new-game", DisplayName = "New Game" });
        Assert.NotNull(catalog.Find("new-game"));
    }

    [Fact]
    public void UnverifiableSettings_AreNeverMarkedAsAppliedByApp()
    {
        var catalog = new GameProfileCatalog();
        foreach (var profile in catalog.All)
            foreach (var tier in profile.Tiers.Values)
                foreach (var s in tier.Settings.Where(s => s.Key is "FpsCap" or "Resolution"))
                    Assert.Equal(SettingSupport.ManualInGameUi, s.Support);
    }

    [Fact]
    public void UnknownTier_HasNoRecommendation()
    {
        var p = new GameProfileCatalog().Find("pubg-mobile")!;
        Assert.Null(p.ForTier(HardwareTier.Unknown));
    }
}
