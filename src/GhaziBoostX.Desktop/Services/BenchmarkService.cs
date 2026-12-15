using System.Globalization;
using System.Text;
using System.Text.Json;
using GhaziBoostX.Core.Benchmark;

namespace GhaziBoostX.Desktop.Services;

public sealed class BenchmarkService
{
    private readonly MetricsService _metrics;
    public BenchmarkService(MetricsService metrics) => _metrics = metrics;

    /// <summary>Samples once per second and averages only the values that were actually measured. FPS has no source, so it stays null.</summary>
    public Task<BenchmarkSnapshot> CaptureAsync(string label, string? profile, int seconds, IProgress<int>? progress, CancellationToken ct) =>
        Task.Run(async () =>
        {
            var samples = new List<MetricsSample>();
            for (int i = 0; i < seconds; i++)
            {
                ct.ThrowIfCancellationRequested();
                samples.Add(_metrics.Sample());
                progress?.Report((i + 1) * 100 / seconds);
                await Task.Delay(1000, ct);
            }

            static double? Avg(IEnumerable<double?> v)
            {
                var x = v.Where(d => d.HasValue).Select(d => d!.Value).ToList();
                return x.Count == 0 ? null : Math.Round(x.Average(), 1);
            }

            return new BenchmarkSnapshot(label, DateTimeOffset.Now, profile, samples.Count,
                Avg(samples.Select(s => s.Cpu)), Avg(samples.Select(s => s.Gpu)),
                Avg(samples.Select(s => s.Ram)), Avg(samples.Select(s => s.Disk)),
                Avg(samples.Select(s => s.CpuTemp)), Avg(samples.Select(s => s.GpuTemp)),
                null, null);
        }, ct);

    public static string ToText(BenchmarkComparison c)
    {
        var sb = new StringBuilder();
        sb.AppendLine("GHAZI BOOST X - Before/After report");
        sb.AppendLine($"Before: {c.Before.Timestamp:G} ({c.Before.SampleCount} samples, profile: {c.Before.AppliedProfile ?? "none"})");
        sb.AppendLine($"After : {c.After.Timestamp:G} ({c.After.SampleCount} samples, profile: {c.After.AppliedProfile ?? "none"})");
        sb.AppendLine();
        foreach (var m in c.Metrics)
            sb.AppendLine($"{m.Metric,-16} before={Fmt(m.Before)} after={Fmt(m.After)} {m.Unit}  -> {m.Outcome}");
        sb.AppendLine().AppendLine(c.Summary);
        sb.AppendLine("All values are measured, not estimated. 'NotComparable' means the metric was unavailable.");
        return sb.ToString();
    }

    public static string ToCsv(BenchmarkComparison c)
    {
        var sb = new StringBuilder("Metric,Unit,Before,After,Delta,Outcome\n");
        foreach (var m in c.Metrics)
            sb.AppendLine($"{m.Metric},{m.Unit},{Fmt(m.Before, "")},{Fmt(m.After, "")},{Fmt(m.Delta, "")},{m.Outcome}");
        return sb.ToString();
    }

    public static string ToJson(BenchmarkComparison c) =>
        JsonSerializer.Serialize(c, new JsonSerializerOptions { WriteIndented = true });

    private static string Fmt(double? v, string none = "n/a") =>
        v is null ? none : v.Value.ToString("0.0", CultureInfo.InvariantCulture);
}
