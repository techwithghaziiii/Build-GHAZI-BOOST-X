namespace GhaziBoostX.Core.Benchmark;

/// <summary>
/// Averaged measurements over a sampling window. Every metric is nullable: null = could not be measured.
/// Nothing here is ever estimated or filled in.
/// </summary>
public sealed record BenchmarkSnapshot(
    string Label,
    DateTimeOffset Timestamp,
    string? AppliedProfile,
    int SampleCount,
    double? CpuUsagePercent,
    double? GpuUsagePercent,
    double? RamUsagePercent,
    double? DiskUsagePercent,
    double? CpuTempCelsius,
    double? GpuTempCelsius,
    double? MeasuredFps,
    double? FrameTimeMs);

public enum MetricDirection { LowerIsBetter, HigherIsBetter }

public enum MetricOutcome { Improved, Worse, Unchanged, NotComparable }

public sealed record MetricComparison(
    string Metric,
    string Unit,
    double? Before,
    double? After,
    double? Delta,
    MetricOutcome Outcome);

public sealed record BenchmarkComparison(
    BenchmarkSnapshot Before,
    BenchmarkSnapshot After,
    IReadOnlyList<MetricComparison> Metrics,
    string Summary);

public static class BenchmarkComparer
{
    /// <summary>Changes smaller than this (relative to the metric scale) are treated as noise.</summary>
    private const double NoiseThreshold = 0.5;

    public static BenchmarkComparison Compare(BenchmarkSnapshot before, BenchmarkSnapshot after)
    {
        var metrics = new List<MetricComparison>
        {
            One("CPU usage", "%", before.CpuUsagePercent, after.CpuUsagePercent, MetricDirection.LowerIsBetter),
            One("GPU usage", "%", before.GpuUsagePercent, after.GpuUsagePercent, MetricDirection.LowerIsBetter),
            One("RAM usage", "%", before.RamUsagePercent, after.RamUsagePercent, MetricDirection.LowerIsBetter),
            One("Disk usage", "%", before.DiskUsagePercent, after.DiskUsagePercent, MetricDirection.LowerIsBetter),
            One("CPU temperature", "°C", before.CpuTempCelsius, after.CpuTempCelsius, MetricDirection.LowerIsBetter),
            One("GPU temperature", "°C", before.GpuTempCelsius, after.GpuTempCelsius, MetricDirection.LowerIsBetter),
            One("Measured FPS", "fps", before.MeasuredFps, after.MeasuredFps, MetricDirection.HigherIsBetter),
            One("Frame time", "ms", before.FrameTimeMs, after.FrameTimeMs, MetricDirection.LowerIsBetter),
        };

        return new BenchmarkComparison(before, after, metrics, BuildSummary(metrics));
    }

    private static MetricComparison One(string name, string unit, double? before, double? after, MetricDirection dir)
    {
        if (before is null || after is null)
            return new MetricComparison(name, unit, before, after, null, MetricOutcome.NotComparable);

        var delta = after.Value - before.Value;
        if (Math.Abs(delta) < NoiseThreshold)
            return new MetricComparison(name, unit, before, after, delta, MetricOutcome.Unchanged);

        var better = dir == MetricDirection.LowerIsBetter ? delta < 0 : delta > 0;
        return new MetricComparison(name, unit, before, after, delta,
            better ? MetricOutcome.Improved : MetricOutcome.Worse);
    }

    private static string BuildSummary(IReadOnlyList<MetricComparison> metrics)
    {
        var comparable = metrics.Where(m => m.Outcome != MetricOutcome.NotComparable).ToList();
        if (comparable.Count == 0)
            return "No metric was measured in both runs, so no comparison is possible.";

        int better = comparable.Count(m => m.Outcome == MetricOutcome.Improved);
        int worse = comparable.Count(m => m.Outcome == MetricOutcome.Worse);
        var skipped = metrics.Count - comparable.Count;

        var text = $"{better} improved, {worse} worse, {comparable.Count - better - worse} unchanged " +
                   $"(of {comparable.Count} measured metrics).";
        if (skipped > 0) text += $" {skipped} metric(s) were unavailable and are not compared.";

        var fps = metrics.First(m => m.Metric == "Measured FPS");
        if (fps.Outcome == MetricOutcome.NotComparable)
            text += " No FPS source was available, so the effect on frame rate is unknown.";

        text += " Results come from short samples and normal variation; repeat the test for confidence.";
        return text;
    }
}
